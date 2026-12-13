using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using DLD.Core.Models;

namespace DLD.Core.Native;

public sealed class LiveMetricsProvider : IDisposable
{
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhMoreData = 0x800007D2;

    private IntPtr _queryHandle;
    private IntPtr _counterHandle;
    private bool _disposed;

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValueItemW
    {
        public IntPtr SzName;
        public PdhFmtCounterValue FmtValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArrayW(
        IntPtr hCounter,
        uint dwFormat,
        ref uint lpdwBufferSize,
        ref uint lpdwItemCount,
        IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);

    public LiveMetricsProvider()
    {
        if (PdhOpenQueryW(null, IntPtr.Zero, out _queryHandle) == 0)
        {
            if (PdhAddEnglishCounterW(_queryHandle, @"\PhysicalDisk(*)\% Disk Time", IntPtr.Zero, out _counterHandle) == 0)
            {
                // Prime baseline sample so first caller reading gets real delta
                PdhCollectQueryData(_queryHandle);
            }
        }
    }

    public IReadOnlyDictionary<int, double> SampleDiskActivePercent()
    {
        var result = new Dictionary<int, double>();
        if (_disposed || _queryHandle == IntPtr.Zero || _counterHandle == IntPtr.Zero)
        {
            return result;
        }

        if (PdhCollectQueryData(_queryHandle) != 0)
        {
            return result;
        }

        uint bufferSize = 0;
        uint itemCount = 0;
        uint status = PdhGetFormattedCounterArrayW(_counterHandle, PdhFmtDouble, ref bufferSize, ref itemCount, IntPtr.Zero);
        if (status != PdhMoreData || bufferSize == 0 || itemCount == 0)
        {
            return result;
        }

        IntPtr buffer = Marshal.AllocHGlobal((int)bufferSize);
        try
        {
            status = PdhGetFormattedCounterArrayW(_counterHandle, PdhFmtDouble, ref bufferSize, ref itemCount, buffer);
            if (status != 0)
            {
                return result;
            }

            int itemSize = Marshal.SizeOf<PdhFmtCounterValueItemW>();
            for (int i = 0; i < itemCount; i++)
            {
                var item = Marshal.PtrToStructure<PdhFmtCounterValueItemW>(IntPtr.Add(buffer, i * itemSize));
                string? name = Marshal.PtrToStringUni(item.SzName);
                if (string.IsNullOrWhiteSpace(name) || name.Equals("_Total", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (TryParseLeadingPhysicalIndex(name, out int diskIndex))
                {
                    // Accept both PDH_CSTATUS_VALID_DATA (0) and PDH_CSTATUS_NEW_DATA (1)
                    double value = item.FmtValue.CStatus is 0 or 1
                        ? Math.Clamp(item.FmtValue.DoubleValue, 0.0, 100.0)
                        : 0.0;
                    result[diskIndex] = value;
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return result;
    }

    public static IReadOnlyDictionary<int, DiskSpaceInfo> QueryDiskFreeSpaceByPhysicalIndex()
    {
        var lettersByDisk = new Dictionary<int, List<string>>();
        var totalsByDisk = new Dictionary<int, (ulong Total, ulong Free)>();

        try
        {
            var partitionToDisk = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            using (var partSearcher = new ManagementObjectSearcher("SELECT DeviceID, DiskIndex FROM Win32_DiskPartition"))
            using (var partResults = partSearcher.Get())
            {
                foreach (ManagementBaseObject mo in partResults)
                {
                    using (mo)
                    {
                        string? partId = Convert.ToString(mo["DeviceID"]);
                        if (!string.IsNullOrWhiteSpace(partId) && mo["DiskIndex"] is not null)
                        {
                            partitionToDisk[partId] = Convert.ToInt32(mo["DiskIndex"]);
                        }
                    }
                }
            }

            using var assocSearcher = new ManagementObjectSearcher("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition");
            using var assocResults = assocSearcher.Get();
            foreach (ManagementBaseObject assoc in assocResults)
            {
                using (assoc)
                {
                    string? ant = Convert.ToString(assoc["Antecedent"]);
                    string? dep = Convert.ToString(assoc["Dependent"]);
                    if (string.IsNullOrWhiteSpace(ant) || string.IsNullOrWhiteSpace(dep))
                    {
                        continue;
                    }

                    string? partId = ExtractQuotedDeviceId(ant);
                    string? driveLetter = ExtractQuotedDeviceId(dep);
                    if (partId is null || driveLetter is null || !partitionToDisk.TryGetValue(partId, out int diskIndex))
                    {
                        continue;
                    }

                    string root = driveLetter.EndsWith('\\') ? driveLetter : driveLetter + "\\";
                    if (!lettersByDisk.TryGetValue(diskIndex, out var list))
                    {
                        list = [];
                        lettersByDisk[diskIndex] = list;
                    }
                    if (!list.Contains(driveLetter, StringComparer.OrdinalIgnoreCase))
                    {
                        list.Add(driveLetter);
                    }

                    if (NativeStorageInterop.TryGetFreeSpace(root, out ulong total, out ulong free))
                    {
                        totalsByDisk.TryGetValue(diskIndex, out var agg);
                        totalsByDisk[diskIndex] = (agg.Total + total, agg.Free + free);
                    }
                }
            }
        }
        catch
        {
            // Ignore WMI query errors
        }

        var result = new Dictionary<int, DiskSpaceInfo>();
        foreach (var kvp in lettersByDisk)
        {
            totalsByDisk.TryGetValue(kvp.Key, out var agg);
            kvp.Value.Sort(StringComparer.OrdinalIgnoreCase);
            result[kvp.Key] = new DiskSpaceInfo(agg.Total, agg.Free, kvp.Value);
        }

        return result;
    }

    public static IReadOnlyList<DiskSnapshot> EnumerateBasicDisksWithoutElevation(int lowFreeSpaceThresholdPercent = 15)
    {
        var scanner = new PhysicalDiskScanner();
        return scanner.ScanAllDisks(lowFreeSpaceThresholdPercent).Disks;
    }

    private static bool TryParseLeadingPhysicalIndex(string instanceName, out int index)
    {
        int spaceIdx = instanceName.IndexOf(' ');
        string prefix = spaceIdx > 0 ? instanceName[..spaceIdx] : instanceName;
        return int.TryParse(prefix, out index);
    }

    private static string? ExtractQuotedDeviceId(string wmiPath)
    {
        var m = Regex.Match(wmiPath, "DeviceID=\"([^\"]+)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_queryHandle != IntPtr.Zero)
        {
            PdhCloseQuery(_queryHandle);
            _queryHandle = IntPtr.Zero;
            _counterHandle = IntPtr.Zero;
        }
    }
}

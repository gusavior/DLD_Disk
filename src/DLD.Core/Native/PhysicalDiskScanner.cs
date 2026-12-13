using System.Management;
using System.Text.RegularExpressions;
using DLD.Core.Health;
using DLD.Core.Localization;
using DLD.Core.Models;

namespace DLD.Core.Native;

public sealed class PhysicalDiskScanner
{
    public HealthSnapshotFile ScanAllDisks(int lowFreeSpaceThresholdPercent = 15, AppLanguage language = AppLanguage.PtBr)
    {
        var wmiDisks = QueryWmiDiskDrives();
        var storageMeta = QueryMsftPhysicalDiskMetadata();
        var spaceByIndex = LiveMetricsProvider.QueryDiskFreeSpaceByPhysicalIndex();

        var snapshots = new List<DiskSnapshot>();

        foreach (var disk in wmiDisks.OrderBy(d => d.PhysicalIndex))
        {
            storageMeta.TryGetValue(disk.PhysicalIndex, out var msftInfo);
            spaceByIndex.TryGetValue(disk.PhysicalIndex, out var spaceInfo);

            string friendlyName = !string.IsNullOrWhiteSpace(msftInfo?.FriendlyName)
                ? msftInfo!.FriendlyName!
                : disk.FriendlyName;

            DiskBusType busType = msftInfo is { BusType: not DiskBusType.Unknown }
                ? msftInfo.BusType
                : InferBusType(disk.InterfaceType, friendlyName);

            DiskMediaKind mediaKind = msftInfo is { MediaKind: not DiskMediaKind.Unknown }
                ? msftInfo.MediaKind
                : InferMediaKind(busType, friendlyName);

            bool isReadOnly = msftInfo?.IsReadOnly ?? false;
            SmartHealthData smart;
            string? serial = disk.SerialNumber;

            using var handle = NativeStorageInterop.OpenPhysicalDrive(disk.PhysicalIndex, readWrite: true, out int rwErr);
            using var fallbackHandle = handle.IsInvalid
                ? NativeStorageInterop.OpenPhysicalDrive(disk.PhysicalIndex, readWrite: false, out int roErr)
                : null;

            var activeHandle = !handle.IsInvalid ? handle : fallbackHandle;
            int openErr = handle.IsInvalid ? rwErr : 0;

            if (activeHandle is not null && !activeHandle.IsInvalid)
            {
                if (NativeStorageInterop.CheckIsWindowsReadOnly(activeHandle))
                {
                    isReadOnly = true;
                }

                var descriptor = NativeStorageInterop.QueryDeviceDescriptor(activeHandle);
                if (descriptor is not null)
                {
                    if (descriptor.BusType != DiskBusType.Unknown)
                    {
                        busType = descriptor.BusType;
                    }
                    if (!string.IsNullOrWhiteSpace(descriptor.SerialNumber))
                    {
                        serial = descriptor.SerialNumber;
                    }
                    if (string.IsNullOrWhiteSpace(friendlyName) && !string.IsNullOrWhiteSpace(descriptor.Model))
                    {
                        friendlyName = descriptor.Model;
                    }
                }

                if (busType == DiskBusType.Nvme)
                {
                    mediaKind = DiskMediaKind.Ssd;
                }

                smart = ReadSmartForDisk(activeHandle, disk.PhysicalIndex, busType, mediaKind, msftInfo);
            }
            else
            {
                smart = BuildFallbackOrUnavailableSmart(busType, openErr, msftInfo);
            }

            var evaluation = CompositeHealthCalculator.Evaluate(
                smart,
                mediaKind,
                isReadOnly,
                spaceInfo?.FreePercent,
                lowFreeSpaceThresholdPercent,
                language);

            string diskId = BuildStableDiskId(serial, friendlyName, disk.PhysicalIndex);

            snapshots.Add(new DiskSnapshot
            {
                DiskId = diskId,
                PhysicalIndex = disk.PhysicalIndex,
                FriendlyName = string.IsNullOrWhiteSpace(friendlyName) ? $"Disco Físico {disk.PhysicalIndex}" : friendlyName.Trim(),
                SerialNumber = serial?.Trim(),
                BusType = busType,
                MediaKind = mediaKind,
                SizeBytes = disk.SizeBytes,
                IsWindowsReadOnly = isReadOnly,
                DriveLetters = spaceInfo?.DriveLetters ?? Array.Empty<string>(),
                FreeSpacePercent = spaceInfo?.FreePercent,
                TotalVolumeBytes = spaceInfo?.TotalBytes,
                FreeVolumeBytes = spaceInfo?.FreeBytes,
                Smart = smart,
                CompositeHealth = evaluation.CompositeHealth,
                HealthBreakdown = evaluation.BreakdownSummary,
                Alerts = evaluation.Alerts
            });
        }

        var uniqueIds = DeduplicateDiskIds(snapshots.Select(s => (s.DiskId, s.PhysicalIndex)).ToArray());
        for (int i = 0; i < snapshots.Count; i++)
        {
            if (!string.Equals(snapshots[i].DiskId, uniqueIds[i], StringComparison.Ordinal))
            {
                snapshots[i] = snapshots[i] with { DiskId = uniqueIds[i] };
            }
        }

        return new HealthSnapshotFile(DateTimeOffset.UtcNow, snapshots);
    }

    private static SmartHealthData ReadSmartForDisk(
        Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        int physicalIndex,
        DiskBusType busType,
        DiskMediaKind mediaKind,
        MsftDiskMeta? msftInfo)
    {
        if (busType == DiskBusType.Usb)
        {
            return BuildFallbackOrUnavailableSmart(busType, 0, msftInfo, "Disco USB externo sem passthrough SMART na v1");
        }

        // Try NVMe first for NVMe or unknown SSDs
        if (busType is DiskBusType.Nvme or DiskBusType.Unknown or DiskBusType.Scsi)
        {
            byte[]? nvmeLog = NativeStorageInterop.TryReadNvmeHealthLogPage(handle);
            if (nvmeLog is not null)
            {
                return NvmeSmartParser.Parse(nvmeLog);
            }
        }

        // Try SATA SMART
        if (busType != DiskBusType.Nvme)
        {
            byte[]? sataBuf = NativeStorageInterop.TryReadSataSmartData(handle, physicalIndex);
            if (sataBuf is not null)
            {
                return SataSmartParser.Parse(sataBuf, mediaKind);
            }
        }

        return BuildFallbackOrUnavailableSmart(busType, 0, msftInfo, "Controladora não respondeu à leitura SMART direta");
    }

    private static SmartHealthData BuildFallbackOrUnavailableSmart(
        DiskBusType busType,
        int win32Error,
        MsftDiskMeta? msftInfo,
        string? customReason = null)
    {
        if (NativeStorageInterop.IsAccessDenied(win32Error))
        {
            return new SmartHealthData
            {
                Source = HealthSource.Unavailable,
                WmiHealthStatus = msftInfo?.HealthStatus,
                UnavailableReason = "Permissão de Administrador necessária para ler SMART/NVMe"
            };
        }

        if (msftInfo is not null && (msftInfo.WmiWear.HasValue || msftInfo.WmiTemperatureC.HasValue || !string.IsNullOrWhiteSpace(msftInfo.HealthStatus)))
        {
            return new SmartHealthData
            {
                Source = HealthSource.WindowsWmiPartial,
                WmiWear = msftInfo.WmiWear,
                TemperatureC = msftInfo.WmiTemperatureC,
                WmiHealthStatus = msftInfo.HealthStatus,
                UnavailableReason = customReason ?? "Leitura parcial via Windows — blocos reserva não verificados"
            };
        }

        return new SmartHealthData
        {
            Source = HealthSource.Unavailable,
            UnavailableReason = customReason ?? (busType == DiskBusType.Usb
                ? "Disco USB externo sem suporte SMART nesta versão"
                : "SMART indisponível para este dispositivo")
        };
    }

    public static string BuildStableDiskId(string? serial, string friendlyName, int index)
    {
        string raw = !string.IsNullOrWhiteSpace(serial) ? serial.Trim() : $"{friendlyName.Trim()}_{index}";
        return Regex.Replace(raw, @"[^A-Za-z0-9_\-]", "_").ToUpperInvariant();
    }

    public static IReadOnlyList<string> DeduplicateDiskIds(IReadOnlyList<(string DiskId, int PhysicalIndex)> items)
    {
        var counts = items
            .GroupBy(x => x.DiskId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(items.Count);

        foreach (var (diskId, physicalIndex) in items)
        {
            string candidate = counts[diskId] > 1 ? $"{diskId}_DISK{physicalIndex}" : diskId;
            int suffix = 1;
            while (!seen.Add(candidate))
            {
                candidate = $"{diskId}_DISK{physicalIndex}_{suffix++}";
            }
            result.Add(candidate);
        }

        return result;
    }

    private static DiskBusType InferBusType(string? interfaceType, string friendlyName)
    {
        if (friendlyName.Contains("NVMe", StringComparison.OrdinalIgnoreCase))
        {
            return DiskBusType.Nvme;
        }
        if (string.Equals(interfaceType, "USB", StringComparison.OrdinalIgnoreCase))
        {
            return DiskBusType.Usb;
        }
        if (string.Equals(interfaceType, "IDE", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(interfaceType, "SATA", StringComparison.OrdinalIgnoreCase))
        {
            return DiskBusType.Sata;
        }
        if (string.Equals(interfaceType, "SCSI", StringComparison.OrdinalIgnoreCase))
        {
            return DiskBusType.Scsi;
        }
        return DiskBusType.Unknown;
    }

    public static DiskMediaKind InferMediaKind(DiskBusType busType, string friendlyName)
    {
        if (busType == DiskBusType.Nvme)
        {
            return DiskMediaKind.Ssd;
        }

        string name = friendlyName ?? string.Empty;
        if (name.Contains("SSD", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("NVMe", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Solid State", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(name, @"\b(EVO|QVO|MX500|BX500|KC600|A400|SA400|UV500|CS900|SU650|SU800|SN\d{3}|SX\d{4})\b", RegexOptions.IgnoreCase))
        {
            return DiskMediaKind.Ssd;
        }

        if (name.Contains("HDD", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(name, @"\b(WDC\s+WD\d+[A-Z0-9]*|ST\d{3,4}[A-Z]{2}\d*|TOSHIBA\s+(DT|HD|MQ)\w*|Barracuda|IronWolf|SkyHawk|Caviar)\b", RegexOptions.IgnoreCase))
        {
            return DiskMediaKind.Hdd;
        }

        return DiskMediaKind.Unknown;
    }

    private sealed record WmiDiskDriveInfo(int PhysicalIndex, string FriendlyName, string? SerialNumber, string? InterfaceType, ulong SizeBytes);

    private sealed record MsftDiskMeta(
        string? FriendlyName,
        DiskBusType BusType,
        DiskMediaKind MediaKind,
        bool IsReadOnly,
        string? HealthStatus,
        int? WmiWear,
        int? WmiTemperatureC);

    private static List<WmiDiskDriveInfo> QueryWmiDiskDrives()
    {
        var list = new List<WmiDiskDriveInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Index, Model, SerialNumber, InterfaceType, Size FROM Win32_DiskDrive");
            foreach (ManagementObject obj in searcher.Get())
            {
                int index = Convert.ToInt32(obj["Index"] ?? 0);
                string model = Convert.ToString(obj["Model"]) ?? $"Disco {index}";
                string? serial = Convert.ToString(obj["SerialNumber"]);
                string? iface = Convert.ToString(obj["InterfaceType"]);
                ulong size = obj["Size"] is not null ? Convert.ToUInt64(obj["Size"]) : 0UL;
                list.Add(new WmiDiskDriveInfo(index, model.Trim(), serial?.Trim(), iface, size));
            }
        }
        catch
        {
            // Ignore WMI enumeration failure
        }

        return list;
    }

    private static Dictionary<int, MsftDiskMeta> QueryMsftPhysicalDiskMetadata()
    {
        var map = new Dictionary<int, MsftDiskMeta>();
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            var reliabilityByDeviceId = new Dictionary<string, (int? Wear, int? Temp)>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var relSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, Wear, Temperature FROM MSFT_StorageReliabilityCounter"));
                foreach (ManagementObject rel in relSearcher.Get())
                {
                    string? devId = Convert.ToString(rel["DeviceId"]);
                    if (string.IsNullOrWhiteSpace(devId))
                    {
                        continue;
                    }

                    int? wear = rel["Wear"] is not null ? Convert.ToInt32(rel["Wear"]) : null;
                    int? temp = rel["Temperature"] is not null ? Convert.ToInt32(rel["Temperature"]) : null;
                    if (temp is <= 0 or > 150) temp = null;
                    reliabilityByDeviceId[devId] = (wear, temp);
                }
            }
            catch
            {
                // Requires admin on modern Windows; silently skip
            }

            using var diskSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus, OperationalStatus FROM MSFT_PhysicalDisk"));
            foreach (ManagementObject disk in diskSearcher.Get())
            {
                string? devId = Convert.ToString(disk["DeviceId"]);
                if (!int.TryParse(devId, out int idx))
                {
                    continue;
                }

                string? friendly = Convert.ToString(disk["FriendlyName"]);
                int mediaRaw = disk["MediaType"] is not null ? Convert.ToInt32(disk["MediaType"]) : 0;
                int busRaw = disk["BusType"] is not null ? Convert.ToInt32(disk["BusType"]) : 0;
                int healthRaw = disk["HealthStatus"] is not null ? Convert.ToInt32(disk["HealthStatus"]) : -1;

                DiskMediaKind mediaKind = mediaRaw switch
                {
                    4 => DiskMediaKind.Ssd,
                    3 => DiskMediaKind.Hdd,
                    _ => DiskMediaKind.Unknown
                };

                DiskBusType busType = busRaw switch
                {
                    17 => DiskBusType.Nvme,
                    11 => DiskBusType.Sata,
                    7 => DiskBusType.Usb,
                    1 or 10 => DiskBusType.Scsi,
                    _ => DiskBusType.Unknown
                };

                string? healthText = healthRaw switch
                {
                    0 => "Healthy",
                    1 => "Warning",
                    2 => "Unhealthy",
                    _ => null
                };

                bool isReadOnly = false;
                if (disk["OperationalStatus"] is ushort[] opStatuses)
                {
                    // 0xD002 / ReadOnly is rare on PhysicalDisk, also check MSFT_Disk below
                    isReadOnly = opStatuses.Any(s => s == 53250);
                }

                reliabilityByDeviceId.TryGetValue(devId!, out var relData);
                map[idx] = new MsftDiskMeta(friendly, busType, mediaKind, isReadOnly, healthText, relData.Wear, relData.Temp);
            }

            try
            {
                using var msftDiskSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Number, IsReadOnly FROM MSFT_Disk"));
                foreach (ManagementObject d in msftDiskSearcher.Get())
                {
                    if (d["Number"] is null || d["IsReadOnly"] is null) continue;
                    int num = Convert.ToInt32(d["Number"]);
                    bool ro = Convert.ToBoolean(d["IsReadOnly"]);
                    if (ro && map.TryGetValue(num, out var existing))
                    {
                        map[num] = existing with { IsReadOnly = true };
                    }
                }
            }
            catch
            {
                // Best effort
            }
        }
        catch
        {
            // Ignore storage namespace failure
        }

        return map;
    }
}

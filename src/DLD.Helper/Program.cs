using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using DLD.Helper.Optimizers;

namespace DLD.Helper;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            return 1;
        }

        TryClearLastError();

        try
        {
            string cmd = args[0].ToLowerInvariant();
            string? volumeArg = ParseNamedArg(args, "--volume");

            switch (cmd)
            {
                case "--check-schedule":
                    return TaskSchedulerManager.IsScheduleInstalled() ? 0 : 2;

                case "--scan-health":
                    if (!ElevationGuard.IsElevated()) return ElevationGuard.ExitCodeAccessDenied;
                    RunHealthScan();
                    return 0;

                case "--scan-volume":
                    if (!ElevationGuard.IsElevated()) return ElevationGuard.ExitCodeAccessDenied;
                    string? vol = volumeArg ?? (args.Length >= 2 ? args[1] : null);
                    RunVolumeIntegrityScan(vol);
                    return 0;

                case "--install-schedule":
                    if (!ElevationGuard.IsElevated()) return ElevationGuard.ExitCodeAccessDenied;
                    TaskSchedulerManager.InstallHourlySchedule();
                    RunHealthScan();
                    return 0;

                case "--remove-schedule":
                    if (!ElevationGuard.IsElevated()) return ElevationGuard.ExitCodeAccessDenied;
                    TaskSchedulerManager.RemoveHourlySchedule();
                    return 0;

                case "--check-optimizations":
                    WriteOptimizerStatusSnapshot();
                    return 0;

                case "--optimize":
                    if (!ElevationGuard.IsElevated()) return ElevationGuard.ExitCodeAccessDenied;
                    if (args.Length < 2 || !Enum.TryParse<OptimizationId>(args[1], ignoreCase: true, out var optId))
                    {
                        return 2;
                    }
                    CreateCoordinator().Apply(optId, volumeArg);
                    WriteOptimizerStatusSnapshot();
                    return 0;

                case "--revert":
                    if (!ElevationGuard.IsElevated()) return ElevationGuard.ExitCodeAccessDenied;
                    if (args.Length < 2 || !Enum.TryParse<OptimizationId>(args[1], ignoreCase: true, out var revId))
                    {
                        return 2;
                    }
                    CreateCoordinator().Revert(revId, volumeArg);
                    WriteOptimizerStatusSnapshot();
                    return 0;

                default:
                    return 2;
            }
        }
        catch (Exception ex)
        {
            TryWriteLastError(ex.Message);
            return 1;
        }
    }

    private static void RunHealthScan()
    {
        var settings = JsonAtomicStore.TryRead<UserSettings>(RuntimeEnvironmentInfo.GetUserSettingsPath()) ?? new UserSettings();
        var scanner = new PhysicalDiskScanner();
        var snapshot = scanner.ScanAllDisks(settings.LowFreeSpaceWarningPercent, settings.Language);

        JsonAtomicStore.WriteAtomic(
            RuntimeEnvironmentInfo.GetHealthSnapshotPath(),
            snapshot,
            grantUsersReadAccess: true);

        var historyEntries = snapshot.Disks.Select(d => new HealthHistoryEntry(
            snapshot.CapturedAtUtc,
            d.DiskId,
            d.CompositeHealth,
            d.Smart.PercentageUsed,
            d.Smart.AvailableSpare,
            d.Smart.DataUnitsWrittenBytes,
            d.Smart.MediaErrors,
            d.Smart.TemperatureC));

        HistoryLogStore.AppendIfDue(
            RuntimeEnvironmentInfo.GetHistoryLogPath(),
            historyEntries,
            grantUsersReadAccess: true);
    }

    private static void RunVolumeIntegrityScan(string? rawVolume)
    {
        if (string.IsNullOrWhiteSpace(rawVolume))
        {
            throw new ArgumentException("Informe o volume a verificar (ex.: C:).");
        }

        string norm = rawVolume.Trim().TrimEnd('\\').ToUpperInvariant();
        if (norm.Length == 1 && char.IsLetter(norm[0])) norm += ":";
        if (norm.Length != 2 || !char.IsLetter(norm[0]) || norm[1] != ':')
        {
            throw new ArgumentException($"Volume inválido: {rawVolume}");
        }

        // Online read-only NTFS scan (no reboot, no destructive writes); allow up to 10 minutes on large volumes
        var (exitCode, output) = ProcessRunner.Run("chkdsk.exe", $"{norm} /scan", timeoutMs: 600_000);
        string excerpt = output.Length > 1500 ? output[^1500..] : output;

        var result = new VolumeScanResult(
            DateTimeOffset.UtcNow,
            norm,
            exitCode,
            exitCode == 0,
            excerpt);

        JsonAtomicStore.WriteAtomic(
            RuntimeEnvironmentInfo.GetVolumeScanResultPath(),
            result,
            grantUsersReadAccess: false);
    }

    private static void WriteOptimizerStatusSnapshot()
    {
        var (isSystemSsd, secondarySsdVolumes) = DetectSsdVolumes();
        var coordinator = CreateCoordinator(isSystemSsd);
        var items = coordinator.CheckAll(secondarySsdVolumes);

        var status = new OptimizerStatusSnapshot(DateTimeOffset.UtcNow, items, secondarySsdVolumes);
        JsonAtomicStore.WriteAtomic(
            RuntimeEnvironmentInfo.GetOptimizerStatusPath(),
            status,
            grantUsersReadAccess: false);
    }

    private static OptimizerCoordinator CreateCoordinator(bool? isSystemSsdOverride = null)
    {
        bool isSystemSsd = isSystemSsdOverride ?? DetectSsdVolumes().IsSystemSsd;
        var actions = new IOptimizationAction[]
        {
            new TrimOptimization(),
            new HibernationOptimization(),
            new NtfsLastAccessOptimization(),
            new SearchIndexingOptimization(),
            new SysMainOptimization(() => isSystemSsd)
        };

        return new OptimizerCoordinator(actions, RuntimeEnvironmentInfo.GetOptimizerBackupPath());
    }

    private static (bool IsSystemSsd, List<string> SecondarySsdVolumes) DetectSsdVolumes()
    {
        string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Trim().TrimEnd('\\').ToUpperInvariant();
        var snapshot = JsonAtomicStore.TryRead<HealthSnapshotFile>(RuntimeEnvironmentInfo.GetHealthSnapshotPath());
        var disks = snapshot?.Disks ?? LiveMetricsProvider.EnumerateBasicDisksWithoutElevation();

        bool isSystemSsd = false;
        var secondary = new List<string>();

        foreach (var disk in disks)
        {
            bool isSsd = disk.MediaKind == DiskMediaKind.Ssd || disk.BusType == DiskBusType.Nvme;
            if (!isSsd) continue;

            foreach (string letter in disk.DriveLetters)
            {
                string norm = letter.Trim().TrimEnd('\\').ToUpperInvariant();
                if (norm.Equals(sysDrive, StringComparison.OrdinalIgnoreCase))
                {
                    isSystemSsd = true;
                }
                else if (!secondary.Contains(norm, StringComparer.OrdinalIgnoreCase))
                {
                    secondary.Add(norm);
                }
            }
        }

        secondary.Sort(StringComparer.OrdinalIgnoreCase);
        return (isSystemSsd, secondary);
    }

    private static string? ParseNamedArg(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static void TryClearLastError()
    {
        try
        {
            string errPath = Path.Combine(RuntimeEnvironmentInfo.GetProgramDataDir(), "helper_last_error.txt");
            if (File.Exists(errPath))
            {
                File.Delete(errPath);
            }
        }
        catch { /* ignore */ }
    }

    private static void TryWriteLastError(string message)
    {
        try
        {
            string errPath = Path.Combine(RuntimeEnvironmentInfo.GetProgramDataDir(), "helper_last_error.txt");
            Directory.CreateDirectory(RuntimeEnvironmentInfo.GetProgramDataDir());
            File.WriteAllText(errPath, $"[{DateTimeOffset.Now:O}] {message}");
        }
        catch { /* ignore */ }
    }
}

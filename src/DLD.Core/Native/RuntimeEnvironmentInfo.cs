using System.Runtime.InteropServices;

namespace DLD.Core.Native;

public static class RuntimeEnvironmentInfo
{
    public const string AppFolderName = "DLD_Disk";
    public const string HelperAliasName = "dld-disk-helper.exe";
    public const string ScheduledTaskName = "DLD_Disk_HealthMonitor";
    public const string MsixStartupTaskId = "DldDiskStartup";

    private const int AppModelErrorNoPackage = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, char[]? packageFullName);

    public static bool IsPackagedMsix()
    {
        try
        {
            int length = 0;
            int result = GetCurrentPackageFullName(ref length, null);
            return result != AppModelErrorNoPackage && length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static string GetProgramDataDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), AppFolderName);

    public static string GetLocalAppDataDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName);

    public static string GetHealthSnapshotPath() => Path.Combine(GetProgramDataDir(), "health_snapshot.json");
    public static string GetHistoryLogPath() => Path.Combine(GetProgramDataDir(), "history.jsonl");
    public static string GetOptimizerBackupPath() => Path.Combine(GetProgramDataDir(), "optimizer_backup.json");
    public static string GetOptimizerStatusPath() => Path.Combine(GetLocalAppDataDir(), "optimizer_status.json");
    public static string GetVolumeScanResultPath() => Path.Combine(GetLocalAppDataDir(), "volume_scan_result.json");
    public static string GetUserSettingsPath() => Path.Combine(GetLocalAppDataDir(), "settings.json");

    public static string GetHelperExecutablePath() =>
        ResolveHelperExecutablePath(IsPackagedMsix(), AppContext.BaseDirectory, GetAppExecutionAliasPath(), File.Exists);

    public static string ResolveHelperExecutablePath(
        bool isPackagedMsix,
        string baseDir,
        string aliasPath,
        Func<string, bool> fileExists)
    {
        string localHelper = Path.Combine(baseDir, "DLD.Helper.exe");

        // In MSIX packaged mode, prefer AppExecutionAlias so DLD.Helper retains package identity
        // and schedules the update-proof alias rather than a versioned WindowsApps path.
        if (isPackagedMsix && fileExists(aliasPath))
        {
            return aliasPath;
        }

        if (fileExists(localHelper))
        {
            return localHelper;
        }

        if (fileExists(aliasPath))
        {
            return aliasPath;
        }

        return localHelper;
    }

    public static string GetHelperScheduledCommand()
    {
        if (IsPackagedMsix())
        {
            return GetAppExecutionAliasPath();
        }

        return Path.Combine(AppContext.BaseDirectory, "DLD.Helper.exe");
    }

    public static string GetAppExecutionAliasPath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WindowsApps",
            HelperAliasName);
}

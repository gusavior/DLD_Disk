namespace DLD.Core.Models;

public enum DiskBusType
{
    Unknown = 0,
    Nvme = 1,
    Sata = 2,
    Usb = 3,
    Scsi = 4
}

public enum DiskMediaKind
{
    Unknown = 0,
    Ssd = 1,
    Hdd = 2
}

public enum AlertSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

public enum HealthSource
{
    Unavailable = 0,
    NvmeDirect = 1,
    SataDirect = 2,
    WindowsWmiPartial = 3
}

public sealed record DiskAlert(
    string Code,
    AlertSeverity Severity,
    string Title,
    string Message);

public sealed record SmartHealthData
{
    public HealthSource Source { get; init; } = HealthSource.Unavailable;
    public byte CriticalWarning { get; init; }
    public int? AvailableSpare { get; init; }
    public int? AvailableSpareThreshold { get; init; }
    public int? PercentageUsed { get; init; }
    public int? TemperatureC { get; init; }
    public ulong? DataUnitsWrittenBytes { get; init; }
    public ulong? PowerOnHours { get; init; }
    public ulong? MediaErrors { get; init; }
    public ulong? ReallocatedSectors { get; init; }
    public ulong? PendingSectors { get; init; }
    public ulong? UncorrectableSectors { get; init; }
    public int? SataLifeRemaining { get; init; }
    public int? WmiWear { get; init; }
    public string? WmiHealthStatus { get; init; }
    public string? UnavailableReason { get; init; }
}

public sealed record HealthEvaluationResult(
    int? CompositeHealth,
    IReadOnlyList<DiskAlert> Alerts,
    string BreakdownSummary);

public sealed record DiskSpaceInfo(
    ulong TotalBytes,
    ulong FreeBytes,
    IReadOnlyList<string> DriveLetters)
{
    public double? FreePercent => TotalBytes > 0
        ? Math.Clamp((double)FreeBytes / TotalBytes * 100.0, 0.0, 100.0)
        : null;
}

public sealed record DiskSnapshot
{
    public required string DiskId { get; init; }
    public int PhysicalIndex { get; init; }
    public required string FriendlyName { get; init; }
    public string? SerialNumber { get; init; }
    public DiskBusType BusType { get; init; }
    public DiskMediaKind MediaKind { get; init; }
    public ulong SizeBytes { get; init; }
    public bool IsWindowsReadOnly { get; init; }
    public IReadOnlyList<string> DriveLetters { get; init; } = Array.Empty<string>();
    public double? FreeSpacePercent { get; init; }
    public ulong? TotalVolumeBytes { get; init; }
    public ulong? FreeVolumeBytes { get; init; }
    public required SmartHealthData Smart { get; init; }
    public int? CompositeHealth { get; init; }
    public string HealthBreakdown { get; init; } = string.Empty;
    public IReadOnlyList<DiskAlert> Alerts { get; init; } = Array.Empty<DiskAlert>();
}

public sealed record HealthSnapshotFile(
    DateTimeOffset CapturedAtUtc,
    IReadOnlyList<DiskSnapshot> Disks);

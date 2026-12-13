namespace DLD.Core.Models;

public enum OptimizationId
{
    Trim = 0,
    Hibernation = 1,
    NtfsLastAccess = 2,
    SearchIndexing = 3,
    SysMain = 4
}

public sealed record OptimizationItemStatus(
    OptimizationId Id,
    string Title,
    string Description,
    string TradeOff,
    bool IsApplicable,
    bool IsApplied,
    bool CanRevert,
    string CurrentStateText,
    string? TargetVolume = null);

public sealed record OptimizationBackupEntry(
    string Key,
    OptimizationId Id,
    string? TargetVolume,
    string OriginalValue,
    DateTimeOffset CapturedAtUtc);

public sealed record OptimizerBackupFile
{
    private Dictionary<string, OptimizationBackupEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, OptimizationBackupEntry> Entries
    {
        get => _entries;
        init => _entries = value is not null
            ? new Dictionary<string, OptimizationBackupEntry>(value, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, OptimizationBackupEntry>(StringComparer.OrdinalIgnoreCase);
    }
}

public sealed record OptimizerStatusSnapshot(
    DateTimeOffset CheckedAtUtc,
    IReadOnlyList<OptimizationItemStatus> Items,
    IReadOnlyList<string> SecondarySsdVolumes);

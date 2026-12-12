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
    public Dictionary<string, OptimizationBackupEntry> Entries { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record OptimizerStatusSnapshot(
    DateTimeOffset CheckedAtUtc,
    IReadOnlyList<OptimizationItemStatus> Items,
    IReadOnlyList<string> SecondarySsdVolumes);

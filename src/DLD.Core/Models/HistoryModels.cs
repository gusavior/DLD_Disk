namespace DLD.Core.Models;

public sealed record HealthHistoryEntry(
    DateTimeOffset CapturedAtUtc,
    string DiskId,
    int? CompositeHealth,
    int? PercentageUsed,
    int? AvailableSpare,
    ulong? DataUnitsWrittenBytes,
    ulong? MediaErrors,
    int? TemperatureC);

public sealed record LifespanEstimate(
    bool HasEnoughData,
    int DaysObserved,
    double? AverageGbPerDay,
    double? ProjectedTbPerYear,
    double? EstimatedRemainingYears,
    string SummaryText);

public enum MediaErrorTrendKind
{
    NotApplicable = 0,
    Zero = 1,
    Initial = 2,
    Stable = 3,
    Increasing = 4
}

public sealed record MediaErrorTrend(
    MediaErrorTrendKind Kind,
    ulong CurrentErrors,
    ulong DeltaErrors,
    int DaysObserved,
    string SummaryText);

public sealed record VolumeScanResult(
    DateTimeOffset ScannedAtUtc,
    string Volume,
    int ExitCode,
    bool IsClean,
    string OutputExcerpt);

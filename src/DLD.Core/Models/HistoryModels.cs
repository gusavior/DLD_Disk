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

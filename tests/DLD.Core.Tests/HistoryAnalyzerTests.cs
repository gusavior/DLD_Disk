using DLD.Core.Health;
using DLD.Core.Models;
using Xunit;

namespace DLD.Core.Tests;

public sealed class HistoryAnalyzerTests
{
    private const ulong OneGb = 1_000_000_000UL;

    [Fact]
    public void Analyze_LessThan7Days_ReturnsHasEnoughDataFalse()
    {
        var start = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var entries = new[]
        {
            new HealthHistoryEntry(start, "NVME-1", 98, 2, 100, 1000UL * OneGb, 0, 40),
            new HealthHistoryEntry(start.AddDays(5), "NVME-1", 98, 2, 100, 1250UL * OneGb, 0, 41)
        };

        var result = HistoryAnalyzer.Analyze(entries);

        Assert.False(result.HasEnoughData);
        Assert.Equal(5, result.DaysObserved);
    }

    [Fact]
    public void Analyze_10DaysStableWear_CalculatesGbPerDayAndTbPerYearWithoutFakeLifespan()
    {
        var start = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var entries = new[]
        {
            new HealthHistoryEntry(start, "NVME-1", 98, 2, 100, 1000UL * OneGb, 0, 40),
            new HealthHistoryEntry(start.AddDays(10), "NVME-1", 98, 2, 100, 1500UL * OneGb, 0, 41)
        };

        var result = HistoryAnalyzer.Analyze(entries);

        Assert.True(result.HasEnoughData);
        Assert.Equal(10, result.DaysObserved);
        Assert.NotNull(result.AverageGbPerDay);
        Assert.InRange(result.AverageGbPerDay!.Value, 49.9, 50.1);
        Assert.NotNull(result.ProjectedTbPerYear);
        Assert.InRange(result.ProjectedTbPerYear!.Value, 18.2, 18.3);
        Assert.Null(result.EstimatedRemainingYears);
        Assert.Contains("desgaste estável", result.SummaryText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Analyze_WithMeasurableWearDelta_EstimatesRemainingYears()
    {
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var entries = new[]
        {
            new HealthHistoryEntry(start, "NVME-1", 90, 10, 100, 10_000UL * OneGb, 0, 40),
            new HealthHistoryEntry(start.AddDays(30), "NVME-1", 88, 12, 100, 11_500UL * OneGb, 0, 41)
        };

        var result = HistoryAnalyzer.Analyze(entries);

        Assert.True(result.HasEnoughData);
        Assert.NotNull(result.EstimatedRemainingYears);
        // 2% in 30 days -> 88% remaining -> 1320 days (~3.61 years)
        Assert.InRange(result.EstimatedRemainingYears!.Value, 3.5, 3.7);
    }

    [Fact]
    public void Analyze_WithUserRatedTbw_EstimatesRemainingYearsFromBytesWritten()
    {
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var entries = new[]
        {
            new HealthHistoryEntry(start, "NVME-1", 98, 2, 100, 10_000UL * OneGb, 0, 40), // 10 TB
            new HealthHistoryEntry(start.AddDays(10), "NVME-1", 98, 2, 100, 10_500UL * OneGb, 0, 41) // 10.5 TB (50 GB/day = 18.25 TB/yr)
        };

        var result = HistoryAnalyzer.Analyze(entries, userRatedTbw: 300.0);

        Assert.True(result.HasEnoughData);
        Assert.NotNull(result.EstimatedRemainingYears);
        // (300 - 10.5) / 18.25 ~= 15.86 years
        Assert.InRange(result.EstimatedRemainingYears!.Value, 15.5, 16.2);
    }

    [Fact]
    public void Analyze_CounterResetOrNegativeDelta_ReturnsHasEnoughDataFalse()
    {
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var entries = new[]
        {
            new HealthHistoryEntry(start, "NVME-1", 95, 5, 100, 5000UL * OneGb, 0, 40),
            new HealthHistoryEntry(start.AddDays(15), "NVME-1", 95, 5, 100, 1000UL * OneGb, 0, 41)
        };

        var result = HistoryAnalyzer.Analyze(entries);

        Assert.False(result.HasEnoughData);
        Assert.Null(result.AverageGbPerDay);
    }
}

using System.Text.Json;
using DLD.Core.Health;
using DLD.Core.Localization;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using DLD.Helper.Optimizers;
using Xunit;

namespace DLD.Core.Tests;

public sealed class V11FeaturesTests
{
    [Fact]
    public void Localization_AllThreeLanguagesHaveExactKeyParityAndNonEmptyValues()
    {
        var ptKeys = DldStrings.GetKeys(AppLanguage.PtBr);
        var enKeys = DldStrings.GetKeys(AppLanguage.EnUs);
        var esKeys = DldStrings.GetKeys(AppLanguage.EsEs);

        Assert.NotEmpty(ptKeys);
        Assert.Equal(ptKeys.OrderBy(k => k), enKeys.OrderBy(k => k));
        Assert.Equal(ptKeys.OrderBy(k => k), esKeys.OrderBy(k => k));

        foreach (string key in ptKeys)
        {
            Assert.False(string.IsNullOrWhiteSpace(DldStrings.Get(key, AppLanguage.PtBr)), $"Empty pt-BR key: {key}");
            Assert.False(string.IsNullOrWhiteSpace(DldStrings.Get(key, AppLanguage.EnUs)), $"Empty en-US key: {key}");
            Assert.False(string.IsNullOrWhiteSpace(DldStrings.Get(key, AppLanguage.EsEs)), $"Empty es-ES key: {key}");
        }
    }

    [Fact]
    public void CompositeHealthCalculator_LocalizesAlertsForEnglishAndSpanish()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            CriticalWarning = 0x08,
            PercentageUsed = 10,
            AvailableSpare = 100,
            AvailableSpareThreshold = 10
        };

        var en = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, 40, 15, AppLanguage.EnUs);
        var es = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, 40, 15, AppLanguage.EsEs);

        Assert.Contains(en.Alerts, a => a.Code == "DISK_READ_ONLY" && a.Title.Contains("Read-Only", StringComparison.OrdinalIgnoreCase) && a.Message.Contains("Back up", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(es.Alerts, a => a.Code == "DISK_READ_ONLY" && a.Title.Contains("solo lectura", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MediaErrorTrend_DetectsStableAndIncreasingErrors()
    {
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        var stableEntries = new[]
        {
            new HealthHistoryEntry(t0, "NETAC", 70, 5, 99, 39_000_000_000_000UL, 19, 40),
            new HealthHistoryEntry(t0.AddDays(5), "NETAC", 70, 5, 99, 39_200_000_000_000UL, 19, 41)
        };
        var stable = HistoryAnalyzer.AnalyzeMediaErrorTrend(stableEntries, AppLanguage.PtBr);
        Assert.Equal(MediaErrorTrendKind.Stable, stable.Kind);
        Assert.Equal(19UL, stable.CurrentErrors);
        Assert.Equal(0UL, stable.DeltaErrors);

        var risingEntries = new[]
        {
            new HealthHistoryEntry(t0, "NETAC", 70, 5, 99, 39_000_000_000_000UL, 19, 40),
            new HealthHistoryEntry(t0.AddDays(3), "NETAC", 70, 5, 99, 39_200_000_000_000UL, 22, 41)
        };
        var rising = HistoryAnalyzer.AnalyzeMediaErrorTrend(risingEntries, AppLanguage.EnUs);
        Assert.Equal(MediaErrorTrendKind.Increasing, rising.Kind);
        Assert.Equal(22UL, rising.CurrentErrors);
        Assert.Equal(3UL, rising.DeltaErrors);
    }

    [Fact]
    public void PhysicalDiskScanner_InfersSataSsdAndHddFromModelNameWhenWmiUnknown()
    {
        Assert.Equal(DiskMediaKind.Ssd, PhysicalDiskScanner.InferMediaKind(DiskBusType.Sata, "Samsung 870 EVO 1TB"));
        Assert.Equal(DiskMediaKind.Ssd, PhysicalDiskScanner.InferMediaKind(DiskBusType.Sata, "Crucial MX500"));
        Assert.Equal(DiskMediaKind.Hdd, PhysicalDiskScanner.InferMediaKind(DiskBusType.Sata, "WDC WD10EARS-00Y5B1"));
        Assert.Equal(DiskMediaKind.Hdd, PhysicalDiskScanner.InferMediaKind(DiskBusType.Sata, "ST2000DM008-2FR102"));
    }

    [Fact]
    public void OptimizerCoordinator_BuildKey_NormalizesBareDriveLetter()
    {
        string k1 = OptimizerCoordinator.BuildKey(OptimizationId.SearchIndexing, "d");
        string k2 = OptimizerCoordinator.BuildKey(OptimizationId.SearchIndexing, "D:\\");

        Assert.Equal("SearchIndexing:D:", k1);
        Assert.Equal(k1, k2);
    }

    [Fact]
    public void JsonWithExplicitNullCollections_DeserializesWithoutNullReference()
    {
        const string json = """{"mutedDiskIds":null,"diskRatedTbwOverrides":null}""";
        var settings = JsonSerializer.Deserialize<UserSettings>(json, JsonAtomicStore.SerializerOptions);

        Assert.NotNull(settings);
        Assert.NotNull(settings!.MutedDiskIds);
        Assert.NotNull(settings.DiskRatedTbwOverrides);

        const string backupJson = """{"entries":null}""";
        var backup = JsonSerializer.Deserialize<OptimizerBackupFile>(backupJson, JsonAtomicStore.SerializerOptions);
        Assert.NotNull(backup);
        Assert.NotNull(backup!.Entries);
    }

    [Fact]
    public void TrimOptimization_ParsesLegacyAndExtendedBackupState()
    {
        var (legacyNotify, legacyDefrag) = TrimOptimization.ParseBackupState("1");
        Assert.Equal("1", legacyNotify);
        Assert.Null(legacyDefrag);

        var (extNotify, extDefrag) = TrimOptimization.ParseBackupState("0|Disabled");
        Assert.Equal("0", extNotify);
        Assert.Equal(false, extDefrag);
    }
}

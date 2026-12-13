using DLD.Core.Health;
using DLD.Core.Localization;
using DLD.Core.Models;
using Xunit;

namespace DLD.Core.Tests;

public sealed class V12ThemeAndAlertTests
{
    [Fact]
    public void Nvme_19StableMediaErrorsWith70Health_IsWarningAmberNotCritical()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 5,
            AvailableSpare = 99,
            AvailableSpareThreshold = 32,
            TemperatureC = 40,
            MediaErrors = 19
        };

        var result = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, freeSpacePercent: 37.0);

        Assert.Equal(70, result.CompositeHealth);
        var mediaAlert = Assert.Single(result.Alerts, a => a.Code == "NVME_MEDIA_ERRORS");
        Assert.Equal(AlertSeverity.Warning, mediaAlert.Severity);
        Assert.DoesNotContain(result.Alerts, a => a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void Nvme_Over100MediaErrors_IsCriticalRed()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 5,
            AvailableSpare = 99,
            AvailableSpareThreshold = 10,
            MediaErrors = 101
        };

        var result = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, freeSpacePercent: 50.0);

        Assert.Contains(result.Alerts, a => a.Code == "NVME_MEDIA_ERRORS" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void Nvme_RisingMediaErrors_UpgradesToCriticalRed()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 5,
            AvailableSpare = 99,
            AvailableSpareThreshold = 32,
            MediaErrors = 20
        };

        var result = CompositeHealthCalculator.Evaluate(
            smart,
            DiskMediaKind.Ssd,
            false,
            freeSpacePercent: 37.0,
            lowFreeSpaceThresholdPercent: 15,
            language: AppLanguage.PtBr,
            mediaErrorsIncreasing: true);

        Assert.Contains(result.Alerts, a => a.Code == "NVME_MEDIA_ERRORS" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void AppThemeMode_IncludesAll13ThemesWithLocalizedLabels()
    {
        var allModes = Enum.GetValues<AppThemeMode>();
        Assert.Equal(13, allModes.Length);

        string[] themeKeys =
        [
            "ThemeDark", "ThemeLight", "ThemeWindows",
            "ThemeCarbonRed", "ThemeGraphiteAmber", "ThemeCrimsonDark",
            "ThemeForestDark", "ThemeCalmBlueLight", "ThemeCalmGreenLight",
            "ThemeGamerPinkDark", "ThemeWhitePinkLight", "ThemeBlackGreen",
            "ThemeViceCityNeon"
        ];

        foreach (string key in themeKeys)
        {
            Assert.False(string.IsNullOrWhiteSpace(DldStrings.Get(key, AppLanguage.PtBr)));
            Assert.False(string.IsNullOrWhiteSpace(DldStrings.Get(key, AppLanguage.EnUs)));
            Assert.False(string.IsNullOrWhiteSpace(DldStrings.Get(key, AppLanguage.EsEs)));
        }
    }
}

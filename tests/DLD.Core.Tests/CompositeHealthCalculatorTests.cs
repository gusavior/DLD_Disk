using DLD.Core.Health;
using DLD.Core.Models;
using Xunit;

namespace DLD.Core.Tests;

public sealed class CompositeHealthCalculatorTests
{
    [Fact]
    public void Nvme_HealthyDrive_ReturnsExpectedScoreAndNoAlerts()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 4,
            AvailableSpare = 100,
            AvailableSpareThreshold = 10,
            TemperatureC = 41,
            MediaErrors = 0
        };

        var result = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 44.0);

        Assert.Equal(96, result.CompositeHealth);
        Assert.Empty(result.Alerts);
    }

    [Fact]
    public void Nvme_SpareDroppingEarly_ReducesHealthBeforeZero()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 20,
            AvailableSpare = 30,
            AvailableSpareThreshold = 10,
            TemperatureC = 42,
            MediaErrors = 0
        };

        var result = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 50.0);

        Assert.Equal(22, result.CompositeHealth);
        Assert.Contains(result.Alerts, a => a.Code == "NVME_SPARE_LOW" && a.Severity == AlertSeverity.Warning);
    }

    [Fact]
    public void Nvme_SpareAtThresholdOrBit0_CapsAt15AndRaisesCritical()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            CriticalWarning = 0x01,
            PercentageUsed = 15,
            AvailableSpare = 10,
            AvailableSpareThreshold = 10,
            TemperatureC = 40
        };

        var result = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 40.0);

        Assert.NotNull(result.CompositeHealth);
        Assert.InRange(result.CompositeHealth!.Value, 0, 15);
        Assert.Contains(result.Alerts, a => a.Severity == AlertSeverity.Critical && a.Message.Contains("Read-Only", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Nvme_ReadOnlyBit3_ForcesZeroAndCriticalAlert()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            CriticalWarning = 0x08,
            PercentageUsed = 30,
            AvailableSpare = 50,
            AvailableSpareThreshold = 10
        };

        var result = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 40.0);

        Assert.Equal(0, result.CompositeHealth);
        Assert.Contains(result.Alerts, a => a.Code == "DISK_READ_ONLY" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void Nvme_PercentageUsedOver100AndExtremeThresholds_ClampsSafely()
    {
        var worn = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 255,
            AvailableSpare = 50,
            AvailableSpareThreshold = 0
        };

        var wornResult = CompositeHealthCalculator.Evaluate(worn, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 50.0);
        Assert.Equal(0, wornResult.CompositeHealth);

        var threshold100 = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 10,
            AvailableSpare = 100,
            AvailableSpareThreshold = 100
        };

        var t100Result = CompositeHealthCalculator.Evaluate(threshold100, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 50.0);
        Assert.Equal(90, t100Result.CompositeHealth);
    }

    [Fact]
    public void WindowsReadOnly_ForcesZeroEvenWhenSmartHealthyOrUnavailable()
    {
        var unavailable = new SmartHealthData
        {
            Source = HealthSource.Unavailable,
            UnavailableReason = "Sem permissão SMART"
        };

        var r1 = CompositeHealthCalculator.Evaluate(unavailable, DiskMediaKind.Ssd, isWindowsReadOnly: true, freeSpacePercent: 30.0);
        Assert.Equal(0, r1.CompositeHealth);
        Assert.Contains(r1.Alerts, a => a.Code == "DISK_READ_ONLY" && a.Severity == AlertSeverity.Critical);

        var healthySmart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 5,
            AvailableSpare = 100,
            AvailableSpareThreshold = 10
        };

        var r2 = CompositeHealthCalculator.Evaluate(healthySmart, DiskMediaKind.Ssd, isWindowsReadOnly: true, freeSpacePercent: 30.0);
        Assert.Equal(0, r2.CompositeHealth);
        Assert.Contains(r2.Alerts, a => a.Code == "DISK_READ_ONLY" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void WmiPartialFallback_KeepsCompositeHealthNullWhenWritable()
    {
        var wmiOnly = new SmartHealthData
        {
            Source = HealthSource.WindowsWmiPartial,
            WmiWear = 10,
            WmiHealthStatus = "Healthy",
            TemperatureC = 40
        };

        var result = CompositeHealthCalculator.Evaluate(wmiOnly, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 40.0);

        Assert.Null(result.CompositeHealth);
    }

    [Fact]
    public void Sata_UncorrectableAndPendingSectors_AppliesCapsAndPenalties()
    {
        var uncorrectable = new SmartHealthData
        {
            Source = HealthSource.SataDirect,
            SataLifeRemaining = 95,
            UncorrectableSectors = 1
        };

        var rUnc = CompositeHealthCalculator.Evaluate(uncorrectable, DiskMediaKind.Ssd, isWindowsReadOnly: false, freeSpacePercent: 50.0);
        Assert.NotNull(rUnc.CompositeHealth);
        Assert.InRange(rUnc.CompositeHealth!.Value, 0, 30);
        Assert.Contains(rUnc.Alerts, a => a.Code == "SATA_UNCORRECTABLE_SECTORS" && a.Severity == AlertSeverity.Critical);

        var pending = new SmartHealthData
        {
            Source = HealthSource.SataDirect,
            PendingSectors = 2
        };

        var rPend = CompositeHealthCalculator.Evaluate(pending, DiskMediaKind.Hdd, isWindowsReadOnly: false, freeSpacePercent: 50.0);
        Assert.NotNull(rPend.CompositeHealth);
        Assert.InRange(rPend.CompositeHealth!.Value, 0, 45);
        Assert.Contains(rPend.Alerts, a => a.Code == "SATA_PENDING_SECTORS" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void Ssd_LowFreeSpace_GeneratesWarningUnder15AndCriticalUnder10()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 5,
            AvailableSpare = 100,
            AvailableSpareThreshold = 10
        };

        var warn = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, freeSpacePercent: 14.9, lowFreeSpaceThresholdPercent: 15);
        Assert.Contains(warn.Alerts, a => a.Code == "SSD_LOW_FREE_SPACE" && a.Severity == AlertSeverity.Warning);

        var crit = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, freeSpacePercent: 9.5, lowFreeSpaceThresholdPercent: 15);
        Assert.Contains(crit.Alerts, a => a.Code == "SSD_CRITICAL_FREE_SPACE" && a.Severity == AlertSeverity.Critical);

        var hdd = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Hdd, false, freeSpacePercent: 12.0, lowFreeSpaceThresholdPercent: 15);
        Assert.DoesNotContain(hdd.Alerts, a => a.Code is "SSD_LOW_FREE_SPACE" or "SSD_CRITICAL_FREE_SPACE");
    }

    [Fact]
    public void HighTemperature_RaisesAlertWithoutReducingHealthScore()
    {
        var hot = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            PercentageUsed = 4,
            AvailableSpare = 100,
            AvailableSpareThreshold = 10,
            TemperatureC = 76
        };

        var result = CompositeHealthCalculator.Evaluate(hot, DiskMediaKind.Ssd, false, freeSpacePercent: 50.0);

        Assert.Equal(96, result.CompositeHealth);
        Assert.Contains(result.Alerts, a => a.Code == "DISK_TEMP_CRITICAL" && a.Severity == AlertSeverity.Critical);
    }
}

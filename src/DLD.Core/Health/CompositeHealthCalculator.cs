using DLD.Core.Localization;
using DLD.Core.Models;

namespace DLD.Core.Health;

public static class CompositeHealthCalculator
{
    public static HealthEvaluationResult Evaluate(
        SmartHealthData smart,
        DiskMediaKind mediaKind,
        bool isWindowsReadOnly,
        double? freeSpacePercent,
        int lowFreeSpaceThresholdPercent = 15,
        AppLanguage language = AppLanguage.PtBr,
        bool mediaErrorsIncreasing = false)
    {
        AppLanguage lang = DldStrings.ResolveEffective(language);
        var alerts = new List<DiskAlert>();
        var breakdownParts = new List<string>();
        int? compositeHealth = null;

        bool nvmeReadOnlyBit = smart.Source == HealthSource.NvmeDirect && (smart.CriticalWarning & 0x08) != 0;
        bool effectiveReadOnly = isWindowsReadOnly || nvmeReadOnlyBit;

        if (smart.Source == HealthSource.NvmeDirect)
        {
            compositeHealth = EvaluateNvme(smart, alerts, breakdownParts, lang, mediaErrorsIncreasing);
        }
        else if (smart.Source == HealthSource.SataDirect)
        {
            compositeHealth = EvaluateSata(smart, mediaKind, alerts, breakdownParts, lang);
        }
        else if (smart.Source == HealthSource.WindowsWmiPartial)
        {
            breakdownParts.Add(DldStrings.Get("BreakdownWmiPartial", lang));
        }
        else
        {
            breakdownParts.Add(string.IsNullOrWhiteSpace(smart.UnavailableReason)
                ? DldStrings.Get("BreakdownUnavailable", lang)
                : $"{smart.UnavailableReason}");
        }

        if (effectiveReadOnly)
        {
            compositeHealth = 0;
            if (!alerts.Any(a => a.Code == "DISK_READ_ONLY"))
            {
                alerts.Insert(0, new DiskAlert(
                    "DISK_READ_ONLY",
                    AlertSeverity.Critical,
                    DldStrings.Get("AlertReadOnlyTitle", lang),
                    DldStrings.Get("AlertReadOnlyMsg", lang)));
            }
            breakdownParts.Add(DldStrings.Get("BreakdownReadOnlyCap", lang));
        }

        EvaluateTemperature(smart, mediaKind, alerts, lang);
        EvaluateFreeSpace(mediaKind, freeSpacePercent, lowFreeSpaceThresholdPercent, alerts, lang);

        var orderedAlerts = alerts
            .OrderByDescending(a => a.Severity)
            .ToArray();

        return new HealthEvaluationResult(
            compositeHealth,
            orderedAlerts,
            string.Join(" | ", breakdownParts));
    }

    private static int EvaluateNvme(SmartHealthData smart, List<DiskAlert> alerts, List<string> breakdown, AppLanguage lang, bool mediaErrorsIncreasing)
    {
        int percentageUsed = smart.PercentageUsed ?? 0;
        int wearScore = Math.Clamp(100 - percentageUsed, 0, 100);
        breakdown.Add(DldStrings.Format("BreakdownNvmeWear", lang, wearScore, percentageUsed));

        int spare = Math.Clamp(smart.AvailableSpare ?? 100, 0, 100);
        int threshold = Math.Clamp(smart.AvailableSpareThreshold ?? 10, 0, 100);

        int spareScore;
        if (threshold == 0 || threshold >= 100)
        {
            spareScore = spare;
        }
        else if (spare <= threshold)
        {
            spareScore = Math.Min(15, spare);
        }
        else
        {
            double normalized = ((spare - threshold) / (100.0 - threshold)) * 100.0;
            spareScore = Math.Clamp((int)Math.Round(normalized, MidpointRounding.AwayFromZero), 0, 100);
        }

        breakdown.Add(DldStrings.Format("BreakdownNvmeSpare", lang, spare, threshold, spareScore));

        ulong mediaErrors = smart.MediaErrors ?? 0;
        int mediaPenalty = mediaErrors switch
        {
            0 => 0,
            <= 10 => 10,
            <= 100 => 25,
            _ => 40
        };
        if (mediaPenalty > 0)
        {
            breakdown.Add(DldStrings.Format("BreakdownNvmeMediaErrors", lang, mediaErrors, mediaPenalty));
            // Stable historical media errors (1..100) show as Warning (amber); >100 or actively increasing errors escalate to Critical (red)
            AlertSeverity severity = (mediaErrors > 100 || mediaErrorsIncreasing)
                ? AlertSeverity.Critical
                : AlertSeverity.Warning;
            alerts.Add(new DiskAlert(
                "NVME_MEDIA_ERRORS",
                severity,
                DldStrings.Get("AlertNvmeMediaTitle", lang),
                DldStrings.Format("AlertNvmeMediaMsg", lang, mediaErrors)));
        }

        int health = Math.Clamp(Math.Min(wearScore, spareScore) - mediaPenalty, 0, 100);
        bool hasValidThreshold = threshold is > 0 and < 100;

        if ((smart.CriticalWarning & 0x01) != 0 || (hasValidThreshold && spare <= threshold))
        {
            health = Math.Min(health, 15);
            alerts.Add(new DiskAlert(
                "NVME_SPARE_CRITICAL",
                AlertSeverity.Critical,
                DldStrings.Get("AlertNvmeSpareCritTitle", lang),
                DldStrings.Format("AlertNvmeSpareCritMsg", lang, spare, threshold)));
        }
        else if (hasValidThreshold && spare < threshold + 15)
        {
            alerts.Add(new DiskAlert(
                "NVME_SPARE_LOW",
                AlertSeverity.Warning,
                DldStrings.Get("AlertNvmeSpareLowTitle", lang),
                DldStrings.Format("AlertNvmeSpareLowMsg", lang, spare)));
        }
        else if (spareScore < 50)
        {
            alerts.Add(new DiskAlert(
                "NVME_SPARE_LOW",
                AlertSeverity.Warning,
                DldStrings.Get("AlertNvmeSpareReducedTitle", lang),
                DldStrings.Format("AlertNvmeSpareReducedMsg", lang, spare, threshold)));
        }

        if ((smart.CriticalWarning & 0x04) != 0)
        {
            health = Math.Min(health, 20);
            alerts.Add(new DiskAlert(
                "NVME_RELIABILITY_DEGRADED",
                AlertSeverity.Critical,
                DldStrings.Get("AlertNvmeReliabilityTitle", lang),
                DldStrings.Get("AlertNvmeReliabilityMsg", lang)));
        }

        if ((smart.CriticalWarning & 0x10) != 0)
        {
            alerts.Add(new DiskAlert(
                "NVME_VOLATILE_BACKUP_FAILED",
                AlertSeverity.Warning,
                DldStrings.Get("AlertNvmeVolatileTitle", lang),
                DldStrings.Get("AlertNvmeVolatileMsg", lang)));
        }

        return Math.Clamp(health, 0, 100);
    }

    private static int EvaluateSata(SmartHealthData smart, DiskMediaKind mediaKind, List<DiskAlert> alerts, List<string> breakdown, AppLanguage lang)
    {
        int baseScore = mediaKind == DiskMediaKind.Ssd && smart.SataLifeRemaining.HasValue
            ? Math.Clamp(smart.SataLifeRemaining.Value, 0, 100)
            : 100;

        breakdown.Add(mediaKind == DiskMediaKind.Ssd && smart.SataLifeRemaining.HasValue
            ? DldStrings.Format("BreakdownSataLife", lang, baseScore)
            : DldStrings.Get("BreakdownSataBase", lang));

        int cap = 100;
        int penalty = 0;

        ulong uncorrectable = smart.UncorrectableSectors ?? 0;
        if (uncorrectable > 0)
        {
            cap = Math.Min(cap, 30);
            int p = (int)Math.Min(70UL, uncorrectable * 20UL);
            penalty += p;
            breakdown.Add(DldStrings.Format("BreakdownSataUncorr", lang, uncorrectable, p));
            alerts.Add(new DiskAlert(
                "SATA_UNCORRECTABLE_SECTORS",
                AlertSeverity.Critical,
                DldStrings.Get("AlertSataUncorrTitle", lang),
                DldStrings.Format("AlertSataUncorrMsg", lang, uncorrectable)));
        }

        ulong pending = smart.PendingSectors ?? 0;
        if (pending > 0)
        {
            cap = Math.Min(cap, 45);
            int p = (int)Math.Min(60UL, pending * 15UL);
            penalty += p;
            breakdown.Add(DldStrings.Format("BreakdownSataPending", lang, pending, p));
            alerts.Add(new DiskAlert(
                "SATA_PENDING_SECTORS",
                AlertSeverity.Critical,
                DldStrings.Get("AlertSataPendingTitle", lang),
                DldStrings.Format("AlertSataPendingMsg", lang, pending)));
        }

        ulong reallocated = smart.ReallocatedSectors ?? 0;
        if (reallocated > 0)
        {
            int p = reallocated switch
            {
                <= 5 => 10,
                <= 20 => 25,
                <= 50 => 45,
                _ => 70
            };
            penalty += p;
            breakdown.Add(DldStrings.Format("BreakdownSataRealloc", lang, reallocated, p));
            alerts.Add(new DiskAlert(
                "SATA_REALLOCATED_SECTORS",
                reallocated > 20 ? AlertSeverity.Critical : AlertSeverity.Warning,
                DldStrings.Get("AlertSataReallocTitle", lang),
                DldStrings.Format("AlertSataReallocMsg", lang, reallocated)));
        }

        return Math.Clamp(Math.Min(baseScore, cap) - penalty, 0, 100);
    }

    private static void EvaluateTemperature(SmartHealthData smart, DiskMediaKind mediaKind, List<DiskAlert> alerts, AppLanguage lang)
    {
        bool nvmeTempFlag = smart.Source == HealthSource.NvmeDirect && (smart.CriticalWarning & 0x02) != 0;
        int? temp = smart.TemperatureC;
        int warnLimit = mediaKind == DiskMediaKind.Hdd ? 50 : 65;
        int critLimit = mediaKind == DiskMediaKind.Hdd ? 58 : 75;

        if (nvmeTempFlag || (temp.HasValue && temp.Value >= critLimit))
        {
            string tempStr = temp.HasValue ? $"{temp.Value}°C" : DldStrings.Get("AlertTempAboveThreshold", lang);
            alerts.Add(new DiskAlert(
                "DISK_TEMP_CRITICAL",
                AlertSeverity.Critical,
                DldStrings.Get("AlertTempCritTitle", lang),
                DldStrings.Format("AlertTempCritMsg", lang, tempStr)));
        }
        else if (temp.HasValue && temp.Value >= warnLimit)
        {
            alerts.Add(new DiskAlert(
                "DISK_TEMP_HIGH",
                AlertSeverity.Warning,
                DldStrings.Get("AlertTempHighTitle", lang),
                DldStrings.Format("AlertTempHighMsg", lang, temp.Value)));
        }
    }

    private static void EvaluateFreeSpace(DiskMediaKind mediaKind, double? freeSpacePercent, int lowThreshold, List<DiskAlert> alerts, AppLanguage lang)
    {
        if (mediaKind != DiskMediaKind.Ssd || !freeSpacePercent.HasValue)
        {
            return;
        }

        double free = freeSpacePercent.Value;
        int clampedWarn = Math.Clamp(lowThreshold, 5, 30);
        string freeFormatted = free.ToString("0.#", DldStrings.GetCulture(lang));

        if (free < 10.0)
        {
            alerts.Add(new DiskAlert(
                "SSD_CRITICAL_FREE_SPACE",
                AlertSeverity.Critical,
                DldStrings.Get("AlertFreeCritTitle", lang),
                DldStrings.Format("AlertFreeCritMsg", lang, freeFormatted)));
        }
        else if (free < clampedWarn)
        {
            alerts.Add(new DiskAlert(
                "SSD_LOW_FREE_SPACE",
                AlertSeverity.Warning,
                DldStrings.Get("AlertFreeLowTitle", lang),
                DldStrings.Format("AlertFreeLowMsg", lang, clampedWarn, freeFormatted)));
        }
    }
}

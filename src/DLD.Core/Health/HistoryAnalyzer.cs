using System.Globalization;
using DLD.Core.Localization;
using DLD.Core.Models;

namespace DLD.Core.Health;

public static class HistoryAnalyzer
{
    private const double BytesPerGb = 1_000_000_000.0;
    private const double BytesPerTb = 1_000_000_000_000.0;
    private const int MinimumDaysRequired = 7;

    public static bool TryParseValidRatedTbw(string? input, out double tbw)
    {
        tbw = 0;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string normalized = input.Trim().Replace(',', '.');
        if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
        {
            return false;
        }

        if (!double.IsFinite(parsed) || parsed <= 0 || parsed > 1_000_000)
        {
            return false;
        }

        tbw = parsed;
        return true;
    }

    public static LifespanEstimate Analyze(
        IReadOnlyList<HealthHistoryEntry> entriesForDisk,
        double? userRatedTbw = null,
        AppLanguage language = AppLanguage.PtBr)
    {
        AppLanguage lang = DldStrings.ResolveEffective(language);
        var culture = DldStrings.GetCulture(lang);

        if (entriesForDisk.Count < 2)
        {
            return new LifespanEstimate(
                false,
                0,
                null,
                null,
                null,
                DldStrings.Get("HistoryCollectingInitial", lang));
        }

        var ordered = entriesForDisk
            .OrderBy(e => e.CapturedAtUtc)
            .ToArray();

        var first = ordered[0];
        var last = ordered[^1];
        double elapsedDays = (last.CapturedAtUtc - first.CapturedAtUtc).TotalDays;
        int wholeDays = (int)Math.Floor(elapsedDays);

        if (elapsedDays < MinimumDaysRequired)
        {
            return new LifespanEstimate(
                false,
                Math.Max(0, wholeDays),
                null,
                null,
                null,
                DldStrings.Format("HistoryCollectingDays", lang, Math.Max(0, wholeDays), MinimumDaysRequired));
        }

        double? avgGbPerDay = null;
        double? projectedTbPerYear = null;

        if (first.DataUnitsWrittenBytes.HasValue && last.DataUnitsWrittenBytes.HasValue)
        {
            if (last.DataUnitsWrittenBytes.Value < first.DataUnitsWrittenBytes.Value)
            {
                return new LifespanEstimate(
                    false,
                    wholeDays,
                    null,
                    null,
                    null,
                    DldStrings.Get("HistoryCounterReset", lang));
            }

            double deltaBytes = last.DataUnitsWrittenBytes.Value - first.DataUnitsWrittenBytes.Value;
            avgGbPerDay = (deltaBytes / BytesPerGb) / elapsedDays;
            projectedTbPerYear = (avgGbPerDay.Value * 365.0) / 1000.0;
        }

        double? estimatedYears = null;

        if (first.PercentageUsed.HasValue &&
            last.PercentageUsed.HasValue &&
            last.PercentageUsed.Value > first.PercentageUsed.Value)
        {
            int deltaWear = last.PercentageUsed.Value - first.PercentageUsed.Value;
            int remainingWear = Math.Max(0, 100 - last.PercentageUsed.Value);
            double wearPerDay = deltaWear / elapsedDays;
            if (wearPerDay > 0)
            {
                estimatedYears = (remainingWear / wearPerDay) / 365.0;
            }
        }
        else if (userRatedTbw is > 0 &&
                 last.DataUnitsWrittenBytes.HasValue &&
                 projectedTbPerYear is > 0.01)
        {
            double writtenTb = last.DataUnitsWrittenBytes.Value / BytesPerTb;
            double remainingTb = Math.Max(0.0, userRatedTbw.Value - writtenTb);
            estimatedYears = remainingTb / projectedTbPerYear.Value;
        }

        if (avgGbPerDay is null && estimatedYears is null)
        {
            return new LifespanEstimate(
                false,
                wholeDays,
                null,
                null,
                null,
                DldStrings.Get("HistoryNoTbw", lang));
        }

        string ratePart = avgGbPerDay.HasValue
            ? DldStrings.Format("HistoryRateSummary", lang, avgGbPerDay.Value.ToString("0.0", culture), projectedTbPerYear!.Value.ToString("0.0", culture))
            : DldStrings.Get("HistoryWearSummary", lang);

        string tailPart = estimatedYears.HasValue
            ? DldStrings.Format("HistoryRemainingYears", lang, estimatedYears.Value.ToString("0.0", culture))
            : DldStrings.Get("HistoryStableWear", lang);

        return new LifespanEstimate(
            true,
            wholeDays,
            avgGbPerDay,
            projectedTbPerYear,
            estimatedYears,
            ratePart + tailPart);
    }

    public static MediaErrorTrend AnalyzeMediaErrorTrend(
        IReadOnlyList<HealthHistoryEntry> entriesForDisk,
        AppLanguage language = AppLanguage.PtBr,
        ulong? currentLiveMediaErrors = null)
    {
        AppLanguage lang = DldStrings.ResolveEffective(language);
        var withErrors = entriesForDisk
            .Where(e => e.MediaErrors.HasValue)
            .OrderBy(e => e.CapturedAtUtc)
            .ToArray();

        if (withErrors.Length == 0)
        {
            if (currentLiveMediaErrors is null)
            {
                return new MediaErrorTrend(MediaErrorTrendKind.NotApplicable, 0, 0, 0, string.Empty);
            }

            if (currentLiveMediaErrors.Value == 0)
            {
                return new MediaErrorTrend(MediaErrorTrendKind.Zero, 0, 0, 0, DldStrings.Get("MediaTrendZero", lang));
            }

            return new MediaErrorTrend(
                MediaErrorTrendKind.Initial,
                currentLiveMediaErrors.Value,
                0,
                0,
                DldStrings.Format("MediaTrendInitial", lang, currentLiveMediaErrors.Value));
        }

        ulong firstVal = withErrors[0].MediaErrors!.Value;
        ulong lastVal = currentLiveMediaErrors ?? withErrors[^1].MediaErrors!.Value;

        if (lastVal == 0 && firstVal == 0)
        {
            return new MediaErrorTrend(MediaErrorTrendKind.Zero, 0, 0, 0, DldStrings.Get("MediaTrendZero", lang));
        }

        if (withErrors.Length < 2 && (!currentLiveMediaErrors.HasValue || currentLiveMediaErrors.Value == firstVal))
        {
            return new MediaErrorTrend(
                MediaErrorTrendKind.Initial,
                lastVal,
                0,
                0,
                DldStrings.Format("MediaTrendInitial", lang, lastVal));
        }

        int days = Math.Max(1, (int)Math.Ceiling((withErrors[^1].CapturedAtUtc - withErrors[0].CapturedAtUtc).TotalDays));
        if (lastVal > firstVal)
        {
            ulong delta = lastVal - firstVal;
            return new MediaErrorTrend(
                MediaErrorTrendKind.Increasing,
                lastVal,
                delta,
                days,
                DldStrings.Format("MediaTrendIncreasing", lang, delta, days, lastVal));
        }

        return new MediaErrorTrend(
            MediaErrorTrendKind.Stable,
            lastVal,
            0,
            days,
            DldStrings.Format("MediaTrendStable", lang, lastVal, days));
    }
}

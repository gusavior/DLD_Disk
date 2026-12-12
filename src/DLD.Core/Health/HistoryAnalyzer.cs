using System.Globalization;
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
        double? userRatedTbw = null)
    {
        if (entriesForDisk.Count < 2)
        {
            return new LifespanEstimate(
                false,
                0,
                null,
                null,
                null,
                "Coletando histórico inicial (mínimo de 7 dias para estimar ritmo de gravação).");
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
                $"Coletando histórico ({Math.Max(0, wholeDays)} de {MinimumDaysRequired} dias necessários).");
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
                    "Contador de gravação reiniciado ou inconsistente no período — aguardando novos dados.");
            }

            double deltaBytes = last.DataUnitsWrittenBytes.Value - first.DataUnitsWrittenBytes.Value;
            avgGbPerDay = (deltaBytes / BytesPerGb) / elapsedDays;
            projectedTbPerYear = (avgGbPerDay.Value * 365.0) / 1000.0;
        }

        double? estimatedYears = null;
        var ptBr = CultureInfo.GetCultureInfo("pt-BR");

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
                "Este disco não informa volume gravado (TBW) via SMART para estimar ritmo diário.");
        }

        string ratePart = avgGbPerDay.HasValue
            ? $"Ritmo atual: {avgGbPerDay.Value.ToString("0.0", ptBr)} GB/dia ({projectedTbPerYear!.Value.ToString("0.0", ptBr)} TB/ano)"
            : "Ritmo baseado na variação de desgaste";

        string tailPart = estimatedYears.HasValue
            ? $" — estimativa orientativa restante: ~{estimatedYears.Value.ToString("0.0", ptBr)} ano(s)."
            : " — desgaste estável no período.";

        return new LifespanEstimate(
            true,
            wholeDays,
            avgGbPerDay,
            projectedTbPerYear,
            estimatedYears,
            ratePart + tailPart);
    }
}

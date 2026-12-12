using DLD.Core.Models;

namespace DLD.Core.Health;

public static class CompositeHealthCalculator
{
    public static HealthEvaluationResult Evaluate(
        SmartHealthData smart,
        DiskMediaKind mediaKind,
        bool isWindowsReadOnly,
        double? freeSpacePercent,
        int lowFreeSpaceThresholdPercent = 15)
    {
        var alerts = new List<DiskAlert>();
        var breakdownParts = new List<string>();
        int? compositeHealth = null;

        bool nvmeReadOnlyBit = smart.Source == HealthSource.NvmeDirect && (smart.CriticalWarning & 0x08) != 0;
        bool effectiveReadOnly = isWindowsReadOnly || nvmeReadOnlyBit;

        if (smart.Source == HealthSource.NvmeDirect)
        {
            compositeHealth = EvaluateNvme(smart, alerts, breakdownParts);
        }
        else if (smart.Source == HealthSource.SataDirect)
        {
            compositeHealth = EvaluateSata(smart, mediaKind, alerts, breakdownParts);
        }
        else if (smart.Source == HealthSource.WindowsWmiPartial)
        {
            breakdownParts.Add("Leitura parcial via Windows — blocos reserva não verificados (Saúde N/D)");
        }
        else
        {
            breakdownParts.Add(string.IsNullOrWhiteSpace(smart.UnavailableReason)
                ? "SMART indisponível (Saúde N/D)"
                : $"{smart.UnavailableReason} (Saúde N/D)");
        }

        if (effectiveReadOnly)
        {
            compositeHealth = 0;
            if (!alerts.Any(a => a.Code == "DISK_READ_ONLY"))
            {
                alerts.Insert(0, new DiskAlert(
                    "DISK_READ_ONLY",
                    AlertSeverity.Critical,
                    "Disco em modo somente leitura (Read-Only)",
                    "Disco em modo somente leitura (Read-Only). Faça backup imediatamente."));
            }
            breakdownParts.Add("Modo Read-Only ativo → teto 0%");
        }

        EvaluateTemperature(smart, mediaKind, alerts);
        EvaluateFreeSpace(mediaKind, freeSpacePercent, lowFreeSpaceThresholdPercent, alerts);

        var orderedAlerts = alerts
            .OrderByDescending(a => a.Severity)
            .ToArray();

        return new HealthEvaluationResult(
            compositeHealth,
            orderedAlerts,
            string.Join(" | ", breakdownParts));
    }

    private static int EvaluateNvme(SmartHealthData smart, List<DiskAlert> alerts, List<string> breakdown)
    {
        int percentageUsed = smart.PercentageUsed ?? 0;
        int wearScore = Math.Clamp(100 - percentageUsed, 0, 100);
        breakdown.Add($"Desgaste NVMe: {wearScore}% (usado {percentageUsed}%)");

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

        breakdown.Add($"Blocos reserva (Available Spare): {spare}% (limiar {threshold}%, score {spareScore}%)");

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
            breakdown.Add($"Erros de mídia ({mediaErrors}): -{mediaPenalty}%");
            alerts.Add(new DiskAlert(
                "NVME_MEDIA_ERRORS",
                mediaErrors > 10 ? AlertSeverity.Critical : AlertSeverity.Warning,
                "Erros de mídia NVMe detectados",
                $"A controladora registrou {mediaErrors} erro(s) de mídia/integridade de dados."));
        }

        int health = Math.Clamp(Math.Min(wearScore, spareScore) - mediaPenalty, 0, 100);

        bool hasValidThreshold = threshold is > 0 and < 100;

        if ((smart.CriticalWarning & 0x01) != 0 || (hasValidThreshold && spare <= threshold))
        {
            health = Math.Min(health, 15);
            alerts.Add(new DiskAlert(
                "NVME_SPARE_CRITICAL",
                AlertSeverity.Critical,
                "Blocos reserva no limite",
                $"Blocos reserva no limite ({spare}% / limiar {threshold}%) — risco iminente de travamento em Read-Only."));
        }
        else if (hasValidThreshold && spare < threshold + 15)
        {
            alerts.Add(new DiskAlert(
                "NVME_SPARE_LOW",
                AlertSeverity.Warning,
                "Blocos reserva em queda",
                $"Blocos reserva em queda ({spare}%). Acompanhe de perto e mantenha backup em dia."));
        }
        else if (spareScore < 50)
        {
            alerts.Add(new DiskAlert(
                "NVME_SPARE_LOW",
                AlertSeverity.Warning,
                "Blocos reserva reduzidos",
                $"Blocos reserva em {spare}% (limiar {threshold}%). Acompanhe de perto e mantenha backup em dia."));
        }

        if ((smart.CriticalWarning & 0x04) != 0)
        {
            health = Math.Min(health, 20);
            alerts.Add(new DiskAlert(
                "NVME_RELIABILITY_DEGRADED",
                AlertSeverity.Critical,
                "Confiabilidade degradada",
                "Degradação severa de confiabilidade reportada pela controladora NVMe."));
        }

        if ((smart.CriticalWarning & 0x10) != 0)
        {
            alerts.Add(new DiskAlert(
                "NVME_VOLATILE_BACKUP_FAILED",
                AlertSeverity.Warning,
                "Falha no backup de memória volátil",
                "O subsistema NVMe reportou falha no mecanismo de backup de memória volátil."));
        }

        return Math.Clamp(health, 0, 100);
    }

    private static int EvaluateSata(SmartHealthData smart, DiskMediaKind mediaKind, List<DiskAlert> alerts, List<string> breakdown)
    {
        int baseScore = mediaKind == DiskMediaKind.Ssd && smart.SataLifeRemaining.HasValue
            ? Math.Clamp(smart.SataLifeRemaining.Value, 0, 100)
            : 100;

        breakdown.Add(mediaKind == DiskMediaKind.Ssd && smart.SataLifeRemaining.HasValue
            ? $"Vida útil SSD SATA: {baseScore}%"
            : "Base SATA/HDD: 100%");

        int cap = 100;
        int penalty = 0;

        ulong uncorrectable = smart.UncorrectableSectors ?? 0;
        if (uncorrectable > 0)
        {
            cap = Math.Min(cap, 30);
            int p = (int)Math.Min(70UL, uncorrectable * 20UL);
            penalty += p;
            breakdown.Add($"Setores incorrigíveis ({uncorrectable}): -{p}% (teto 30%)");
            alerts.Add(new DiskAlert(
                "SATA_UNCORRECTABLE_SECTORS",
                AlertSeverity.Critical,
                "Setores incorrigíveis detectados",
                $"{uncorrectable} setor(es) incorrigível(is) detectado(s). Faça backup dos seus dados."));
        }

        ulong pending = smart.PendingSectors ?? 0;
        if (pending > 0)
        {
            cap = Math.Min(cap, 45);
            int p = (int)Math.Min(60UL, pending * 15UL);
            penalty += p;
            breakdown.Add($"Setores pendentes ({pending}): -{p}% (teto 45%)");
            alerts.Add(new DiskAlert(
                "SATA_PENDING_SECTORS",
                AlertSeverity.Critical,
                "Setores pendentes de realocação",
                $"{pending} setor(es) pendente(s) aguardando realocação."));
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
            breakdown.Add($"Setores realocados ({reallocated}): -{p}%");
            alerts.Add(new DiskAlert(
                "SATA_REALLOCATED_SECTORS",
                reallocated > 20 ? AlertSeverity.Critical : AlertSeverity.Warning,
                "Setores realocados detectados",
                $"{reallocated} setor(es) já foram realocados pela controladora."));
        }

        return Math.Clamp(Math.Min(baseScore, cap) - penalty, 0, 100);
    }

    private static void EvaluateTemperature(SmartHealthData smart, DiskMediaKind mediaKind, List<DiskAlert> alerts)
    {
        bool nvmeTempFlag = smart.Source == HealthSource.NvmeDirect && (smart.CriticalWarning & 0x02) != 0;
        int? temp = smart.TemperatureC;
        int warnLimit = mediaKind == DiskMediaKind.Hdd ? 50 : 65;
        int critLimit = mediaKind == DiskMediaKind.Hdd ? 58 : 75;

        if (nvmeTempFlag || (temp.HasValue && temp.Value >= critLimit))
        {
            string tempStr = temp.HasValue ? $"{temp.Value}°C" : "acima do limiar";
            alerts.Add(new DiskAlert(
                "DISK_TEMP_CRITICAL",
                AlertSeverity.Critical,
                "Temperatura crítica",
                $"Temperatura crítica detectada ({tempStr}). Verifique a ventilação ou dissipador."));
        }
        else if (temp.HasValue && temp.Value >= warnLimit)
        {
            alerts.Add(new DiskAlert(
                "DISK_TEMP_HIGH",
                AlertSeverity.Warning,
                "Temperatura elevada",
                $"Temperatura elevada ({temp.Value}°C). Recomenda-se melhorar o fluxo de ar."));
        }
    }

    private static void EvaluateFreeSpace(DiskMediaKind mediaKind, double? freeSpacePercent, int lowThreshold, List<DiskAlert> alerts)
    {
        if (mediaKind != DiskMediaKind.Ssd || !freeSpacePercent.HasValue)
        {
            return;
        }

        double free = freeSpacePercent.Value;
        int clampedWarn = Math.Clamp(lowThreshold, 5, 30);

        if (free < 10.0)
        {
            alerts.Add(new DiskAlert(
                "SSD_CRITICAL_FREE_SPACE",
                AlertSeverity.Critical,
                "Espaço livre crítico no SSD",
                $"Espaço livre muito baixo ({free:0.#}%). Libere espaço para evitar forte amplificação de escrita."));
        }
        else if (free < clampedWarn)
        {
            alerts.Add(new DiskAlert(
                "SSD_LOW_FREE_SPACE",
                AlertSeverity.Warning,
                "Pouco espaço livre no SSD",
                $"Espaço livre abaixo de {clampedWarn}% ({free:0.#}%) acelera o desgaste do SSD (amplificação de escrita)."));
        }
    }
}

using System.Text.RegularExpressions;
using DLD.Core.Models;

namespace DLD.Helper.Optimizers;

public sealed class TrimOptimization : IOptimizationAction
{
    public OptimizationId Id => OptimizationId.Trim;

    public OptimizationItemStatus CheckStatus(OptimizerBackupFile backup, string? targetVolume = null)
    {
        int disableNotify = QueryDisableDeleteNotify();
        bool trimActive = disableNotify == 0;
        bool canRevert = backup.Entries.ContainsKey(OptimizerCoordinator.BuildKey(Id, null));

        return new OptimizationItemStatus(
            Id,
            "Garantir TRIM ativo e agendado",
            "Mantém o comando TRIM ativo para NTFS e a tarefa semanal de otimização do Windows habilitada, permitindo à controladora do SSD reciclar blocos livres e reduzir a amplificação de escrita.",
            "Nenhum impacto negativo em uso normal (arquivos apagados ficam irrecuperáveis mais rapidamente).",
            IsApplicable: true,
            IsApplied: trimActive,
            CanRevert: canRevert,
            CurrentStateText: trimActive ? "TRIM ativo (DisableDeleteNotify = 0)" : $"TRIM desativado (DisableDeleteNotify = {disableNotify})");
    }

    public string CaptureCurrentState(string? targetVolume = null)
    {
        int notify = QueryDisableDeleteNotify();
        string notifyStr = notify >= 0 ? notify.ToString() : "0";
        bool? defragEnabled = QueryScheduledDefragEnabled();
        return defragEnabled.HasValue
            ? $"{notifyStr}|{(defragEnabled.Value ? "Enabled" : "Disabled")}"
            : notifyStr;
    }

    public static (string DisableDeleteNotify, bool? ScheduledDefragEnabled) ParseBackupState(string originalState)
    {
        string trimmed = (originalState ?? string.Empty).Trim();
        string[] parts = trimmed.Split('|', StringSplitOptions.TrimEntries);
        string notifyVal = parts.Length > 0 && parts[0] == "1" ? "1" : "0";
        bool? defrag = null;
        if (parts.Length >= 2)
        {
            if (parts[1].Equals("Enabled", StringComparison.OrdinalIgnoreCase)) defrag = true;
            else if (parts[1].Equals("Disabled", StringComparison.OrdinalIgnoreCase)) defrag = false;
        }
        return (notifyVal, defrag);
    }

    public void Apply(string? targetVolume = null)
    {
        var (exit, output) = ProcessRunner.Run("fsutil.exe", "behavior set DisableDeleteNotify 0");
        if (exit != 0)
        {
            throw new InvalidOperationException($"Falha ao ativar TRIM: {output}");
        }

        ProcessRunner.Run("schtasks.exe", "/Change /TN \"\\Microsoft\\Windows\\Defrag\\ScheduledDefrag\" /Enable");
    }

    public void Revert(string originalState, string? targetVolume = null)
    {
        var (notifyVal, defragEnabled) = ParseBackupState(originalState);
        var (exit, output) = ProcessRunner.Run("fsutil.exe", $"behavior set DisableDeleteNotify {notifyVal}");
        if (exit != 0)
        {
            throw new InvalidOperationException($"Falha ao restaurar TRIM: {output}");
        }

        if (defragEnabled.HasValue)
        {
            string flag = defragEnabled.Value ? "/Enable" : "/Disable";
            ProcessRunner.Run("schtasks.exe", $"/Change /TN \"\\Microsoft\\Windows\\Defrag\\ScheduledDefrag\" {flag}");
        }
    }

    private static bool? QueryScheduledDefragEnabled()
    {
        var (exit, output) = ProcessRunner.Run("schtasks.exe", "/Query /TN \"\\Microsoft\\Windows\\Defrag\\ScheduledDefrag\" /XML");
        if (exit != 0 || string.IsNullOrWhiteSpace(output)) return null;
        if (output.Contains("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase)) return false;
        if (output.Contains("<Enabled>true</Enabled>", StringComparison.OrdinalIgnoreCase)) return true;
        return null;
    }

    private static int QueryDisableDeleteNotify()
    {
        var (exit, output) = ProcessRunner.Run("fsutil.exe", "behavior query DisableDeleteNotify");
        if (exit != 0) return -1;
        var match = Regex.Match(output, @"=\s*(\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, out int v) ? v : -1;
    }
}

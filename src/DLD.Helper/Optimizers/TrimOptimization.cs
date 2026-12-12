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

    public string CaptureCurrentState(string? targetVolume = null) =>
        QueryDisableDeleteNotify().ToString();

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
        string val = originalState.Trim() == "1" ? "1" : "0";
        var (exit, output) = ProcessRunner.Run("fsutil.exe", $"behavior set DisableDeleteNotify {val}");
        if (exit != 0)
        {
            throw new InvalidOperationException($"Falha ao restaurar TRIM: {output}");
        }
    }

    private static int QueryDisableDeleteNotify()
    {
        var (exit, output) = ProcessRunner.Run("fsutil.exe", "behavior query DisableDeleteNotify");
        if (exit != 0) return -1;
        var match = Regex.Match(output, @"=\s*(\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, out int v) ? v : -1;
    }
}

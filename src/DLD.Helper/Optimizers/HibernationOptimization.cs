using DLD.Core.Models;
using Microsoft.Win32;

namespace DLD.Helper.Optimizers;

public sealed class HibernationOptimization : IOptimizationAction
{
    private const string PowerRegPath = @"SYSTEM\CurrentControlSet\Control\Power";
    private const string PowerRegValue = "HibernateEnabled";

    public OptimizationId Id => OptimizationId.Hibernation;

    public OptimizationItemStatus CheckStatus(OptimizerBackupFile backup, string? targetVolume = null)
    {
        bool enabled = IsHibernationEnabled();
        bool canRevert = backup.Entries.ContainsKey(OptimizerCoordinator.BuildKey(Id, null));

        return new OptimizationItemStatus(
            Id,
            "Desativar Hibernação (hiberfil.sys)",
            "Desativa a hibernação do Windows, liberando vários GB no SSD do sistema e evitando gravações recorrentes de toda a memória RAM no disco.",
            "Remove a opção Hibernar e desativa a Inicialização Rápida do Windows.",
            IsApplicable: true,
            IsApplied: !enabled,
            CanRevert: canRevert,
            CurrentStateText: enabled ? "Hibernação ativa (hiberfil.sys presente)" : "Hibernação desativada");
    }

    public string CaptureCurrentState(string? targetVolume = null) =>
        IsHibernationEnabled() ? "1" : "0";

    public void Apply(string? targetVolume = null)
    {
        var (exit, output) = ProcessRunner.Run("powercfg.exe", "/h off");
        if (exit != 0)
        {
            throw new InvalidOperationException($"Falha ao desativar hibernação: {output}");
        }
    }

    public void Revert(string originalState, string? targetVolume = null)
    {
        string arg = originalState.Trim() == "1" ? "/h on" : "/h off";
        var (exit, output) = ProcessRunner.Run("powercfg.exe", arg);
        if (exit != 0)
        {
            throw new InvalidOperationException($"Falha ao restaurar hibernação: {output}");
        }
    }

    private static bool IsHibernationEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(PowerRegPath, writable: false);
            object? val = key?.GetValue(PowerRegValue);
            return val is int i ? i != 0 : Convert.ToInt32(val ?? 0) != 0;
        }
        catch
        {
            return false;
        }
    }
}

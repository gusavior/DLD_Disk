using System.Text.RegularExpressions;
using DLD.Core.Models;

namespace DLD.Helper.Optimizers;

public sealed class NtfsLastAccessOptimization : IOptimizationAction
{
    public OptimizationId Id => OptimizationId.NtfsLastAccess;

    public OptimizationItemStatus CheckStatus(OptimizerBackupFile backup, string? targetVolume = null)
    {
        int current = QueryDisableLastAccess();
        // Values 1 (User Managed, Disabled) or 3 (System Managed, Disabled) disable last-access timestamp writes
        bool isDisabled = current is 1 or 3;
        bool canRevert = backup.Entries.ContainsKey(OptimizerCoordinator.BuildKey(Id, null));

        return new OptimizationItemStatus(
            Id,
            "Desativar carimbo de Último Acesso NTFS",
            "Evita pequenas gravações de metadados no sistema de arquivos a cada leitura de arquivo.",
            "Softwares antigos que dependem da data de último acesso de arquivos deixam de vê-la atualizada.",
            IsApplicable: true,
            IsApplied: isDisabled,
            CanRevert: canRevert,
            CurrentStateText: isDisabled
                ? $"Otimizado (disablelastaccess = {current})"
                : $"Atualização ativa (disablelastaccess = {current})");
    }

    public string CaptureCurrentState(string? targetVolume = null)
    {
        int val = QueryDisableLastAccess();
        return val >= 0 ? val.ToString() : "2";
    }

    public void Apply(string? targetVolume = null)
    {
        var (exit, output) = ProcessRunner.Run("fsutil.exe", "behavior set disablelastaccess 1");
        if (exit != 0)
        {
            throw new InvalidOperationException($"Falha ao ajustar disablelastaccess: {output}");
        }
    }

    public void Revert(string originalState, string? targetVolume = null)
    {
        string safeVal = originalState.Trim() is "0" or "1" or "2" or "3" ? originalState.Trim() : "2";
        var (exit, output) = ProcessRunner.Run("fsutil.exe", $"behavior set disablelastaccess {safeVal}");
        if (exit != 0)
        {
            throw new InvalidOperationException($"Falha ao restaurar disablelastaccess: {output}");
        }
    }

    private static int QueryDisableLastAccess()
    {
        var (exit, output) = ProcessRunner.Run("fsutil.exe", "behavior query disablelastaccess");
        if (exit != 0) return -1;
        var match = Regex.Match(output, @"=\s*(\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, out int v) ? v : -1;
    }
}

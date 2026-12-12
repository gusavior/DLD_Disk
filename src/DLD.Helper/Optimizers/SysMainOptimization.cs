using System.ServiceProcess;
using DLD.Core.Models;
using Microsoft.Win32;

namespace DLD.Helper.Optimizers;

public sealed class SysMainOptimization : IOptimizationAction
{
    private const string ServiceRegPath = @"SYSTEM\CurrentControlSet\Services\SysMain";
    private readonly Func<bool> _isSystemDriveSsdProvider;

    public SysMainOptimization(Func<bool>? isSystemDriveSsdProvider = null)
    {
        _isSystemDriveSsdProvider = isSystemDriveSsdProvider ?? (() => true);
    }

    public OptimizationId Id => OptimizationId.SysMain;

    public OptimizationItemStatus CheckStatus(OptimizerBackupFile backup, string? targetVolume = null)
    {
        bool applicable = _isSystemDriveSsdProvider();
        int startMode = QueryStartMode();
        bool disabled = startMode == 4;
        bool canRevert = backup.Entries.ContainsKey(OptimizerCoordinator.BuildKey(Id, null));

        return new OptimizationItemStatus(
            Id,
            "Desativar SysMain (Superfetch)",
            "Reduz atividade contínua de pré-carregamento e cache em segundo plano em sistemas cujo disco do Windows é um SSD rápido.",
            "Abertura de alguns aplicativos pode perder o pré-carregamento adaptativo do Windows.",
            IsApplicable: applicable,
            IsApplied: disabled,
            CanRevert: canRevert,
            CurrentStateText: !applicable
                ? "Indisponível (o disco do sistema C: não é um SSD)"
                : disabled ? "Serviço SysMain desativado" : $"Serviço SysMain ativo (Start = {startMode})");
    }

    public string CaptureCurrentState(string? targetVolume = null) =>
        QueryStartMode().ToString();

    public void Apply(string? targetVolume = null)
    {
        if (!_isSystemDriveSsdProvider())
        {
            throw new InvalidOperationException("SysMain só é oferecido quando o disco do sistema é um SSD.");
        }

        SetStartMode(4);
        TryStopService();
    }

    public void Revert(string originalState, string? targetVolume = null)
    {
        int restored = int.TryParse(originalState, out int parsed) && parsed is >= 0 and <= 4 ? parsed : 2;
        SetStartMode(restored);
        if (restored == 2)
        {
            TryStartService();
        }
    }

    private static int QueryStartMode()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(ServiceRegPath, writable: false);
            object? val = key?.GetValue("Start");
            return val is int i ? i : Convert.ToInt32(val ?? 2);
        }
        catch
        {
            return 2;
        }
    }

    private static void SetStartMode(int startValue)
    {
        using var key = Registry.LocalMachine.OpenSubKey(ServiceRegPath, writable: true)
            ?? throw new InvalidOperationException("Chave do serviço SysMain não encontrada.");
        key.SetValue("Start", startValue, RegistryValueKind.DWord);
    }

    private static void TryStopService()
    {
        try
        {
            using var sc = new ServiceController("SysMain");
            if (sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
            {
                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
            }
        }
        catch { /* service may already be stopped */ }
    }

    private static void TryStartService()
    {
        try
        {
            using var sc = new ServiceController("SysMain");
            if (sc.Status == ServiceControllerStatus.Stopped)
            {
                sc.Start();
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
            }
        }
        catch { /* best effort */ }
    }
}

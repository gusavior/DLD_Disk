using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using DLD.Core.Health;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using DLD.Widget.Services;

namespace DLD.Widget.ViewModels;

public sealed record NamedOption<T>(T Value, string Label);

public sealed class MutedDiskOption : ObservableObject
{
    private bool _isMuted;
    public string DiskId { get; }
    public string DisplayName { get; }
    private readonly Action<string, bool> _onChanged;

    public MutedDiskOption(string diskId, string displayName, bool isMuted, Action<string, bool> onChanged)
    {
        DiskId = diskId;
        DisplayName = displayName;
        _isMuted = isMuted;
        _onChanged = onChanged;
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value))
            {
                _onChanged(DiskId, value);
            }
        }
    }
}

public sealed class OptimizationCardViewModel : ObservableObject
{
    public OptimizationItemStatus Model { get; }
    public string Title => Model.Title;
    public string Description => Model.Description;
    public string TradeOffText => $"Efeito colateral: {Model.TradeOff}";
    public string CurrentStateText => Model.CurrentStateText;
    public bool CanApply => Model.IsApplicable && !Model.IsApplied;
    public bool CanRevert => Model.CanRevert;
    public string StatusBadge => Model.IsApplied ? "Aplicado" : Model.IsApplicable ? "Disponível" : "Indisponível";

    public OptimizationCardViewModel(OptimizationItemStatus model) => Model = model;
}

public sealed class MainWindowViewModel : ObservableObject
{
    private readonly App _app;
    private DiskCardViewModel? _selectedDisk;
    private string _ratedTbwInput = string.Empty;
    private string _historySummaryText = string.Empty;
    private string _optimizerFeedback = string.Empty;
    private bool _isBusy;
    private bool _isScheduleInstalled;
    private string _scheduleStatusText = "Verificando...";

    public MainWindowViewModel(App app, string? initialDiskId = null)
    {
        _app = app;

        PositionPresets =
        [
            new(WidgetPositionPreset.TopRight, "Superior Direito (Padrão)"),
            new(WidgetPositionPreset.TopLeft, "Superior Esquerdo"),
            new(WidgetPositionPreset.BottomRight, "Inferior Direito"),
            new(WidgetPositionPreset.BottomLeft, "Inferior Esquerdo"),
            new(WidgetPositionPreset.Custom, "Posição Personalizada (Arrastada)")
        ];

        ThemeOptions =
        [
            new(AppThemeMode.Dark, "Escuro"),
            new(AppThemeMode.Light, "Claro"),
            new(AppThemeMode.FollowWindows, "Seguir tema do Windows")
        ];

        LayerOptions =
        [
            new(WidgetLayerMode.DesktopBottom, "Fixar na área de trabalho (atrás das janelas)"),
            new(WidgetLayerMode.AlwaysOnTop, "Sempre no topo")
        ];

        Monitors = WindowPositioner.GetAvailableMonitors();

        SyncMutedDiskOptions();
        SelectDisk(initialDiskId);
        _ = RefreshScheduleStatusAsync();
        _ = RefreshOptimizerStatusAsync();
    }

    public WidgetViewModel Widget => _app.WidgetViewModel;
    public IReadOnlyList<NamedOption<WidgetPositionPreset>> PositionPresets { get; }
    public IReadOnlyList<NamedOption<AppThemeMode>> ThemeOptions { get; }
    public IReadOnlyList<NamedOption<WidgetLayerMode>> LayerOptions { get; }
    public IReadOnlyList<MonitorOption> Monitors { get; }
    public ObservableCollection<OptimizationCardViewModel> Optimizations { get; } = [];
    public ObservableCollection<MutedDiskOption> MutedDisks { get; } = [];

#if STORE_BUILD
    public bool ShowSupportLinks => false;
#else
    public bool ShowSupportLinks => true;
#endif

    public string AppVersionText => "Versão 1.0.0 — 100% offline, sem telemetria";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
            }
        }
    }

    public bool IsNotBusy => !IsBusy;

    public string OptimizerFeedback
    {
        get => _optimizerFeedback;
        private set => SetProperty(ref _optimizerFeedback, value);
    }

    public bool IsScheduleInstalled
    {
        get => _isScheduleInstalled;
        private set => SetProperty(ref _isScheduleInstalled, value);
    }

    public string ScheduleStatusText
    {
        get => _scheduleStatusText;
        private set => SetProperty(ref _scheduleStatusText, value);
    }

    public DiskCardViewModel? SelectedDisk
    {
        get => _selectedDisk;
        set
        {
            if (SetProperty(ref _selectedDisk, value))
            {
                RefreshSelectedDiskDetails();
            }
        }
    }

    public string RatedTbwInput
    {
        get => _ratedTbwInput;
        set => SetProperty(ref _ratedTbwInput, value);
    }

    public string HistorySummaryText
    {
        get => _historySummaryText;
        private set => SetProperty(ref _historySummaryText, value);
    }

    public string SelectedDiskSourceText => SelectedDisk?.Snapshot.Smart.Source switch
    {
        HealthSource.NvmeDirect => "NVMe SMART / Health Log direto (Log Page 0x02)",
        HealthSource.SataDirect => "SATA SMART direto (ATA)",
        HealthSource.WindowsWmiPartial => "Leitura parcial via Windows — blocos reserva não verificados",
        _ => SelectedDisk?.Snapshot.Smart.UnavailableReason ?? "SMART ainda não verificado"
    };

    public string SelectedDiskMetricsText
    {
        get
        {
            if (SelectedDisk is null) return string.Empty;
            var d = SelectedDisk.Snapshot;
            var s = d.Smart;
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            var lines = new List<string>
            {
                $"Barramento: {d.BusType} | Tipo: {d.MediaKind} | Volumes: {(d.DriveLetters.Count > 0 ? string.Join(", ", d.DriveLetters) : "Sem letra montada")}",
                $"Modo Read-Only no Windows: {(d.IsWindowsReadOnly ? "SIM (CRÍTICO)" : "Não")}"
            };

            if (s.Source == HealthSource.NvmeDirect)
            {
                lines.Add($"Available Spare (Blocos Reserva): {s.AvailableSpare}% (Limiar: {s.AvailableSpareThreshold}%)");
                lines.Add($"Desgaste (Percentage Used): {s.PercentageUsed}% | CriticalWarning: 0x{s.CriticalWarning:X2}");
                lines.Add($"Erros de mídia: {s.MediaErrors ?? 0} | Horas ligado: {s.PowerOnHours?.ToString("N0", ptBr) ?? "—"}");
                if (s.DataUnitsWrittenBytes.HasValue)
                {
                    double tb = s.DataUnitsWrittenBytes.Value / 1_000_000_000_000.0;
                    lines.Add($"Total gravado (TBW): {tb.ToString("0.00", ptBr)} TB");
                }
            }
            else if (s.Source == HealthSource.SataDirect)
            {
                if (s.SataLifeRemaining.HasValue) lines.Add($"Vida útil SSD SATA: {s.SataLifeRemaining}%");
                lines.Add($"Setores realocados: {s.ReallocatedSectors ?? 0} | Pendentes: {s.PendingSectors ?? 0} | Incorrigíveis: {s.UncorrectableSectors ?? 0}");
                if (s.PowerOnHours.HasValue) lines.Add($"Horas ligado: {s.PowerOnHours.Value.ToString("N0", ptBr)}");
            }
            else if (s.Source == HealthSource.WindowsWmiPartial)
            {
                lines.Add($"Status Windows: {s.WmiHealthStatus ?? "—"} | Desgaste WMI: {(s.WmiWear.HasValue ? $"{s.WmiWear}%" : "—")}");
            }

            if (s.TemperatureC.HasValue)
            {
                lines.Add($"Temperatura: {s.TemperatureC}°C");
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    // Settings bindings
    public WidgetPositionPreset SelectedPositionPreset
    {
        get => _app.CurrentSettings.PositionPreset;
        set
        {
            if (_app.CurrentSettings.PositionPreset != value)
            {
                _app.UpdateSettings(_app.CurrentSettings with { PositionPreset = value });
                OnPropertyChanged();
            }
        }
    }

    public string? SelectedMonitorDeviceName
    {
        get => _app.CurrentSettings.MonitorDeviceName ?? Monitors.FirstOrDefault()?.DeviceName;
        set
        {
            if (!string.Equals(_app.CurrentSettings.MonitorDeviceName, value, StringComparison.OrdinalIgnoreCase))
            {
                _app.UpdateSettings(_app.CurrentSettings with
                {
                    MonitorDeviceName = value,
                    PositionPreset = _app.CurrentSettings.PositionPreset == WidgetPositionPreset.Custom
                        ? WidgetPositionPreset.TopRight
                        : _app.CurrentSettings.PositionPreset
                });
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedPositionPreset));
            }
        }
    }

    public AppThemeMode SelectedTheme
    {
        get => _app.CurrentSettings.Theme;
        set
        {
            if (_app.CurrentSettings.Theme != value)
            {
                _app.UpdateSettings(_app.CurrentSettings with { Theme = value });
                OnPropertyChanged();
            }
        }
    }

    public WidgetLayerMode SelectedLayerMode
    {
        get => _app.CurrentSettings.LayerMode;
        set
        {
            if (_app.CurrentSettings.LayerMode != value)
            {
                _app.UpdateSettings(_app.CurrentSettings with { LayerMode = value });
                OnPropertyChanged();
            }
        }
    }

    public double OpacityPercent
    {
        get => Math.Round(_app.CurrentSettings.Opacity * 100.0);
        set
        {
            double normalized = Math.Clamp(value / 100.0, 0.4, 1.0);
            if (Math.Abs(_app.CurrentSettings.Opacity - normalized) > 0.005)
            {
                _app.UpdateSettings(_app.CurrentSettings with { Opacity = normalized });
                OnPropertyChanged();
            }
        }
    }

    public bool LockPosition
    {
        get => _app.CurrentSettings.LockPosition;
        set
        {
            if (_app.CurrentSettings.LockPosition != value)
            {
                _app.UpdateSettings(_app.CurrentSettings with { LockPosition = value });
                OnPropertyChanged();
            }
        }
    }

    public bool ClickThrough
    {
        get => _app.CurrentSettings.ClickThrough;
        set
        {
            if (_app.CurrentSettings.ClickThrough != value)
            {
                _app.UpdateSettings(_app.CurrentSettings with { ClickThrough = value });
                OnPropertyChanged();
            }
        }
    }

    public bool StartWithWindows
    {
        get => _app.CurrentSettings.StartWithWindows;
        set
        {
            if (_app.CurrentSettings.StartWithWindows != value)
            {
                _ = ApplyStartupAsync(value);
            }
        }
    }

    public int LowFreeSpaceWarningPercent
    {
        get => _app.CurrentSettings.LowFreeSpaceWarningPercent;
        set
        {
            int clamped = Math.Clamp(value, 5, 30);
            if (_app.CurrentSettings.LowFreeSpaceWarningPercent != clamped)
            {
                _app.UpdateSettings(_app.CurrentSettings with { LowFreeSpaceWarningPercent = clamped });
                OnPropertyChanged();
            }
        }
    }

    public void SelectDisk(string? diskId)
    {
        if (!string.IsNullOrWhiteSpace(diskId))
        {
            SelectedDisk = Widget.Disks.FirstOrDefault(d => d.DiskId.Equals(diskId, StringComparison.OrdinalIgnoreCase))
                ?? Widget.Disks.FirstOrDefault();
        }
        else
        {
            SelectedDisk = Widget.Disks.FirstOrDefault();
        }
    }

    public void SaveRatedTbwForSelectedDisk()
    {
        if (SelectedDisk is null) return;
        var overrides = new Dictionary<string, double>(_app.CurrentSettings.DiskRatedTbwOverrides, StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(RatedTbwInput))
        {
            overrides.Remove(SelectedDisk.DiskId);
        }
        else if (HistoryAnalyzer.TryParseValidRatedTbw(RatedTbwInput, out double tbw))
        {
            overrides[SelectedDisk.DiskId] = tbw;
        }

        _app.UpdateSettings(_app.CurrentSettings with { DiskRatedTbwOverrides = overrides });
        RefreshSelectedDiskDetails();
    }

    public async Task RefreshSmartNowAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await _app.TriggerSmartScanAsync();
            SyncMutedDiskOptions();
            RefreshSelectedDiskDetails();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshScheduleStatusAsync()
    {
        var result = await _app.HelperLauncher.RunStandardAsync("--check-schedule");
        IsScheduleInstalled = result.Status == HelperRunStatus.Succeeded;
        ScheduleStatusText = IsScheduleInstalled
            ? "Monitoramento automático ativo (atualiza SMART no logon e a cada 1 hora sem pop-up UAC)."
            : "Monitoramento automático desativado (leitura SMART apenas sob demanda).";
    }

    public async Task InstallScheduleAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _app.HelperLauncher.RunElevatedAsync("--install-schedule");
            if (res.Status == HelperRunStatus.Succeeded)
            {
                _app.ReloadHealthSnapshot(notifyAlerts: true);
                RefreshSelectedDiskDetails();
            }
            await RefreshScheduleStatusAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RemoveScheduleAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await _app.HelperLauncher.RunElevatedAsync("--remove-schedule");
            await RefreshScheduleStatusAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshOptimizerStatusAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await LoadOptimizerStatusCoreAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadOptimizerStatusCoreAsync()
    {
        await _app.HelperLauncher.RunStandardAsync("--check-optimizations");
        var snapshot = JsonAtomicStore.TryRead<OptimizerStatusSnapshot>(RuntimeEnvironmentInfo.GetOptimizerStatusPath());
        Optimizations.Clear();
        if (snapshot is not null)
        {
            foreach (var item in snapshot.Items)
            {
                Optimizations.Add(new OptimizationCardViewModel(item));
            }
        }
    }

    public async Task ApplyOptimizationAsync(OptimizationCardViewModel card)
    {
        if (IsBusy) return;
        IsBusy = true;
        OptimizerFeedback = $"Aplicando '{card.Title}'...";
        try
        {
            string args = string.IsNullOrWhiteSpace(card.Model.TargetVolume)
                ? $"--optimize {card.Model.Id}"
                : $"--optimize {card.Model.Id} --volume {card.Model.TargetVolume}";
            var res = await _app.HelperLauncher.RunElevatedAsync(args);
            OptimizerFeedback = res.Status switch
            {
                HelperRunStatus.Succeeded => $"'{card.Title}' aplicado com sucesso (backup original preservado).",
                HelperRunStatus.CancelledByUser => "Alteração cancelada pelo usuário.",
                _ => $"Falha: {res.Message}"
            };
            await LoadOptimizerStatusCoreAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RevertOptimizationAsync(OptimizationCardViewModel card)
    {
        if (IsBusy) return;
        IsBusy = true;
        OptimizerFeedback = $"Restaurando padrão original de '{card.Title}'...";
        try
        {
            string args = string.IsNullOrWhiteSpace(card.Model.TargetVolume)
                ? $"--revert {card.Model.Id}"
                : $"--revert {card.Model.Id} --volume {card.Model.TargetVolume}";
            var res = await _app.HelperLauncher.RunElevatedAsync(args);
            OptimizerFeedback = res.Status switch
            {
                HelperRunStatus.Succeeded => $"Estado original de '{card.Title}' restaurado com sucesso.",
                HelperRunStatus.CancelledByUser => "Reversão cancelada pelo usuário.",
                _ => $"Falha ao reverter: {res.Message}"
            };
            await LoadOptimizerStatusCoreAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private async Task ApplyStartupAsync(bool enabled)
    {
        bool ok = await _app.SettingsService.ApplyStartupSettingAsync(enabled);
        if (ok)
        {
            _app.UpdateSettings(_app.CurrentSettings with { StartWithWindows = enabled });
        }
        OnPropertyChanged(nameof(StartWithWindows));
    }

    private void RefreshSelectedDiskDetails()
    {
        OnPropertyChanged(nameof(SelectedDiskSourceText));
        OnPropertyChanged(nameof(SelectedDiskMetricsText));

        if (SelectedDisk is null)
        {
            RatedTbwInput = string.Empty;
            HistorySummaryText = string.Empty;
            return;
        }

        double? ratedTbw = _app.CurrentSettings.DiskRatedTbwOverrides.TryGetValue(SelectedDisk.DiskId, out double v)
            ? v
            : null;
        RatedTbwInput = ratedTbw.HasValue ? ratedTbw.Value.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR")) : string.Empty;

        var allHistory = HistoryLogStore.ReadAll(RuntimeEnvironmentInfo.GetHistoryLogPath());
        var diskHistory = allHistory
            .Where(e => e.DiskId.Equals(SelectedDisk.DiskId, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var estimate = HistoryAnalyzer.Analyze(diskHistory, ratedTbw);
        HistorySummaryText = estimate.SummaryText;
    }

    private void SyncMutedDiskOptions()
    {
        MutedDisks.Clear();
        foreach (var d in Widget.Disks)
        {
            bool muted = _app.CurrentSettings.MutedDiskIds.Contains(d.DiskId, StringComparer.OrdinalIgnoreCase);
            MutedDisks.Add(new MutedDiskOption(d.DiskId, d.DisplayName, muted, OnDiskMuteChanged));
        }
    }

    private void OnDiskMuteChanged(string diskId, bool muted)
    {
        var list = _app.CurrentSettings.MutedDiskIds.ToList();
        list.RemoveAll(id => id.Equals(diskId, StringComparison.OrdinalIgnoreCase));
        if (muted) list.Add(diskId);
        _app.UpdateSettings(_app.CurrentSettings with { MutedDiskIds = list });
    }
}

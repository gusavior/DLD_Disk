using System.Collections.ObjectModel;
using System.Diagnostics;
using DLD.Core.Health;
using DLD.Core.Localization;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using DLD.Widget.Services;

namespace DLD.Widget.ViewModels;

public sealed class NamedOption<T> : ObservableObject
{
    private string _label;

    public T Value { get; }

    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    public NamedOption(T value, string label)
    {
        Value = value;
        _label = label;
    }

    public override string ToString() => Label;
}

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

    public string Title => Model.Id switch
    {
        OptimizationId.Trim => LocalizationProxy.Instance["OptTrimTitle"],
        OptimizationId.Hibernation => LocalizationProxy.Instance["OptHibTitle"],
        OptimizationId.NtfsLastAccess => LocalizationProxy.Instance["OptLastAccessTitle"],
        OptimizationId.SearchIndexing => string.IsNullOrWhiteSpace(Model.TargetVolume)
            ? LocalizationProxy.Instance["OptIndexTitleNoVol"]
            : LocalizationProxy.Instance.Format("OptIndexTitleVol", Model.TargetVolume),
        OptimizationId.SysMain => LocalizationProxy.Instance["OptSysMainTitle"],
        _ => Model.Title
    };

    public string Description => Model.Id switch
    {
        OptimizationId.Trim => LocalizationProxy.Instance["OptTrimDesc"],
        OptimizationId.Hibernation => LocalizationProxy.Instance["OptHibDesc"],
        OptimizationId.NtfsLastAccess => LocalizationProxy.Instance["OptLastAccessDesc"],
        OptimizationId.SearchIndexing => string.IsNullOrWhiteSpace(Model.TargetVolume)
            ? LocalizationProxy.Instance["OptIndexDescNoVol"]
            : LocalizationProxy.Instance.Format("OptIndexDescVol", Model.TargetVolume),
        OptimizationId.SysMain => LocalizationProxy.Instance["OptSysMainDesc"],
        _ => Model.Description
    };

    public string TradeOffText
    {
        get
        {
            string raw = Model.Id switch
            {
                OptimizationId.Trim => LocalizationProxy.Instance["OptTrimTradeOff"],
                OptimizationId.Hibernation => LocalizationProxy.Instance["OptHibTradeOff"],
                OptimizationId.NtfsLastAccess => LocalizationProxy.Instance["OptLastAccessTradeOff"],
                OptimizationId.SearchIndexing => string.IsNullOrWhiteSpace(Model.TargetVolume)
                    ? LocalizationProxy.Instance["OptIndexTradeOffNoVol"]
                    : LocalizationProxy.Instance.Format("OptIndexTradeOffVol", Model.TargetVolume),
                OptimizationId.SysMain => LocalizationProxy.Instance["OptSysMainTradeOff"],
                _ => Model.TradeOff
            };
            return LocalizationProxy.Instance.Format("OptTradeOffPrefix", raw);
        }
    }

    public string CurrentStateText => Model.CurrentStateText;
    public bool CanApply => Model.IsApplicable && !Model.IsApplied;
    public bool CanRevert => Model.CanRevert;
    public string StatusBadge => Model.IsApplied
        ? LocalizationProxy.Instance["OptStatusApplied"]
        : Model.IsApplicable
            ? LocalizationProxy.Instance["OptStatusAvailable"]
            : LocalizationProxy.Instance["OptStatusUnavailable"];

    public OptimizationCardViewModel(OptimizationItemStatus model) => Model = model;

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(TradeOffText));
        OnPropertyChanged(nameof(StatusBadge));
    }
}

public sealed class VolumeCheckButtonItem
{
    public string Volume { get; }
    public string ButtonLabel => LocalizationProxy.Instance.Format("VolumeIntegrityBtn", Volume);
    public VolumeCheckButtonItem(string volume) => Volume = volume;
}

public sealed class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly App _app;
    private DiskCardViewModel? _selectedDisk;
    private string _ratedTbwInput = string.Empty;
    private string _historySummaryText = string.Empty;
    private string _mediaErrorTrendText = string.Empty;
    private bool _hasMediaErrorTrend;
    private bool _isMediaErrorTrendIncreasing;
    private string _volumeScanFeedback = string.Empty;
    private string _optimizerFeedback = string.Empty;
    private bool _isBusy;
    private bool _isScheduleInstalled;
    private string _scheduleStatusText = string.Empty;

    public MainWindowViewModel(App app, string? initialDiskId = null)
    {
        _app = app;
        Monitors = WindowPositioner.GetAvailableMonitors();

        RebuildLocalizedOptions();
        SyncMutedDiskOptions();
        SelectDisk(initialDiskId);

        _app.SnapshotUpdated += OnAppSnapshotUpdated;
        LocalizationProxy.Instance.LanguageChanged += OnLanguageChanged;

        ScheduleStatusText = LocalizationProxy.Instance["ScheduleChecking"];
        _ = RefreshScheduleStatusAsync();
        _ = RefreshOptimizerStatusAsync();
    }

    public void Dispose()
    {
        _app.SnapshotUpdated -= OnAppSnapshotUpdated;
        LocalizationProxy.Instance.LanguageChanged -= OnLanguageChanged;
    }

    public WidgetViewModel Widget => _app.WidgetViewModel;
    public ObservableCollection<NamedOption<AppLanguage>> LanguageOptions { get; } = [];
    public ObservableCollection<NamedOption<WidgetPositionPreset>> PositionPresets { get; } = [];
    public ObservableCollection<NamedOption<AppThemeMode>> ThemeOptions { get; } = [];
    public ObservableCollection<NamedOption<WidgetLayerMode>> LayerOptions { get; } = [];
    public IReadOnlyList<MonitorOption> Monitors { get; }
    public ObservableCollection<OptimizationCardViewModel> Optimizations { get; } = [];
    public ObservableCollection<MutedDiskOption> MutedDisks { get; } = [];
    public ObservableCollection<VolumeCheckButtonItem> SelectedDiskVolumes { get; } = [];

#if STORE_BUILD
    public bool ShowSupportLinks => false;
#else
    public bool ShowSupportLinks => true;
#endif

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
                VolumeScanFeedback = string.Empty;
                RefreshSelectedDiskDetails();
            }
        }
    }

    public bool HasSelectedDiskAlerts => SelectedDisk?.Snapshot.Alerts.Count > 0;
    public bool HasSelectedDiskVolumes => SelectedDiskVolumes.Count > 0;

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

    public string MediaErrorTrendText
    {
        get => _mediaErrorTrendText;
        private set => SetProperty(ref _mediaErrorTrendText, value);
    }

    public bool HasMediaErrorTrend
    {
        get => _hasMediaErrorTrend;
        private set => SetProperty(ref _hasMediaErrorTrend, value);
    }

    public bool IsMediaErrorTrendIncreasing
    {
        get => _isMediaErrorTrendIncreasing;
        private set => SetProperty(ref _isMediaErrorTrendIncreasing, value);
    }

    public string VolumeScanFeedback
    {
        get => _volumeScanFeedback;
        private set => SetProperty(ref _volumeScanFeedback, value);
    }

    public string SelectedDiskSourceText => SelectedDisk?.Snapshot.Smart.Source switch
    {
        HealthSource.NvmeDirect => LocalizationProxy.Instance["SourceNvme"],
        HealthSource.SataDirect => LocalizationProxy.Instance["SourceSata"],
        HealthSource.WindowsWmiPartial => LocalizationProxy.Instance["SourceWmiPartial"],
        _ => SelectedDisk?.Snapshot.Smart.UnavailableReason ?? LocalizationProxy.Instance["SourceUnavailable"]
    };

    public string SelectedDiskMetricsText
    {
        get
        {
            if (SelectedDisk is null) return string.Empty;
            var loc = LocalizationProxy.Instance;
            var culture = DldStrings.GetCulture(loc.Language);
            var d = SelectedDisk.Snapshot;
            var s = d.Smart;

            string volumes = d.DriveLetters.Count > 0
                ? string.Join(", ", d.DriveLetters)
                : loc["AttrNoDriveLetter"];

            var lines = new List<string>
            {
                loc.Format("AttrBusKindVolumes", d.BusType, d.MediaKind, volumes),
                loc.Format("AttrReadOnlyLine", d.IsWindowsReadOnly ? loc["AttrYesCritical"] : loc["AttrNo"])
            };

            if (s.Source == HealthSource.NvmeDirect)
            {
                lines.Add(loc.Format("AttrNvmeSpare", s.AvailableSpare ?? 0, s.AvailableSpareThreshold ?? 0));
                lines.Add(loc.Format("AttrNvmeWear", s.PercentageUsed ?? 0, s.CriticalWarning));
                lines.Add(loc.Format("AttrNvmeErrorsHours", s.MediaErrors ?? 0, s.PowerOnHours?.ToString("N0", culture) ?? "—"));
                if (s.DataUnitsWrittenBytes.HasValue)
                {
                    double tb = s.DataUnitsWrittenBytes.Value / 1_000_000_000_000.0;
                    lines.Add(loc.Format("AttrNvmeTbw", tb.ToString("0.00", culture)));
                }
            }
            else if (s.Source == HealthSource.SataDirect)
            {
                if (s.SataLifeRemaining.HasValue) lines.Add(loc.Format("AttrSataLife", s.SataLifeRemaining.Value));
                lines.Add(loc.Format("AttrSataSectors", s.ReallocatedSectors ?? 0, s.PendingSectors ?? 0, s.UncorrectableSectors ?? 0));
                if (s.PowerOnHours.HasValue) lines.Add(loc.Format("AttrHours", s.PowerOnHours.Value.ToString("N0", culture)));
            }
            else if (s.Source == HealthSource.WindowsWmiPartial)
            {
                lines.Add(loc.Format("AttrWmiLine", s.WmiHealthStatus ?? "—", s.WmiWear.HasValue ? $"{s.WmiWear}%" : "—"));
            }

            if (s.TemperatureC.HasValue)
            {
                lines.Add(loc.Format("AttrTemperature", s.TemperatureC.Value));
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    // Settings bindings
    public AppLanguage SelectedLanguage
    {
        get => _app.CurrentSettings.Language;
        set
        {
            if (_app.CurrentSettings.Language != value)
            {
                _app.UpdateSettings(_app.CurrentSettings with { Language = value });
                OnPropertyChanged();
            }
        }
    }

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
                _app.UpdateOpacityLive(normalized);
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

    public async Task ScanVolumeIntegrityAsync(string volume)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(volume)) return;
        IsBusy = true;
        var loc = LocalizationProxy.Instance;
        VolumeScanFeedback = loc.Format("VolumeIntegrityRunning", volume);
        try
        {
            // Online chkdsk /scan on large OS SSDs can take several minutes; allow up to 10 minutes
            var res = await _app.HelperLauncher.RunElevatedAsync($"--scan-volume {volume}", timeoutMs: 600_000);
            if (res.Status == HelperRunStatus.CancelledByUser)
            {
                VolumeScanFeedback = loc["OptCancelled"];
                return;
            }

            if (res.Status != HelperRunStatus.Succeeded)
            {
                VolumeScanFeedback = loc.Format("VolumeIntegrityFailed", volume, res.Message ?? res.ExitCode.ToString());
                return;
            }

            var scan = JsonAtomicStore.TryRead<VolumeScanResult>(RuntimeEnvironmentInfo.GetVolumeScanResultPath());
            if (scan is null)
            {
                VolumeScanFeedback = loc.Format("VolumeIntegrityClean", volume);
                return;
            }

            VolumeScanFeedback = scan.IsClean
                ? loc.Format("VolumeIntegrityClean", scan.Volume)
                : loc.Format("VolumeIntegrityIssues", scan.Volume, scan.ExitCode);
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
        UpdateScheduleStatusText();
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
        var loc = LocalizationProxy.Instance;
        OptimizerFeedback = loc.Format("OptApplying", card.Title);
        try
        {
            string args = string.IsNullOrWhiteSpace(card.Model.TargetVolume)
                ? $"--optimize {card.Model.Id}"
                : $"--optimize {card.Model.Id} --volume {card.Model.TargetVolume}";
            var res = await _app.HelperLauncher.RunElevatedAsync(args);
            OptimizerFeedback = res.Status switch
            {
                HelperRunStatus.Succeeded => loc.Format("OptAppliedOk", card.Title),
                HelperRunStatus.CancelledByUser => loc["OptCancelled"],
                _ => loc.Format("OptFailed", res.Message ?? res.ExitCode.ToString())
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
        var loc = LocalizationProxy.Instance;
        OptimizerFeedback = loc.Format("OptReverting", card.Title);
        try
        {
            string args = string.IsNullOrWhiteSpace(card.Model.TargetVolume)
                ? $"--revert {card.Model.Id}"
                : $"--revert {card.Model.Id} --volume {card.Model.TargetVolume}";
            var res = await _app.HelperLauncher.RunElevatedAsync(args);
            OptimizerFeedback = res.Status switch
            {
                HelperRunStatus.Succeeded => loc.Format("OptRevertedOk", card.Title),
                HelperRunStatus.CancelledByUser => loc["OptRevertCancelled"],
                _ => loc.Format("OptRevertFailed", res.Message ?? res.ExitCode.ToString())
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

    private void OnAppSnapshotUpdated(object? sender, EventArgs e)
    {
        if (SelectedDisk is null && Widget.Disks.Count > 0)
        {
            SelectedDisk = Widget.Disks[0];
        }
        SyncMutedDiskOptions();
        RefreshSelectedDiskDetails();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RebuildLocalizedOptions();
        UpdateScheduleStatusText();
        foreach (var opt in Optimizations)
        {
            opt.RefreshLocalization();
        }
        RefreshSelectedDiskDetails();
        OnPropertyChanged(nameof(SelectedLanguage));
        OnPropertyChanged(nameof(SelectedPositionPreset));
        OnPropertyChanged(nameof(SelectedTheme));
        OnPropertyChanged(nameof(SelectedLayerMode));
    }

    private void RebuildLocalizedOptions()
    {
        var loc = LocalizationProxy.Instance;

        UpsertOptions(LanguageOptions,
        [
            (AppLanguage.Auto, loc["LangAuto"]),
            (AppLanguage.PtBr, loc["LangPtBr"]),
            (AppLanguage.EnUs, loc["LangEnUs"]),
            (AppLanguage.EsEs, loc["LangEsEs"]),
            (AppLanguage.FrFr, loc["LangFrFr"]),
            (AppLanguage.ItIt, loc["LangItIt"]),
            (AppLanguage.DeDe, loc["LangDeDe"]),
            (AppLanguage.JaJp, loc["LangJaJp"]),
            (AppLanguage.RuRu, loc["LangRuRu"])
        ]);

        UpsertOptions(PositionPresets,
        [
            (WidgetPositionPreset.TopRight, loc["PosTopRight"]),
            (WidgetPositionPreset.TopLeft, loc["PosTopLeft"]),
            (WidgetPositionPreset.BottomRight, loc["PosBottomRight"]),
            (WidgetPositionPreset.BottomLeft, loc["PosBottomLeft"]),
            (WidgetPositionPreset.Custom, loc["PosCustom"])
        ]);

        UpsertOptions(ThemeOptions,
        [
            (AppThemeMode.Dark, loc["ThemeDark"]),
            (AppThemeMode.Light, loc["ThemeLight"]),
            (AppThemeMode.FollowWindows, loc["ThemeWindows"]),
            (AppThemeMode.CarbonRed, loc["ThemeCarbonRed"]),
            (AppThemeMode.GraphiteAmber, loc["ThemeGraphiteAmber"]),
            (AppThemeMode.CrimsonDark, loc["ThemeCrimsonDark"]),
            (AppThemeMode.ForestDark, loc["ThemeForestDark"]),
            (AppThemeMode.CalmBlueLight, loc["ThemeCalmBlueLight"]),
            (AppThemeMode.CalmGreenLight, loc["ThemeCalmGreenLight"]),
            (AppThemeMode.GamerPinkDark, loc["ThemeGamerPinkDark"]),
            (AppThemeMode.WhitePinkLight, loc["ThemeWhitePinkLight"]),
            (AppThemeMode.BlackGreen, loc["ThemeBlackGreen"]),
            (AppThemeMode.ViceCityNeon, loc["ThemeViceCityNeon"])
        ]);

        UpsertOptions(LayerOptions,
        [
            (WidgetLayerMode.DesktopBottom, loc["LayerDesktopBottom"]),
            (WidgetLayerMode.AlwaysOnTop, loc["LayerAlwaysOnTop"])
        ]);
    }

    private static void UpsertOptions<T>(ObservableCollection<NamedOption<T>> target, (T Value, string Label)[] items)
    {
        if (target.Count == items.Length)
        {
            for (int i = 0; i < items.Length; i++)
            {
                target[i].Label = items[i].Label;
            }
            return;
        }

        target.Clear();
        foreach (var (value, label) in items)
        {
            target.Add(new NamedOption<T>(value, label));
        }
    }

    private void UpdateScheduleStatusText()
    {
        ScheduleStatusText = IsScheduleInstalled
            ? LocalizationProxy.Instance["ScheduleActive"]
            : LocalizationProxy.Instance["ScheduleInactive"];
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
        OnPropertyChanged(nameof(HasSelectedDiskAlerts));

        SelectedDiskVolumes.Clear();
        if (SelectedDisk is null)
        {
            RatedTbwInput = string.Empty;
            HistorySummaryText = string.Empty;
            HasMediaErrorTrend = false;
            MediaErrorTrendText = string.Empty;
            OnPropertyChanged(nameof(HasSelectedDiskVolumes));
            return;
        }

        foreach (string v in SelectedDisk.Snapshot.DriveLetters)
        {
            SelectedDiskVolumes.Add(new VolumeCheckButtonItem(v));
        }
        OnPropertyChanged(nameof(HasSelectedDiskVolumes));

        var lang = LocalizationProxy.Instance.Language;
        var culture = DldStrings.GetCulture(lang);

        double? ratedTbw = _app.CurrentSettings.DiskRatedTbwOverrides.TryGetValue(SelectedDisk.DiskId, out double vTbw)
            ? vTbw
            : null;
        RatedTbwInput = ratedTbw.HasValue ? ratedTbw.Value.ToString("0.#", culture) : string.Empty;

        var allHistory = HistoryLogStore.ReadAll(RuntimeEnvironmentInfo.GetHistoryLogPath());
        var diskHistory = allHistory
            .Where(e => e.DiskId.Equals(SelectedDisk.DiskId, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var estimate = HistoryAnalyzer.Analyze(diskHistory, ratedTbw, lang);
        HistorySummaryText = estimate.SummaryText;

        if (SelectedDisk.Snapshot.Smart.Source == HealthSource.NvmeDirect)
        {
            var trend = HistoryAnalyzer.AnalyzeMediaErrorTrend(diskHistory, lang, SelectedDisk.Snapshot.Smart.MediaErrors);
            HasMediaErrorTrend = trend.Kind != MediaErrorTrendKind.NotApplicable;
            IsMediaErrorTrendIncreasing = trend.Kind == MediaErrorTrendKind.Increasing;
            MediaErrorTrendText = trend.SummaryText;
        }
        else
        {
            HasMediaErrorTrend = false;
            IsMediaErrorTrendIncreasing = false;
            MediaErrorTrendText = string.Empty;
        }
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

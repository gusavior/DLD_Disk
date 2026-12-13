using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using DLD.Widget.Services;
using DLD.Widget.ViewModels;
using DLD.Widget.Views;
using Forms = System.Windows.Forms;

namespace DLD.Widget;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "Local\\DLD_Disk_SingleInstance_Mutex";

    private Mutex? _singleInstanceMutex;
    private readonly SettingsService _settingsService = new();
    private readonly HelperLauncher _helperLauncher = new();
    private readonly NotificationService _notificationService = new();
    private readonly WidgetViewModel _widgetViewModel = new();
    private readonly object _watcherLock = new();

    private UserSettings _settings = new();
    private LiveMetricsProvider? _liveMetrics;
    private DispatcherTimer? _usageTimer;
    private DispatcherTimer? _spaceTimer;
    private DispatcherTimer? _opacitySaveTimer;
    private FileSystemWatcher? _snapshotWatcher;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _clickThroughMenuItem;
    private WidgetWindow? _widgetWindow;
    private MainWindow? _mainWindow;
    private DateTime _lastWatcherReload = DateTime.MinValue;
    private AppThemeMode? _appliedThemeMode;

    public event EventHandler? SnapshotUpdated;

    public SettingsService SettingsService => _settingsService;
    public HelperLauncher HelperLauncher => _helperLauncher;
    public WidgetViewModel WidgetViewModel => _widgetViewModel;
    public UserSettings CurrentSettings => _settings;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _settings = _settingsService.Load();
        LocalizationProxy.Instance.Language = _settings.Language;
        ApplyTheme(_settings.Theme);
        _widgetViewModel.CardOpacity = _settings.Opacity;

        _liveMetrics = new LiveMetricsProvider();

        InitializeWidgetWindow();
        InitializeTrayIcon();
        LoadInitialDiskState();
        StartTimersAndWatcher();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _usageTimer?.Stop();
        _spaceTimer?.Stop();
        _opacitySaveTimer?.Stop();
        _snapshotWatcher?.Dispose();
        _liveMetrics?.Dispose();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    public void ApplyTheme(AppThemeMode mode)
    {
        if (_appliedThemeMode == mode && Resources.MergedDictionaries.Count > 0)
        {
            return;
        }

        _appliedThemeMode = mode;
        bool useDark = mode switch
        {
            AppThemeMode.Dark => true,
            AppThemeMode.Light => false,
            _ => SettingsService.IsWindowsDarkThemeEnabled()
        };

        string uri = useDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml";
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(uri, UriKind.Relative) });
    }

    public void UpdateOpacityLive(double normalizedOpacity)
    {
        double clamped = Math.Clamp(normalizedOpacity, 0.4, 1.0);
        _settings = _settings with { Opacity = clamped };
        _widgetViewModel.CardOpacity = clamped;

        if (_opacitySaveTimer is null)
        {
            _opacitySaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _opacitySaveTimer.Tick += (_, _) =>
            {
                _opacitySaveTimer.Stop();
                TrySaveSettingsSafe(_settings);
            };
        }

        _opacitySaveTimer.Stop();
        _opacitySaveTimer.Start();
    }

    public void UpdateSettings(UserSettings updated)
    {
        bool languageChanged = _settings.Language != updated.Language;
        bool thresholdChanged = _settings.LowFreeSpaceWarningPercent != updated.LowFreeSpaceWarningPercent;
        bool themeChanged = _settings.Theme != updated.Theme;

        _settings = updated;
        TrySaveSettingsSafe(updated);

        if (themeChanged)
        {
            ApplyTheme(updated.Theme);
        }

        if (languageChanged)
        {
            LocalizationProxy.Instance.Language = updated.Language;
            RebuildTrayMenu();
        }

        if (languageChanged || thresholdChanged)
        {
            _widgetViewModel.RefreshLocalization(updated.LowFreeSpaceWarningPercent);
            SnapshotUpdated?.Invoke(this, EventArgs.Empty);
        }

        _widgetViewModel.CardOpacity = updated.Opacity;
        _widgetWindow?.ApplyWindowBehavior(updated);
        if (_clickThroughMenuItem is not null)
        {
            _clickThroughMenuItem.Checked = updated.ClickThrough;
        }
    }

    public async Task TriggerSmartScanAsync()
    {
        if (_widgetViewModel.IsScanning)
        {
            return;
        }

        _widgetViewModel.IsScanning = true;
        _widgetViewModel.RefreshFooterText();
        try
        {
            var result = await _helperLauncher.RunElevatedAsync("--scan-health");
            if (result.Status == HelperRunStatus.Succeeded)
            {
                ReloadHealthSnapshot(notifyAlerts: true);
            }
            else if (result.Status == HelperRunStatus.Failed)
            {
                _widgetViewModel.StatusFooterText = LocalizationProxy.Instance["WidgetSmartError"];
            }
        }
        finally
        {
            _widgetViewModel.IsScanning = false;
            if (_widgetViewModel.StatusFooterText != LocalizationProxy.Instance["WidgetSmartError"])
            {
                _widgetViewModel.RefreshFooterText();
            }
        }
    }

    public void ReloadHealthSnapshot(bool notifyAlerts)
    {
        EnsureSnapshotWatcherAttached();
        var snapshot = JsonAtomicStore.TryRead<HealthSnapshotFile>(RuntimeEnvironmentInfo.GetHealthSnapshotPath());
        if (snapshot is null)
        {
            return;
        }

        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            return;
        }

        try
        {
            Dispatcher.Invoke(() =>
            {
                _widgetViewModel.ApplyHealthSnapshot(snapshot, lowFreeSpaceThreshold: _settings.LowFreeSpaceWarningPercent);
                SnapshotUpdated?.Invoke(this, EventArgs.Empty);

                if (notifyAlerts)
                {
                    foreach (var d in _widgetViewModel.Disks)
                    {
                        _notificationService.NotifyNewAlerts(
                            d.DiskId,
                            d.DisplayName,
                            d.Snapshot.Alerts,
                            _settings.MutedDiskIds,
                            _settings.Language);
                    }
                }
            });
        }
        catch (TaskCanceledException)
        {
            // App is shutting down
        }
    }

    private void TrySaveSettingsSafe(UserSettings settings)
    {
        try
        {
            _settingsService.Save(settings);
        }
        catch
        {
            // Keep widget alive even if C: enters Read-Only mode
        }
    }

    private void InitializeWidgetWindow()
    {
        _widgetWindow = new WidgetWindow(
            _widgetViewModel,
            _settings,
            onCustomPositionMoved: (left, top) =>
            {
                UpdateSettings(_settings with
                {
                    PositionPreset = WidgetPositionPreset.Custom,
                    CustomLeft = left,
                    CustomTop = top
                });
            },
            onRefreshSmartRequested: () => _ = TriggerSmartScanAsync(),
            onOpenMainRequested: OpenMainWindow,
            onHideRequested: () => _widgetWindow?.Hide());

        _widgetWindow.Show();
    }

    public void OpenMainWindow(string? diskId = null)
    {
        if (_mainWindow is not null)
        {
            _mainWindow.SelectDisk(diskId);
            if (_mainWindow.WindowState == WindowState.Minimized)
            {
                _mainWindow.WindowState = WindowState.Normal;
            }
            _mainWindow.Activate();
            return;
        }

        _mainWindow = new MainWindow(this, diskId);
        _mainWindow.Closed += (_, _) => _mainWindow = null;
        _mainWindow.Show();
        _mainWindow.Activate();
    }

    private void InitializeTrayIcon()
    {
        Icon? icon = null;
        string icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "dld-disk.ico");
        if (File.Exists(icoPath))
        {
            icon = new Icon(icoPath);
        }

        _trayIcon = new Forms.NotifyIcon
        {
            Text = LocalizationProxy.Instance["TrayTooltip"],
            Icon = icon ?? SystemIcons.Application,
            Visible = true
        };

        RebuildTrayMenu();
        _trayIcon.DoubleClick += (_, _) => ToggleWidgetVisibility();
    }

    private void RebuildTrayMenu()
    {
        if (_trayIcon is null) return;
        var loc = LocalizationProxy.Instance;
        _trayIcon.Text = loc["TrayTooltip"];

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(loc["TrayShowHide"], null, (_, _) => ToggleWidgetVisibility());
        menu.Items.Add(loc["TrayRefreshSmart"], null, (_, _) => _ = TriggerSmartScanAsync());
        menu.Items.Add(loc["TrayOpenDetails"], null, (_, _) => OpenMainWindow(null));
        menu.Items.Add(new Forms.ToolStripSeparator());

        _clickThroughMenuItem = new Forms.ToolStripMenuItem(loc["TrayClickThrough"])
        {
            CheckOnClick = true,
            Checked = _settings.ClickThrough
        };
        _clickThroughMenuItem.Click += (_, _) =>
        {
            UpdateSettings(_settings with { ClickThrough = _clickThroughMenuItem.Checked });
        };
        menu.Items.Add(_clickThroughMenuItem);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(loc["TrayExit"], null, (_, _) => Shutdown());

        var oldMenu = _trayIcon.ContextMenuStrip;
        _trayIcon.ContextMenuStrip = menu;
        oldMenu?.Dispose();
    }

    private void ToggleWidgetVisibility()
    {
        if (_widgetWindow is null) return;
        if (_widgetWindow.IsVisible)
        {
            _widgetWindow.Hide();
        }
        else
        {
            _widgetWindow.Show();
            _widgetWindow.ApplyWindowBehavior(_settings);
        }
    }

    private void LoadInitialDiskState()
    {
        var snapshot = JsonAtomicStore.TryRead<HealthSnapshotFile>(RuntimeEnvironmentInfo.GetHealthSnapshotPath());
        if (snapshot is not null)
        {
            _widgetViewModel.ApplyHealthSnapshot(snapshot, lowFreeSpaceThreshold: _settings.LowFreeSpaceWarningPercent);
            SnapshotUpdated?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            Task.Run(() =>
            {
                var basic = LiveMetricsProvider.EnumerateBasicDisksWithoutElevation(_settings.LowFreeSpaceWarningPercent);
                if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                try
                {
                    Dispatcher.Invoke(() =>
                    {
                        _widgetViewModel.ApplyHealthSnapshot(null, basic, _settings.LowFreeSpaceWarningPercent);
                        SnapshotUpdated?.Invoke(this, EventArgs.Empty);
                    });
                }
                catch (TaskCanceledException) { }
            });
        }
    }

    private void StartTimersAndWatcher()
    {
        _usageTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _usageTimer.Tick += (_, _) =>
        {
            if (_liveMetrics is null || _widgetWindow is not { IsVisible: true }) return;
            var usage = _liveMetrics.SampleDiskActivePercent();
            _widgetViewModel.UpdateLiveUsage(usage);
        };
        _usageTimer.Start();

        _spaceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _spaceTimer.Tick += async (_, _) =>
        {
            var spaces = await Task.Run(LiveMetricsProvider.QueryDiskFreeSpaceByPhysicalIndex);
            _widgetViewModel.UpdateLiveFreeSpace(spaces, _settings.LowFreeSpaceWarningPercent);
            EnsureSnapshotWatcherAttached();
        };
        _spaceTimer.Start();

        EnsureSnapshotWatcherAttached();
    }

    private void EnsureSnapshotWatcherAttached()
    {
        if (_snapshotWatcher is not null)
        {
            return;
        }

        // Do not pre-create %ProgramData%\DLD_Disk unelevated; let elevated DLD.Helper create and own it.
        string dir = RuntimeEnvironmentInfo.GetProgramDataDir();
        if (!Directory.Exists(dir))
        {
            return;
        }

        try
        {
            _snapshotWatcher = new FileSystemWatcher(dir, "health_snapshot.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _snapshotWatcher.Changed += (_, _) => ScheduleDebouncedSnapshotReload();
            _snapshotWatcher.Created += (_, _) => ScheduleDebouncedSnapshotReload();
            _snapshotWatcher.Renamed += (_, _) => ScheduleDebouncedSnapshotReload();
        }
        catch
        {
            // Retry on next timer tick if unavailable
        }
    }

    private void ScheduleDebouncedSnapshotReload()
    {
        lock (_watcherLock)
        {
            if ((DateTime.UtcNow - _lastWatcherReload).TotalMilliseconds < 800)
            {
                return;
            }
            _lastWatcherReload = DateTime.UtcNow;
        }

        Task.Delay(250).ContinueWith(_ => ReloadHealthSnapshot(notifyAlerts: true));
    }
}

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

    private UserSettings _settings = new();
    private LiveMetricsProvider? _liveMetrics;
    private DispatcherTimer? _usageTimer;
    private DispatcherTimer? _spaceTimer;
    private FileSystemWatcher? _snapshotWatcher;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _clickThroughMenuItem;
    private WidgetWindow? _widgetWindow;
    private MainWindow? _mainWindow;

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

    public void UpdateSettings(UserSettings updated)
    {
        _settings = updated;
        try
        {
            _settingsService.Save(updated);
        }
        catch
        {
            // Keep widget alive even if C: enters Read-Only mode
        }
        ApplyTheme(updated.Theme);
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
        _widgetViewModel.StatusFooterText = "Lendo SMART...";
        try
        {
            var result = await _helperLauncher.RunElevatedAsync("--scan-health");
            if (result.Status == HelperRunStatus.Succeeded)
            {
                ReloadHealthSnapshot(notifyAlerts: true);
            }
            else if (result.Status == HelperRunStatus.CancelledByUser)
            {
                _widgetViewModel.StatusFooterText = _widgetViewModel.LastSmartScanUtc.HasValue
                    ? $"SMART: {_widgetViewModel.LastSmartScanUtc.Value.ToLocalTime():HH:mm}"
                    : "SMART pendente";
            }
            else
            {
                _widgetViewModel.StatusFooterText = "Erro SMART";
            }
        }
        finally
        {
            _widgetViewModel.IsScanning = false;
        }
    }

    public void ReloadHealthSnapshot(bool notifyAlerts)
    {
        EnsureSnapshotWatcherAttached();
        var snapshot = JsonAtomicStore.TryRead<HealthSnapshotFile>(RuntimeEnvironmentInfo.GetHealthSnapshotPath());
        if (snapshot is not null)
        {
            Dispatcher.Invoke(() =>
            {
                _widgetViewModel.ApplyHealthSnapshot(snapshot);
                if (notifyAlerts)
                {
                    foreach (var d in snapshot.Disks)
                    {
                        _notificationService.NotifyNewAlerts(d.DiskId, d.FriendlyName, d.Alerts, _settings.MutedDiskIds);
                    }
                }
            });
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
            Text = "DLD Disk — Monitor de Saúde de Discos",
            Icon = icon ?? SystemIcons.Application,
            Visible = true
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Mostrar / Ocultar Widget", null, (_, _) => ToggleWidgetVisibility());
        menu.Items.Add("Atualizar Saúde SMART Agora", null, (_, _) => _ = TriggerSmartScanAsync());
        menu.Items.Add("Detalhes e Otimizador...", null, (_, _) => OpenMainWindow(null));
        menu.Items.Add(new Forms.ToolStripSeparator());

        _clickThroughMenuItem = new Forms.ToolStripMenuItem("Modo Clique-Através")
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
        menu.Items.Add("Sair do DLD Disk", null, (_, _) => Shutdown());

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => ToggleWidgetVisibility();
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
            _widgetViewModel.ApplyHealthSnapshot(snapshot);
        }
        else
        {
            Task.Run(() =>
            {
                var basic = LiveMetricsProvider.EnumerateBasicDisksWithoutElevation(_settings.LowFreeSpaceWarningPercent);
                Dispatcher.Invoke(() => _widgetViewModel.ApplyHealthSnapshot(null, basic));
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
            _widgetViewModel.UpdateLiveFreeSpace(spaces);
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

    private DateTime _lastWatcherReload = DateTime.MinValue;
    private void ScheduleDebouncedSnapshotReload()
    {
        if ((DateTime.UtcNow - _lastWatcherReload).TotalMilliseconds < 800)
        {
            return;
        }
        _lastWatcherReload = DateTime.UtcNow;
        Task.Delay(250).ContinueWith(_ => ReloadHealthSnapshot(notifyAlerts: true));
    }
}

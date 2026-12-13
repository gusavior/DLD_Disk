using System.Windows;
using System.Windows.Input;
using DLD.Core.Models;
using DLD.Widget.Services;
using DLD.Widget.ViewModels;

namespace DLD.Widget.Views;

public partial class WidgetWindow : Window
{
    private UserSettings _settings;
    private readonly Action<double, double> _onCustomPositionMoved;
    private readonly Action _onRefreshSmartRequested;
    private readonly Action<string?> _onOpenMainRequested;
    private readonly Action _onHideRequested;
    private IDisposable? _desktopHook;

    public WidgetWindow(
        WidgetViewModel viewModel,
        UserSettings settings,
        Action<double, double> onCustomPositionMoved,
        Action onRefreshSmartRequested,
        Action<string?> onOpenMainRequested,
        Action onHideRequested)
    {
        InitializeComponent();
        DataContext = viewModel;
        _settings = settings;
        _onCustomPositionMoved = onCustomPositionMoved;
        _onRefreshSmartRequested = onRefreshSmartRequested;
        _onOpenMainRequested = onOpenMainRequested;
        _onHideRequested = onHideRequested;

        SourceInitialized += (_, _) => ApplyWindowBehavior(_settings, bringVisibleNow: true);
        Loaded += (_, _) =>
        {
            ApplyWindowBehavior(_settings, bringVisibleNow: true);
            _desktopHook ??= WindowPositioner.WatchDesktopShowEvents(() =>
            {
                if (!IsVisible || _settings.LayerMode != WidgetLayerMode.DesktopBottom)
                {
                    return;
                }

                Dispatcher.BeginInvoke(() =>
                {
                    if (IsVisible && _settings.LayerMode == WidgetLayerMode.DesktopBottom)
                    {
                        WindowPositioner.BringAboveDesktop(this);
                    }
                });
            });
        };

        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && IsVisible)
            {
                WindowState = WindowState.Normal;
                if (_settings.LayerMode == WidgetLayerMode.DesktopBottom)
                {
                    WindowPositioner.BringAboveDesktop(this);
                }
            }
        };

        Closed += (_, _) =>
        {
            _desktopHook?.Dispose();
            _desktopHook = null;
        };
    }

    public void ApplyWindowBehavior(UserSettings settings, bool bringVisibleNow = false)
    {
        _settings = settings;
        WindowPositioner.ApplyPosition(this, settings);
        WindowPositioner.ApplyLayerAndClickThrough(this, settings.LayerMode, settings.ClickThrough, bringVisibleNow);
    }

    public void RevealOnDesktop()
    {
        if (!IsVisible)
        {
            Show();
        }
        WindowState = WindowState.Normal;
        ApplyWindowBehavior(_settings, bringVisibleNow: true);
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _settings.LockPosition)
        {
            return;
        }

        try
        {
            DragMove();
            _onCustomPositionMoved(Left, Top);
        }
        catch
        {
            // Ignore drag interruption
        }
    }

    private void RefreshSmartButton_Click(object sender, RoutedEventArgs e) =>
        _onRefreshSmartRequested();

    private void OpenMainButton_Click(object sender, RoutedEventArgs e) =>
        _onOpenMainRequested(null);

    private void HideWidgetButton_Click(object sender, RoutedEventArgs e) =>
        _onHideRequested();

    private void DiskCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DiskCardViewModel vm })
        {
            _onOpenMainRequested(vm.DiskId);
        }
    }
}

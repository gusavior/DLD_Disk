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

        SourceInitialized += (_, _) => ApplyWindowBehavior(_settings);
        Loaded += (_, _) =>
        {
            WindowPositioner.ApplyPosition(this, _settings);
            WindowPositioner.ApplyLayerAndClickThrough(this, _settings.LayerMode, _settings.ClickThrough);
        };
        Activated += (_, _) =>
        {
            if (_settings.LayerMode == WidgetLayerMode.DesktopBottom)
            {
                WindowPositioner.SendToBottom(this);
            }
        };
    }

    public void ApplyWindowBehavior(UserSettings settings)
    {
        _settings = settings;
        WindowPositioner.ApplyPosition(this, settings);
        WindowPositioner.ApplyLayerAndClickThrough(this, settings.LayerMode, settings.ClickThrough);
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

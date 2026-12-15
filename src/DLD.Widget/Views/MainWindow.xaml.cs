using System.Windows;
using DLD.Widget.ViewModels;

namespace DLD.Widget.Views;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _vm;

    public MainWindow(App app, string? initialDiskId = null)
    {
        InitializeComponent();
        _vm = new MainWindowViewModel(app, initialDiskId);
        DataContext = _vm;
        Closed += (_, _) => _vm.Dispose();
    }

    public void SelectDisk(string? diskId) => _vm.SelectDisk(diskId);

    private void RefreshSmart_Click(object sender, RoutedEventArgs e) =>
        _ = _vm.RefreshSmartNowAsync();

    private void ScanVolumeIntegrity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: VolumeCheckButtonItem item })
        {
            _ = _vm.ScanVolumeIntegrityAsync(item.Volume);
        }
    }

    private void SaveTbw_Click(object sender, RoutedEventArgs e) =>
        _vm.SaveRatedTbwForSelectedDisk();

    private void RefreshOptimizations_Click(object sender, RoutedEventArgs e) =>
        _ = _vm.RefreshOptimizerStatusAsync();

    private void ApplyOptimization_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: OptimizationCardViewModel card })
        {
            _ = _vm.ApplyOptimizationAsync(card);
        }
    }

    private void RevertOptimization_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: OptimizationCardViewModel card })
        {
            _ = _vm.RevertOptimizationAsync(card);
        }
    }

    private void InstallSchedule_Click(object sender, RoutedEventArgs e) =>
        _ = _vm.InstallScheduleAsync();

    private void RemoveSchedule_Click(object sender, RoutedEventArgs e) =>
        _ = _vm.RemoveScheduleAsync();

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) =>
        MainWindowViewModel.OpenExternalUrl("https://github.com/gusavior/DLD_Disk");

    private void OpenLivePixSupport_Click(object sender, RoutedEventArgs e) =>
        MainWindowViewModel.OpenExternalUrl("https://livepix.gg/gusame");

    private void OpenLivePixSub_Click(object sender, RoutedEventArgs e) =>
        MainWindowViewModel.OpenExternalUrl("https://livepix.gg/gusame/assinatura");

    private void OpenKoFi_Click(object sender, RoutedEventArgs e) =>
        MainWindowViewModel.OpenExternalUrl("https://ko-fi.com/gusame");
}

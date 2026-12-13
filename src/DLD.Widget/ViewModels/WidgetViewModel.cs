using System.Collections.ObjectModel;
using DLD.Core.Health;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using DLD.Widget.Services;

namespace DLD.Widget.ViewModels;

public sealed class WidgetViewModel : ObservableObject
{
    private bool _needsSmartActivation;
    private bool _isScanning;
    private double _cardOpacity = 0.88;
    private string _statusFooterText = string.Empty;
    private DateTimeOffset? _lastSmartScanUtc;
    private int _lowFreeSpaceThreshold = 15;

    public ObservableCollection<DiskCardViewModel> Disks { get; } = [];

    public bool NeedsSmartActivation
    {
        get => _needsSmartActivation;
        set => SetProperty(ref _needsSmartActivation, value);
    }

    public bool IsScanning
    {
        get => _isScanning;
        set => SetProperty(ref _isScanning, value);
    }

    public double CardOpacity
    {
        get => _cardOpacity;
        set => SetProperty(ref _cardOpacity, Math.Clamp(value, 0.4, 1.0));
    }

    public string StatusFooterText
    {
        get => _statusFooterText;
        set => SetProperty(ref _statusFooterText, value);
    }

    public DateTimeOffset? LastSmartScanUtc
    {
        get => _lastSmartScanUtc;
        private set => SetProperty(ref _lastSmartScanUtc, value);
    }

    public void ApplyHealthSnapshot(
        HealthSnapshotFile? snapshot,
        IReadOnlyList<DiskSnapshot>? basicFallbackDisks = null,
        int lowFreeSpaceThreshold = 15)
    {
        _lowFreeSpaceThreshold = lowFreeSpaceThreshold;
        var sourceDisks = snapshot?.Disks ?? basicFallbackDisks ?? Array.Empty<DiskSnapshot>();
        LastSmartScanUtc = snapshot?.CapturedAtUtc;

        // Hide the activation banner once a real elevated snapshot file has been written (even on RAID/VMD systems)
        NeedsSmartActivation = snapshot is null;

        var existingById = new Dictionary<string, DiskCardViewModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in Disks)
        {
            existingById.TryAdd(d.DiskId, d);
        }

        var incomingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var allHistory = HistoryLogStore.ReadAll(RuntimeEnvironmentInfo.GetHistoryLogPath());
        var historyByDisk = allHistory
            .GroupBy(e => e.DiskId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<HealthHistoryEntry>)g.ToArray(), StringComparer.OrdinalIgnoreCase);

        foreach (var disk in sourceDisks.OrderBy(d => d.PhysicalIndex))
        {
            if (!incomingIds.Add(disk.DiskId))
            {
                continue;
            }

            bool mediaIncreasing = false;
            if (disk.Smart.Source == HealthSource.NvmeDirect && historyByDisk.TryGetValue(disk.DiskId, out var entries))
            {
                var trend = HistoryAnalyzer.AnalyzeMediaErrorTrend(entries, LocalizationProxy.Instance.Language, disk.Smart.MediaErrors);
                mediaIncreasing = trend.Kind == MediaErrorTrendKind.Increasing;
            }

            if (existingById.TryGetValue(disk.DiskId, out var existing))
            {
                existing.ApplySnapshot(disk, snapshot?.CapturedAtUtc, lowFreeSpaceThreshold, mediaIncreasing);
            }
            else
            {
                Disks.Add(new DiskCardViewModel(disk, snapshot?.CapturedAtUtc, lowFreeSpaceThreshold, mediaIncreasing));
            }
        }

        for (int i = Disks.Count - 1; i >= 0; i--)
        {
            if (!incomingIds.Contains(Disks[i].DiskId))
            {
                Disks.RemoveAt(i);
            }
        }

        RefreshFooterText();
    }

    public void UpdateLiveUsage(IReadOnlyDictionary<int, double> usageByPhysicalIndex)
    {
        foreach (var disk in Disks)
        {
            if (usageByPhysicalIndex.TryGetValue(disk.PhysicalIndex, out double pct))
            {
                disk.UsagePercent = pct;
            }
        }
    }

    public void UpdateLiveFreeSpace(IReadOnlyDictionary<int, DiskSpaceInfo> spaceByPhysicalIndex, int lowFreeSpaceThreshold)
    {
        _lowFreeSpaceThreshold = lowFreeSpaceThreshold;
        foreach (var disk in Disks)
        {
            spaceByPhysicalIndex.TryGetValue(disk.PhysicalIndex, out var info);
            disk.UpdateSpace(info, lowFreeSpaceThreshold);
        }
    }

    public void RefreshLocalization(int lowFreeSpaceThreshold)
    {
        _lowFreeSpaceThreshold = lowFreeSpaceThreshold;
        foreach (var disk in Disks)
        {
            disk.RefreshLocalization(lowFreeSpaceThreshold);
        }
        RefreshFooterText();
    }

    public void RefreshFooterText()
    {
        if (IsScanning)
        {
            StatusFooterText = LocalizationProxy.Instance["WidgetReadingSmart"];
            return;
        }

        StatusFooterText = LastSmartScanUtc.HasValue
            ? LocalizationProxy.Instance.Format("WidgetSmartTime", LastSmartScanUtc.Value.ToLocalTime().ToString("HH:mm"))
            : LocalizationProxy.Instance["WidgetSmartPending"];
    }
}

using System.Collections.ObjectModel;
using DLD.Core.Models;

namespace DLD.Widget.ViewModels;

public sealed class WidgetViewModel : ObservableObject
{
    private bool _needsSmartActivation;
    private bool _isScanning;
    private double _cardOpacity = 0.88;
    private string _statusFooterText = string.Empty;
    private DateTimeOffset? _lastSmartScanUtc;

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

    public void ApplyHealthSnapshot(HealthSnapshotFile? snapshot, IReadOnlyList<DiskSnapshot>? basicFallbackDisks = null)
    {
        var sourceDisks = snapshot?.Disks ?? basicFallbackDisks ?? Array.Empty<DiskSnapshot>();
        LastSmartScanUtc = snapshot?.CapturedAtUtc;

        bool anyRealSmart = sourceDisks.Any(d => d.Smart.Source is HealthSource.NvmeDirect or HealthSource.SataDirect);
        NeedsSmartActivation = snapshot is null || (!anyRealSmart && sourceDisks.Any(d => d.BusType != DiskBusType.Usb));

        var existingById = new Dictionary<string, DiskCardViewModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in Disks)
        {
            existingById.TryAdd(d.DiskId, d);
        }

        var incomingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var disk in sourceDisks.OrderBy(d => d.PhysicalIndex))
        {
            if (!incomingIds.Add(disk.DiskId))
            {
                continue;
            }
            if (existingById.TryGetValue(disk.DiskId, out var existing))
            {
                existing.ApplySnapshot(disk, snapshot?.CapturedAtUtc);
            }
            else
            {
                Disks.Add(new DiskCardViewModel(disk, snapshot?.CapturedAtUtc));
            }
        }

        for (int i = Disks.Count - 1; i >= 0; i--)
        {
            if (!incomingIds.Contains(Disks[i].DiskId))
            {
                Disks.RemoveAt(i);
            }
        }

        StatusFooterText = snapshot is not null
            ? $"SMART: {snapshot.CapturedAtUtc.ToLocalTime():HH:mm}"
            : "SMART pendente";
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

    public void UpdateLiveFreeSpace(IReadOnlyDictionary<int, DiskSpaceInfo> spaceByPhysicalIndex)
    {
        foreach (var disk in Disks)
        {
            if (spaceByPhysicalIndex.TryGetValue(disk.PhysicalIndex, out var info))
            {
                disk.UpdateSpace(info);
            }
        }
    }
}

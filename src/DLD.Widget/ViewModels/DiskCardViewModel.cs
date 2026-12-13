using System.Text;
using DLD.Core.Health;
using DLD.Core.Localization;
using DLD.Core.Models;
using DLD.Widget.Services;

namespace DLD.Widget.ViewModels;

public enum DiskVisualState
{
    Unknown,
    Good,
    Warning,
    Critical
}

public sealed class DiskCardViewModel : ObservableObject
{
    private double _usagePercent;
    private double? _freeSpacePercent;
    private int? _compositeHealth;
    private int? _temperatureC;
    private string _primaryAlertText = string.Empty;
    private bool _hasAlert;
    private bool _isCriticalAlert;
    private DiskVisualState _visualState = DiskVisualState.Unknown;
    private string _tooltipText = string.Empty;
    private DiskSnapshot _snapshot;
    private DateTimeOffset? _capturedAtUtc;
    private int _lowFreeSpaceThreshold = 15;
    private bool _mediaErrorsIncreasing;

    public DiskCardViewModel(DiskSnapshot snapshot, DateTimeOffset? capturedAtUtc, int lowFreeSpaceThreshold = 15, bool mediaErrorsIncreasing = false)
    {
        _snapshot = snapshot;
        _capturedAtUtc = capturedAtUtc;
        _lowFreeSpaceThreshold = lowFreeSpaceThreshold;
        _mediaErrorsIncreasing = mediaErrorsIncreasing;
        ApplySnapshot(snapshot, capturedAtUtc, lowFreeSpaceThreshold, mediaErrorsIncreasing);
    }

    public string DiskId => _snapshot.DiskId;
    public int PhysicalIndex => _snapshot.PhysicalIndex;
    public string DisplayName => _snapshot.FriendlyName;
    public string DriveLettersBadge => _snapshot.DriveLetters.Count > 0 ? string.Join(" ", _snapshot.DriveLetters) : string.Empty;

    public string BusBadge => _snapshot.BusType switch
    {
        DiskBusType.Nvme => "NVMe",
        DiskBusType.Usb => "USB",
        _ when _snapshot.MediaKind == DiskMediaKind.Ssd => "SSD",
        _ when _snapshot.MediaKind == DiskMediaKind.Hdd => "HDD",
        _ => "DISK"
    };

    public DiskSnapshot Snapshot => _snapshot;

    public double UsagePercent
    {
        get => _usagePercent;
        set
        {
            if (SetProperty(ref _usagePercent, Math.Clamp(value, 0, 100)))
            {
                OnPropertyChanged(nameof(UsageText));
            }
        }
    }

    public double? FreeSpacePercent
    {
        get => _freeSpacePercent;
        set
        {
            if (SetProperty(ref _freeSpacePercent, value))
            {
                OnPropertyChanged(nameof(FreeSpaceText));
            }
        }
    }

    public int? CompositeHealth
    {
        get => _compositeHealth;
        private set
        {
            if (SetProperty(ref _compositeHealth, value))
            {
                OnPropertyChanged(nameof(HealthText));
            }
        }
    }

    public int? TemperatureC
    {
        get => _temperatureC;
        private set
        {
            if (SetProperty(ref _temperatureC, value))
            {
                OnPropertyChanged(nameof(TemperatureText));
                OnPropertyChanged(nameof(HasTemperature));
            }
        }
    }

    public string UsageText => LocalizationProxy.Instance.Format("MetricUsage", Math.Round(UsagePercent));
    public string FreeSpaceText => FreeSpacePercent.HasValue
        ? LocalizationProxy.Instance.Format("MetricFree", Math.Round(FreeSpacePercent.Value))
        : LocalizationProxy.Instance["MetricFreeNa"];
    public string HealthText => CompositeHealth.HasValue
        ? LocalizationProxy.Instance.Format("MetricHealth", CompositeHealth.Value)
        : LocalizationProxy.Instance["MetricHealthNa"];
    public string TemperatureText => TemperatureC.HasValue ? $"{TemperatureC.Value}°C" : string.Empty;
    public bool HasTemperature => TemperatureC.HasValue;

    public string PrimaryAlertText
    {
        get => _primaryAlertText;
        private set => SetProperty(ref _primaryAlertText, value);
    }

    public bool HasAlert
    {
        get => _hasAlert;
        private set => SetProperty(ref _hasAlert, value);
    }

    public bool IsCriticalAlert
    {
        get => _isCriticalAlert;
        private set => SetProperty(ref _isCriticalAlert, value);
    }

    public DiskVisualState VisualState
    {
        get => _visualState;
        private set
        {
            if (SetProperty(ref _visualState, value))
            {
                OnPropertyChanged(nameof(StatusSymbol));
            }
        }
    }

    public string StatusSymbol => VisualState == DiskVisualState.Critical ? "▲" : "●";

    public string TooltipText
    {
        get => _tooltipText;
        private set => SetProperty(ref _tooltipText, value);
    }

    public void ApplySnapshot(DiskSnapshot snapshot, DateTimeOffset? capturedAtUtc, int lowFreeSpaceThreshold = 15, bool mediaErrorsIncreasing = false)
    {
        _capturedAtUtc = capturedAtUtc;
        _lowFreeSpaceThreshold = lowFreeSpaceThreshold;
        _mediaErrorsIncreasing = mediaErrorsIncreasing;
        FreeSpacePercent = snapshot.FreeSpacePercent;

        ReevaluateLocalized(snapshot);
    }

    public void UpdateSpace(DiskSpaceInfo? space, int lowFreeSpaceThreshold)
    {
        _lowFreeSpaceThreshold = lowFreeSpaceThreshold;
        FreeSpacePercent = space?.FreePercent;
        var updated = _snapshot with
        {
            FreeSpacePercent = space?.FreePercent,
            TotalVolumeBytes = space?.TotalBytes,
            FreeVolumeBytes = space?.FreeBytes,
            DriveLetters = space?.DriveLetters ?? Array.Empty<string>()
        };
        ReevaluateLocalized(updated);
    }

    public void RefreshLocalization(int lowFreeSpaceThreshold)
    {
        _lowFreeSpaceThreshold = lowFreeSpaceThreshold;
        ReevaluateLocalized(_snapshot);
        OnPropertyChanged(nameof(UsageText));
        OnPropertyChanged(nameof(FreeSpaceText));
        OnPropertyChanged(nameof(HealthText));
    }

    private void ReevaluateLocalized(DiskSnapshot baseSnapshot)
    {
        AppLanguage lang = LocalizationProxy.Instance.Language;
        var eval = CompositeHealthCalculator.Evaluate(
            baseSnapshot.Smart,
            baseSnapshot.MediaKind,
            baseSnapshot.IsWindowsReadOnly,
            baseSnapshot.FreeSpacePercent,
            _lowFreeSpaceThreshold,
            lang,
            _mediaErrorsIncreasing);

        _snapshot = baseSnapshot with
        {
            CompositeHealth = eval.CompositeHealth,
            HealthBreakdown = eval.BreakdownSummary,
            Alerts = eval.Alerts
        };

        OnPropertyChanged(nameof(Snapshot));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(BusBadge));
        OnPropertyChanged(nameof(DriveLettersBadge));

        CompositeHealth = _snapshot.CompositeHealth;
        TemperatureC = _snapshot.Smart.TemperatureC;

        var topAlert = _snapshot.Alerts.OrderByDescending(a => a.Severity).FirstOrDefault();
        HasAlert = topAlert is not null;
        IsCriticalAlert = topAlert?.Severity == AlertSeverity.Critical;
        PrimaryAlertText = topAlert is not null ? $"⚠ {topAlert.Title}" : string.Empty;

        if (IsCriticalAlert || (CompositeHealth.HasValue && CompositeHealth.Value < 30))
        {
            VisualState = DiskVisualState.Critical;
        }
        else if (HasAlert || (CompositeHealth.HasValue && CompositeHealth.Value < 70))
        {
            VisualState = DiskVisualState.Warning;
        }
        else if (CompositeHealth.HasValue)
        {
            VisualState = DiskVisualState.Good;
        }
        else
        {
            VisualState = DiskVisualState.Unknown;
        }

        TooltipText = BuildTooltip(_snapshot, _capturedAtUtc, lang);
    }

    private static string BuildTooltip(DiskSnapshot d, DateTimeOffset? capturedAtUtc, AppLanguage lang)
    {
        var sb = new StringBuilder();
        var culture = DldStrings.GetCulture(lang);
        sb.AppendLine($"{d.FriendlyName} ({d.BusType})");

        if (d.DriveLetters.Count > 0)
        {
            sb.AppendLine(DldStrings.Format("TooltipVolumes", lang, string.Join(", ", d.DriveLetters)));
        }

        if (d.Smart.Source == HealthSource.NvmeDirect)
        {
            sb.AppendLine(DldStrings.Format("AttrNvmeSpare", lang, d.Smart.AvailableSpare ?? 0, d.Smart.AvailableSpareThreshold ?? 0));
            sb.AppendLine(DldStrings.Format("AttrNvmeWear", lang, d.Smart.PercentageUsed ?? 0, d.Smart.CriticalWarning));
            if (d.Smart.DataUnitsWrittenBytes.HasValue)
            {
                double tbw = d.Smart.DataUnitsWrittenBytes.Value / 1_000_000_000_000.0;
                sb.AppendLine(DldStrings.Format("AttrNvmeTbw", lang, tbw.ToString("0.00", culture)));
            }
            sb.AppendLine(DldStrings.Format("AttrNvmeErrorsHours", lang, d.Smart.MediaErrors ?? 0, d.Smart.PowerOnHours?.ToString("N0", culture) ?? "—"));
        }
        else if (d.Smart.Source == HealthSource.SataDirect)
        {
            if (d.Smart.SataLifeRemaining.HasValue)
            {
                sb.AppendLine(DldStrings.Format("AttrSataLife", lang, d.Smart.SataLifeRemaining.Value));
            }
            sb.AppendLine(DldStrings.Format("AttrSataSectors", lang, d.Smart.ReallocatedSectors ?? 0, d.Smart.PendingSectors ?? 0, d.Smart.UncorrectableSectors ?? 0));
        }
        else
        {
            sb.AppendLine(d.Smart.UnavailableReason ?? DldStrings.Get("SourceUnavailable", lang));
        }

        if (d.Alerts.Count > 0)
        {
            sb.AppendLine();
            foreach (var alert in d.Alerts)
            {
                sb.AppendLine($"• {alert.Message}");
            }
        }

        if (capturedAtUtc.HasValue)
        {
            sb.Append(DldStrings.Format("TooltipLastScan", lang, capturedAtUtc.Value.ToLocalTime().ToString("dd/MM HH:mm", culture)));
        }

        return sb.ToString().TrimEnd();
    }
}

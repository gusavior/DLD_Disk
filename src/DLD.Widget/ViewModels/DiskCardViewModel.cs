using System.Globalization;
using System.Text;
using DLD.Core.Models;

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

    public DiskCardViewModel(DiskSnapshot snapshot, DateTimeOffset? capturedAtUtc)
    {
        _snapshot = snapshot;
        ApplySnapshot(snapshot, capturedAtUtc);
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

    public string UsageText => $"Uso {Math.Round(UsagePercent):0}%";
    public string FreeSpaceText => FreeSpacePercent.HasValue ? $"Livre {Math.Round(FreeSpacePercent.Value):0}%" : "Livre —";
    public string HealthText => CompositeHealth.HasValue ? $"Saúde {CompositeHealth.Value}%" : "Saúde N/D";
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

    public void ApplySnapshot(DiskSnapshot snapshot, DateTimeOffset? capturedAtUtc)
    {
        _snapshot = snapshot;
        OnPropertyChanged(nameof(Snapshot));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(BusBadge));
        OnPropertyChanged(nameof(DriveLettersBadge));

        if (snapshot.FreeSpacePercent.HasValue)
        {
            FreeSpacePercent = snapshot.FreeSpacePercent;
        }

        CompositeHealth = snapshot.CompositeHealth;
        TemperatureC = snapshot.Smart.TemperatureC;

        var topAlert = snapshot.Alerts.OrderByDescending(a => a.Severity).FirstOrDefault();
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

        TooltipText = BuildTooltip(snapshot, capturedAtUtc);
    }

    public void UpdateSpace(DiskSpaceInfo space)
    {
        FreeSpacePercent = space.FreePercent;
    }

    private static string BuildTooltip(DiskSnapshot d, DateTimeOffset? capturedAtUtc)
    {
        var sb = new StringBuilder();
        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        sb.AppendLine($"{d.FriendlyName} ({d.BusType})");

        if (d.DriveLetters.Count > 0)
        {
            sb.AppendLine($"Volumes: {string.Join(", ", d.DriveLetters)}");
        }

        if (d.Smart.Source == HealthSource.NvmeDirect)
        {
            sb.AppendLine($"Blocos reserva (Available Spare): {d.Smart.AvailableSpare}% (limiar {d.Smart.AvailableSpareThreshold}%)");
            sb.AppendLine($"Desgaste reportado (Percentage Used): {d.Smart.PercentageUsed}%");
            if (d.Smart.DataUnitsWrittenBytes.HasValue)
            {
                double tbw = d.Smart.DataUnitsWrittenBytes.Value / 1_000_000_000_000.0;
                sb.AppendLine($"Total gravado: {tbw.ToString("0.00", ptBr)} TB");
            }
            sb.AppendLine($"Erros de mídia: {d.Smart.MediaErrors ?? 0}");
        }
        else if (d.Smart.Source == HealthSource.SataDirect)
        {
            if (d.Smart.SataLifeRemaining.HasValue)
            {
                sb.AppendLine($"Vida útil SSD SATA: {d.Smart.SataLifeRemaining}%");
            }
            sb.AppendLine($"Setores realocados: {d.Smart.ReallocatedSectors ?? 0} | Pendentes: {d.Smart.PendingSectors ?? 0} | Incorrigíveis: {d.Smart.UncorrectableSectors ?? 0}");
        }
        else
        {
            sb.AppendLine(d.Smart.UnavailableReason ?? "Leitura SMART pendente ou indisponível");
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
            sb.Append($"Última verificação SMART: {capturedAtUtc.Value.ToLocalTime():dd/MM HH:mm}");
        }

        return sb.ToString().TrimEnd();
    }
}

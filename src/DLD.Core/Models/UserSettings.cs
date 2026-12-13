using DLD.Core.Localization;

namespace DLD.Core.Models;

public enum WidgetPositionPreset
{
    TopRight = 0,
    TopLeft = 1,
    BottomRight = 2,
    BottomLeft = 3,
    Custom = 4
}

public enum WidgetLayerMode
{
    DesktopBottom = 0,
    AlwaysOnTop = 1
}

public enum AppThemeMode
{
    Dark = 0,
    Light = 1,
    FollowWindows = 2,
    CarbonRed = 3,
    GraphiteAmber = 4,
    CrimsonDark = 5,
    ForestDark = 6,
    CalmBlueLight = 7,
    CalmGreenLight = 8,
    GamerPinkDark = 9,
    WhitePinkLight = 10,
    BlackGreen = 11,
    ViceCityNeon = 12
}

public sealed record UserSettings
{
    private List<string> _mutedDiskIds = [];
    private Dictionary<string, double> _diskRatedTbwOverrides = new(StringComparer.OrdinalIgnoreCase);

    public AppLanguage Language { get; init; } = AppLanguage.Auto;
    public WidgetPositionPreset PositionPreset { get; init; } = WidgetPositionPreset.TopRight;
    public double? CustomLeft { get; init; }
    public double? CustomTop { get; init; }
    public string? MonitorDeviceName { get; init; }
    public bool LockPosition { get; init; }
    public WidgetLayerMode LayerMode { get; init; } = WidgetLayerMode.DesktopBottom;
    public bool ClickThrough { get; init; }
    public AppThemeMode Theme { get; init; } = AppThemeMode.Dark;
    public double Opacity { get; init; } = 0.88;
    public bool StartWithWindows { get; init; }
    public int LowFreeSpaceWarningPercent { get; init; } = 15;

    public List<string> MutedDiskIds
    {
        get => _mutedDiskIds;
        init => _mutedDiskIds = value ?? [];
    }

    public Dictionary<string, double> DiskRatedTbwOverrides
    {
        get => _diskRatedTbwOverrides;
        init => _diskRatedTbwOverrides = value is not null
            ? new Dictionary<string, double>(value, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    }
}

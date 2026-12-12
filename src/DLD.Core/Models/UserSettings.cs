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
    FollowWindows = 2
}

public sealed record UserSettings
{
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
    public List<string> MutedDiskIds { get; init; } = [];
    public Dictionary<string, double> DiskRatedTbwOverrides { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

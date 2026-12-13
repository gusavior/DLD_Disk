using System.Windows;
using System.Windows.Media;
using DLD.Core.Models;
using DLD.Widget.Services;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;
using WpfPoint = System.Windows.Point;

namespace DLD.Widget.Themes;

public sealed record ThemePaletteSpec(
    bool IsLight,
    string CardBg,
    string CardSurface,
    string CardBorder,
    string WindowBg,
    string TextPrimary,
    string TextSecondary,
    string Divider,
    string HoverBg,
    string Accent,
    string AccentText,
    string? NeonBorderStart = null,
    string? NeonBorderEnd = null,
    string? ShadowColor = null,
    double ShadowOpacity = 0.35,
    double ShadowBlur = 14.0,
    double ShadowDepth = 2.0,
    double WidgetBorderWidth = 1.0);

public static class ThemePaletteFactory
{
    public static AppThemeMode ResolveEffectiveMode(AppThemeMode mode) =>
        mode == AppThemeMode.FollowWindows
            ? (SettingsService.IsWindowsDarkThemeEnabled() ? AppThemeMode.Dark : AppThemeMode.Light)
            : mode;

    public static ThemePaletteSpec GetSpec(AppThemeMode mode) => ResolveEffectiveMode(mode) switch
    {
        AppThemeMode.Light => new(
            IsLight: true,
            CardBg: "#F8FAFC", CardSurface: "#FFFFFF", CardBorder: "#CBD5E1", WindowBg: "#F1F5F9",
            TextPrimary: "#0F172A", TextSecondary: "#475569", Divider: "#E2E8F0", HoverBg: "#E2E8F0",
            Accent: "#059669", AccentText: "#FFFFFF"),

        AppThemeMode.CarbonRed => new(
            IsLight: false,
            CardBg: "#121215", CardSurface: "#1B1B20", CardBorder: "#4A2229", WindowBg: "#0B0B0D",
            TextPrimary: "#F4F4F5", TextSecondary: "#A1A1AA", Divider: "#27272C", HoverBg: "#27181C",
            Accent: "#EF4444", AccentText: "#FFFFFF"),

        AppThemeMode.GraphiteAmber => new(
            IsLight: false,
            CardBg: "#181A1F", CardSurface: "#22252C", CardBorder: "#4A3A21", WindowBg: "#111317",
            TextPrimary: "#F3F4F6", TextSecondary: "#A1A7B3", Divider: "#2D313A", HoverBg: "#2E271C",
            Accent: "#F59E0B", AccentText: "#1A1204"),

        AppThemeMode.CrimsonDark => new(
            IsLight: false,
            CardBg: "#1B0D11", CardSurface: "#271319", CardBorder: "#592230", WindowBg: "#12070A",
            TextPrimary: "#FFF1F2", TextSecondary: "#F2A2B0", Divider: "#3D1823", HoverBg: "#3A1822",
            Accent: "#F43F5E", AccentText: "#FFFFFF"),

        AppThemeMode.ForestDark => new(
            IsLight: false,
            CardBg: "#0A1A14", CardSurface: "#11271F", CardBorder: "#1F4B3B", WindowBg: "#06110D",
            TextPrimary: "#ECFDF5", TextSecondary: "#86D9AF", Divider: "#17362A", HoverBg: "#183B2E",
            Accent: "#22C55E", AccentText: "#052411"),

        AppThemeMode.CalmBlueLight => new(
            IsLight: true,
            CardBg: "#EFF6FF", CardSurface: "#FFFFFF", CardBorder: "#BFDBFE", WindowBg: "#E2EEFF",
            TextPrimary: "#0F294A", TextSecondary: "#47668B", Divider: "#DBEAFE", HoverBg: "#DBEAFE",
            Accent: "#2563EB", AccentText: "#FFFFFF"),

        AppThemeMode.CalmGreenLight => new(
            IsLight: true,
            CardBg: "#ECFDF5", CardSurface: "#FFFFFF", CardBorder: "#A7F3D0", WindowBg: "#DCFCE7",
            TextPrimary: "#064E3B", TextSecondary: "#3B6E5C", Divider: "#D1FAE5", HoverBg: "#D1FAE5",
            Accent: "#059669", AccentText: "#FFFFFF"),

        AppThemeMode.GamerPinkDark => new(
            IsLight: false,
            CardBg: "#1A0E1D", CardSurface: "#26152B", CardBorder: "#592452", WindowBg: "#120814",
            TextPrimary: "#FDF2F8", TextSecondary: "#F3A8D1", Divider: "#3C1B3C", HoverBg: "#3D1B3B",
            Accent: "#EC4899", AccentText: "#FFFFFF"),

        AppThemeMode.WhitePinkLight => new(
            IsLight: true,
            CardBg: "#FFF5F9", CardSurface: "#FFFFFF", CardBorder: "#FBCFE8", WindowBg: "#FCE7F3",
            TextPrimary: "#4A1030", TextSecondary: "#834466", Divider: "#FCE7F3", HoverBg: "#FCE7F3",
            Accent: "#DB2777", AccentText: "#FFFFFF"),

        AppThemeMode.BlackGreen => new(
            IsLight: false,
            CardBg: "#060907", CardSurface: "#0D1510", CardBorder: "#1A3D29", WindowBg: "#030504",
            TextPrimary: "#ECFFF4", TextSecondary: "#74B891", Divider: "#14291D", HoverBg: "#132B1E",
            Accent: "#00E676", AccentText: "#031D0F"),

        AppThemeMode.ViceCityNeon => new(
            IsLight: false,
            CardBg: "#120A24", CardSurface: "#1C1136", CardBorder: "#4C2B78", WindowBg: "#0B0618",
            TextPrimary: "#F8F0FF", TextSecondary: "#B8A2DC", Divider: "#2E1C54", HoverBg: "#2B1952",
            Accent: "#22D3EE", AccentText: "#091326",
            NeonBorderStart: "#00E5FF",
            NeonBorderEnd: "#FF3EA5",
            ShadowColor: "#38BDF8",
            ShadowOpacity: 0.22,
            ShadowBlur: 11.0,
            ShadowDepth: 0.0,
            WidgetBorderWidth: 1.5),

        _ => new(
            IsLight: false,
            CardBg: "#0F172A", CardSurface: "#162033", CardBorder: "#263348", WindowBg: "#0B1220",
            TextPrimary: "#F1F5F9", TextSecondary: "#94A3B8", Divider: "#1E293B", HoverBg: "#1E293B",
            Accent: "#34D399", AccentText: "#06281E")
    };

    public static ResourceDictionary CreatePaletteDictionary(AppThemeMode mode)
    {
        var spec = GetSpec(mode);
        var dict = new ResourceDictionary();

        dict["CardBgBrush"] = BrushOf(spec.CardBg);
        dict["CardSurfaceBrush"] = BrushOf(spec.CardSurface);
        dict["CardBorderBrush"] = BrushOf(spec.CardBorder);
        dict["WindowBgBrush"] = BrushOf(spec.WindowBg);
        dict["TextPrimaryBrush"] = BrushOf(spec.TextPrimary);
        dict["TextSecondaryBrush"] = BrushOf(spec.TextSecondary);
        dict["DividerBrush"] = BrushOf(spec.Divider);
        dict["HoverBgBrush"] = BrushOf(spec.HoverBg);
        dict["AccentBrush"] = BrushOf(spec.Accent);
        dict["AccentTextBrush"] = BrushOf(spec.AccentText);

        // Semantic health/alert brushes tailored for dark vs light readability
        if (spec.IsLight)
        {
            dict["AlertBgWarningBrush"] = BrushOf("#FEF3C7");
            dict["AlertBgCriticalBrush"] = BrushOf("#FEE2E2");
            dict["StatusGoodBrush"] = BrushOf("#059669");
            dict["StatusWarnBrush"] = BrushOf("#D97706");
            dict["StatusCritBrush"] = BrushOf("#DC2626");
            dict["StatusUnknownBrush"] = BrushOf("#64748B");
        }
        else
        {
            dict["AlertBgWarningBrush"] = BrushOf("#2D2310");
            dict["AlertBgCriticalBrush"] = BrushOf("#36141C");
            dict["StatusGoodBrush"] = BrushOf("#34D399");
            dict["StatusWarnBrush"] = BrushOf("#FBBF24");
            dict["StatusCritBrush"] = BrushOf("#F87171");
            dict["StatusUnknownBrush"] = BrushOf("#9CA3AF");
        }

        // Widget outer border (supports subtle gradient neon border for Vice City Neon)
        WpfBrush widgetBorder;
        if (!string.IsNullOrWhiteSpace(spec.NeonBorderStart) && !string.IsNullOrWhiteSpace(spec.NeonBorderEnd))
        {
            var grad = new LinearGradientBrush(
                ColorOf(spec.NeonBorderStart),
                ColorOf(spec.NeonBorderEnd),
                new WpfPoint(0, 0),
                new WpfPoint(1, 1));
            grad.Freeze();
            widgetBorder = grad;
        }
        else
        {
            widgetBorder = BrushOf(spec.CardBorder);
        }

        dict["WidgetCardBorderBrush"] = widgetBorder;
        dict["WidgetCardBorderThickness"] = new Thickness(spec.WidgetBorderWidth);
        dict["WidgetShadowColor"] = ColorOf(spec.ShadowColor ?? "#000000");
        dict["WidgetShadowOpacity"] = spec.ShadowOpacity;
        dict["WidgetShadowBlur"] = spec.ShadowBlur;
        dict["WidgetShadowDepth"] = spec.ShadowDepth;

        return dict;
    }

    private static WpfColor ColorOf(string hex) => (WpfColor)WpfColorConverter.ConvertFromString(hex);

    private static SolidColorBrush BrushOf(string hex)
    {
        var b = new SolidColorBrush(ColorOf(hex));
        b.Freeze();
        return b;
    }
}

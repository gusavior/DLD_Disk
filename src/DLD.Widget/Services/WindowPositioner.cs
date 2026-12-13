using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DLD.Core.Models;
using FormsScreen = System.Windows.Forms.Screen;

namespace DLD.Widget.Services;

public static class WindowPositioner
{
    private const int MarginPx = 16;
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;
    private const int WsExNoActivate = 0x08000000;

    private static readonly IntPtr HwndBottom = new(1);
    private static readonly IntPtr HwndTop = IntPtr.Zero;
    private static readonly IntPtr HwndTopMost = new(-1);
    private static readonly IntPtr HwndNoTopMost = new(-2);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;

    private const uint EventSystemForeground = 0x0003;
    private const uint WineventOutOfContext = 0x0000;

    private const uint MonitorDefaultToNearest = 2;
    private const int MdtEffectiveDpi = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    public delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    public static IReadOnlyList<MonitorOption> GetAvailableMonitors()
    {
        var screens = FormsScreen.AllScreens;
        var list = new List<MonitorOption>(screens.Length);
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            string label = s.Primary
                ? $"Monitor {i + 1} (Principal — {s.Bounds.Width}×{s.Bounds.Height})"
                : $"Monitor {i + 1} ({s.Bounds.Width}×{s.Bounds.Height})";
            list.Add(new MonitorOption(s.DeviceName, label));
        }
        return list;
    }

    public static void ApplyPosition(Window window, UserSettings settings)
    {
        var screens = FormsScreen.AllScreens;
        if (screens.Length == 0)
        {
            return;
        }

        var screen = screens.FirstOrDefault(s =>
            string.Equals(s.DeviceName, settings.MonitorDeviceName, StringComparison.OrdinalIgnoreCase))
            ?? FormsScreen.PrimaryScreen
            ?? screens[0];

        (double scaleX, double scaleY) = GetMonitorDpiScale(screen, window);

        double workLeft = screen.WorkingArea.Left / scaleX;
        double workTop = screen.WorkingArea.Top / scaleY;
        double workWidth = screen.WorkingArea.Width / scaleX;
        double workHeight = screen.WorkingArea.Height / scaleY;

        double w = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        if (double.IsNaN(w) || w <= 0) w = 304;
        double h = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        if (double.IsNaN(h) || h <= 0) h = 220;

        double left;
        double top;

        if (settings.PositionPreset == WidgetPositionPreset.Custom &&
            settings.CustomLeft.HasValue &&
            settings.CustomTop.HasValue)
        {
            left = settings.CustomLeft.Value;
            top = settings.CustomTop.Value;

            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;
            if (left + 40 < vLeft || left > vRight - 40 || top + 40 < vTop || top > vBottom - 40)
            {
                left = workLeft + workWidth - w - MarginPx;
                top = workTop + MarginPx;
            }
        }
        else
        {
            (left, top) = settings.PositionPreset switch
            {
                WidgetPositionPreset.TopLeft => (workLeft + MarginPx, workTop + MarginPx),
                WidgetPositionPreset.BottomLeft => (workLeft + MarginPx, workTop + workHeight - h - MarginPx),
                WidgetPositionPreset.BottomRight => (workLeft + workWidth - w - MarginPx, workTop + workHeight - h - MarginPx),
                _ => (workLeft + workWidth - w - MarginPx, workTop + MarginPx)
            };
        }

        window.Left = left;
        window.Top = top;
    }

    public static void ApplyLayerAndClickThrough(Window window, WidgetLayerMode layerMode, bool clickThrough, bool bringVisibleNow = false)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        int exStyle = GetWindowLong(hwnd, GwlExStyle);
        exStyle |= WsExToolWindow | WsExNoActivate;
        if (clickThrough)
        {
            exStyle |= WsExTransparent;
        }
        else
        {
            exStyle &= ~WsExTransparent;
        }
        SetWindowLong(hwnd, GwlExStyle, exStyle);

        if (layerMode == WidgetLayerMode.AlwaysOnTop)
        {
            window.Topmost = true;
            SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
        }
        else
        {
            window.Topmost = false;
            if (bringVisibleNow)
            {
                // Ensure the widget surfaces above Progman/WorkerW (Win11 24H2/25H2 raised desktop)
                // without staying Topmost over normal apps once the user switches windows.
                BringAboveDesktop(window);
            }
            else
            {
                SetWindowPos(hwnd, HwndNoTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            }
        }
    }

    public static void BringAboveDesktop(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        // Briefly assert TopMost then NoTopMost with SWP_NOACTIVATE so the widget sits cleanly
        // above Progman/WorkerW after Win+D (Show Desktop) without stealing focus or covering future windows.
        SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
        SetWindowPos(hwnd, HwndNoTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    public static void SendToBottom(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SetWindowPos(hwnd, HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
    }

    public static IDisposable WatchDesktopShowEvents(Action onDesktopActivated)
    {
        WinEventDelegate callback = (_, _, hwnd, _, _, _, _) =>
        {
            if (hwnd == IntPtr.Zero) return;
            var sb = new StringBuilder(64);
            if (GetClassName(hwnd, sb, sb.Capacity) > 0)
            {
                string cls = sb.ToString();
                if (cls.Equals("Progman", StringComparison.OrdinalIgnoreCase) ||
                    cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase))
                {
                    onDesktopActivated();
                }
            }
        };

        IntPtr hook = SetWinEventHook(
            EventSystemForeground,
            EventSystemForeground,
            IntPtr.Zero,
            callback,
            0,
            0,
            WineventOutOfContext);

        return new WinEventHookHandle(hook, callback);
    }

    private sealed class WinEventHookHandle : IDisposable
    {
        private IntPtr _hook;
        // Keep delegate rooted for GC lifetime of the unmanaged hook
        private WinEventDelegate? _pinnedCallback;

        public WinEventHookHandle(IntPtr hook, WinEventDelegate callback)
        {
            _hook = hook;
            _pinnedCallback = callback;
        }

        public void Dispose()
        {
            if (_hook != IntPtr.Zero)
            {
                UnhookWinEvent(_hook);
                _hook = IntPtr.Zero;
            }
            _pinnedCallback = null;
        }
    }

    private static (double ScaleX, double ScaleY) GetMonitorDpiScale(FormsScreen screen, Window fallbackWindow)
    {
        try
        {
            var center = new NativePoint
            {
                X = screen.WorkingArea.Left + (screen.WorkingArea.Width / 2),
                Y = screen.WorkingArea.Top + (screen.WorkingArea.Height / 2)
            };
            IntPtr hMonitor = MonitorFromPoint(center, MonitorDefaultToNearest);
            if (hMonitor != IntPtr.Zero && GetDpiForMonitor(hMonitor, MdtEffectiveDpi, out uint dpiX, out uint dpiY) == 0 && dpiX > 0 && dpiY > 0)
            {
                return (dpiX / 96.0, dpiY / 96.0);
            }
        }
        catch
        {
            // Fallback to WPF window DPI
        }

        var dpi = VisualTreeHelper.GetDpi(fallbackWindow);
        return (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0, dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);
    }
}

public sealed record MonitorOption(string DeviceName, string Label)
{
    public override string ToString() => Label;
}

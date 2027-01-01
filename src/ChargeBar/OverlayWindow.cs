using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ChargeBar.Core;
using ChargeBar.Windows;

namespace ChargeBar;

public sealed class OverlayWindow : Window
{
    private const double DragThreshold = 5;
    private readonly Border _chrome;
    private readonly TextBlock _grip;
    private readonly StackPanel _row;
    private readonly DispatcherTimer _placeTimer;
    private IReadOnlyList<KnownDevice> _devices = Array.Empty<KnownDevice>();
    private bool _pressed;
    private bool _dragging;
    private PixelPoint _pressScreen;
    private PixelPoint _pressWindow;
    private bool _layerHidden;
    private bool _placed;
    private int _placedX;
    private int _placedY;
    private int _placedW;
    private int _placedH;
    private bool _placedTopmost;
    private bool _toolStyleApplied;
    private bool _toolStyleTopmost;
    private readonly DispatcherTimer _topmostRetry;
    private NativeMethods.WinEventDelegate? _foregroundProc;
    private IntPtr _foregroundHook;

    public event Action? OpenSettingsRequested;
    public event Action? HiddenChanged;

    public OverlayWindow()
    {
        Title = "ChargeBar";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Focusable = false;

        _grip = new TextBlock
        {
            Text = "⋮⋮",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };
        ToolTip.SetTip(_grip, "Зажмите и перетащите ChargeBar");

        _row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };

        var body = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center
        };
        body.Children.Add(_grip);
        body.Children.Add(_row);

        _chrome = new Border
        {
            Child = body,
            Padding = new Thickness(8, 4),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        ToolTip.SetTip(_chrome, "Нажмите, чтобы открыть настройки. Зажмите и перетащите, чтобы передвинуть.");
        _chrome.PointerPressed += OnPressed;
        _chrome.PointerMoved += OnMoved;
        _chrome.PointerReleased += OnReleased;
        _chrome.PointerCaptureLost += (_, _) => EndPress(save: _dragging, openSettings: false);
        Content = _chrome;

        ApplyChrome(Program.Settings);
        Render(Array.Empty<KnownDevice>(), Program.Settings);

        _placeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _placeTimer.Tick += (_, _) => RefreshLayer();
        _topmostRetry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _topmostRetry.Tick += (_, _) =>
        {
            _topmostRetry.Stop();
            KeepTopmost();
        };
        Opened += (_, _) =>
        {
            ApplyToolWindow();
            RefreshLayer();
            StartForegroundWatch();
            _placeTimer.Start();
        };
        Closed += (_, _) =>
        {
            _placeTimer.Stop();
            _topmostRetry.Stop();
            StopForegroundWatch();
        };
        Deactivated += (_, _) => RestoreTopmostSoon();
        Screens.Changed += (_, _) =>
        {
            if (!_dragging)
                Place();
        };
    }

    public bool UserHidden => Program.Settings.OverlayHidden;

    public void ApplyChrome(AppSettings settings)
    {
        var theme = settings.Theme;
        _chrome.Background = ColorUtil.Brush(theme.Background, "#E6121418");
        _chrome.Opacity = Math.Clamp(theme.Opacity, 0.25, 1);
        _chrome.CornerRadius = new CornerRadius(theme.CornerRadius);
        _chrome.BorderBrush = ColorUtil.Brush(theme.Border, "#33FFFFFF");
        _chrome.BorderThickness = theme.ShowBorder ? new Thickness(1) : new Thickness(0);
        _chrome.Padding = settings.Compact ? new Thickness(8, 2) : new Thickness(8, 4);
        _grip.Foreground = ColorUtil.Brush(theme.Muted, "#9AA3AD");
        Render(_devices, settings);
        RefreshLayer();
    }

    public void Render(IReadOnlyList<KnownDevice> devices, AppSettings settings)
    {
        _devices = devices;
        _row.Children.Clear();
        var theme = settings.Theme;
        var scale = Math.Clamp(theme.Scale, 0.7, 2.0);
        var font = Math.Clamp(theme.FontSize, 9, 22) * scale;
        var fg = ColorUtil.Brush(theme.Foreground, "#F4F6F8");
        var muted = ColorUtil.Brush(theme.Muted, "#9AA3AD");

        var visible = devices.Where(d => settings.KeepOfflineDevices || d.State != LinkState.Offline).ToList();
        if (visible.Count == 0)
        {
            _row.Children.Add(new TextBlock
            {
                Text = "нет устройств",
                Foreground = muted,
                FontSize = font,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        foreach (var device in visible)
        {
            _row.Children.Add(BuildChip(device, settings, fg, muted, font, scale));
        }

        Width = double.NaN;
        Height = double.NaN;
        if (!_dragging)
            RefreshLayer();
    }

    public void ToggleUserHidden()
    {
        SetUserHidden(!Program.Settings.OverlayHidden);
    }

    public void SetUserHidden(bool hidden)
    {
        if (Program.Settings.OverlayHidden == hidden)
        {
            RefreshLayer();
            return;
        }

        Program.Settings.OverlayHidden = hidden;
        RefreshLayer();
        if (!hidden && !IsVisible)
            Show();
        HiddenChanged?.Invoke();
    }

    private Control BuildChip(KnownDevice device, AppSettings settings, IBrush fg, IBrush muted, double font, double scale)
    {
        var theme = settings.Theme;
        var offline = device.State == LinkState.Offline;
        var color = BatteryBrush(device, settings);
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = offline ? 0.45 : 1
        };

        if (settings.ShowIcons)
            panel.Children.Add(IconFactory.Create(device, offline ? muted : color, 16 * scale));

        if (settings.ShowNames)
        {
            panel.Children.Add(new TextBlock
            {
                Text = device.DisplayName,
                Foreground = fg,
                FontSize = font,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 120,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        if (settings.ShowBatteryBar)
        {
            var trackTint = ColorUtil.Parse(theme.Foreground, Color.Parse("#F4F6F8"));
            var track = new Border
            {
                Width = 28 * scale,
                Height = 6 * scale,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(60, trackTint.R, trackTint.G, trackTint.B)),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Border
                {
                    Width = 28 * scale * Math.Clamp((device.Percent ?? 0) / 100.0, 0, 1),
                    Height = 6 * scale,
                    CornerRadius = new CornerRadius(3),
                    Background = color,
                    HorizontalAlignment = HorizontalAlignment.Left
                }
            };
            panel.Children.Add(track);
        }

        if (settings.ShowPercent)
        {
            var text = device.Percent is int p ? $"{p}%" : "—";
            if (offline && device.Percent is int last)
                text = $"{last}%";
            if (settings.ShowCharging && device.Charging == true)
                text += " +";
            panel.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = offline ? muted : color,
                FontSize = font,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        ToolTip.SetTip(panel, BuildTip(device));
        return panel;
    }

    private static string BuildTip(KnownDevice device)
    {
        var state = device.State switch
        {
            LinkState.Online => "в сети",
            LinkState.Sleeping => "ожидание",
            _ => "отключено"
        };
        var charge = device.Percent is int p ? $"{p}%" : "заряд неизвестен";
        var charging = device.Charging == true ? ", зарядка" : "";
        return $"{device.DisplayName}\n{charge}{charging}\n{device.Transport} · {state}";
    }

    private static IBrush BatteryBrush(KnownDevice device, AppSettings settings)
    {
        var theme = settings.Theme;
        if (device.Charging == true)
            return ColorUtil.Brush(theme.Charging, "#6CB6FF");
        if (device.Percent is not int p)
            return ColorUtil.Brush(theme.Muted, "#9AA3AD");
        if (p <= settings.LowThreshold)
            return ColorUtil.Brush(theme.Low, "#FF6B6B");
        if (p <= settings.MidThreshold)
            return ColorUtil.Brush(theme.Mid, "#F0C14A");
        return ColorUtil.Brush(theme.High, "#7CDBB0");
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed)
        {
            OpenSettingsRequested?.Invoke();
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
            return;

        _pressed = true;
        _dragging = false;
        _pressWindow = Position;
        _pressScreen = this.PointToScreen(e.GetPosition(this));
        e.Pointer.Capture(_chrome);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_pressed)
            return;

        var screen = this.PointToScreen(e.GetPosition(this));
        var dx = screen.X - _pressScreen.X;
        var dy = screen.Y - _pressScreen.Y;
        if (!_dragging && Math.Abs(dx) < DragThreshold && Math.Abs(dy) < DragThreshold)
            return;

        _dragging = true;
        var next = OverlayLayout.ClampToVisible(
            _pressWindow.X + dx,
            _pressWindow.Y + dy,
            OverlayWidth(),
            OverlayHeight(),
            VisibleScreens());
        Position = new PixelPoint(next.X, next.Y);
        _chrome.Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed)
            return;
        var dragged = _dragging;
        EndPress(save: dragged, openSettings: !dragged && e.InitialPressMouseButton == MouseButton.Left);
        e.Pointer.Capture(null);
    }

    private void EndPress(bool save, bool openSettings)
    {
        if (!_pressed && !_dragging)
            return;

        var dragged = _dragging;
        _pressed = false;
        _dragging = false;
        _chrome.Cursor = new Cursor(StandardCursorType.Hand);

        if (save && dragged)
        {
            OverlayLayout.RememberCustomPosition(Program.Settings, Position.X, Position.Y);
            HiddenChanged?.Invoke();
        }
        else if (openSettings)
        {
            OpenSettingsRequested?.Invoke();
        }
    }

    private void ApplyToolWindow()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
            return;
        var keep = KeepAboveOtherWindows();
        var ex = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        var hasTool = (ex & NativeMethods.WS_EX_TOOLWINDOW) != 0;
        var hasNoActivate = (ex & NativeMethods.WS_EX_NOACTIVATE) != 0;
        var hasTopmost = (ex & NativeMethods.WS_EX_TOPMOST) != 0;
        if (_toolStyleApplied && _toolStyleTopmost == keep && hasTool && hasNoActivate && hasTopmost == keep)
            return;
        ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        if (keep)
            ex |= NativeMethods.WS_EX_TOPMOST;
        else
            ex &= ~NativeMethods.WS_EX_TOPMOST;
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
        _toolStyleApplied = true;
        _toolStyleTopmost = keep;
    }

    private bool KeepAboveOtherWindows()
    {
        if (Program.Settings.StayOnTop)
            return true;
        return OverlapsTaskbar();
    }

    private void ApplyStayOnTop()
    {
        var keep = KeepAboveOtherWindows();
        if (Topmost != keep)
            Topmost = keep;
        ApplyToolWindow();
    }

    public void RefreshLayer()
    {
        if (_dragging)
            return;

        var settings = Program.Settings;
        var covers = FullscreenProbe.ForegroundCoversItsMonitor(out var chargeBarForeground);
        var hide = OverlayLayout.ShouldHideForFullscreen(
            settings.StayOnTop,
            settings.OverlayHidden,
            chargeBarForeground,
            covers);

        if (hide)
        {
            if (!_layerHidden && IsVisible)
                Hide();
            _layerHidden = true;
            _placed = false;
            _toolStyleApplied = false;
            return;
        }

        if (_layerHidden || !IsVisible)
            Show();
        _layerHidden = false;
        ApplyStayOnTop();
        Place();
        KeepTopmost();
    }

    private void RestoreTopmostSoon()
    {
        KeepTopmost();
        if (!OperatingSystem.IsWindows() || !IsVisible || _dragging || !KeepAboveOtherWindows())
            return;
        _topmostRetry.Stop();
        _topmostRetry.Start();
    }

    private void KeepTopmost()
    {
        if (!OperatingSystem.IsWindows() || !IsVisible || _dragging)
            return;
        if (!KeepAboveOtherWindows())
            return;

        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
            return;

        ApplyToolWindow();
        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    private void StartForegroundWatch()
    {
        if (!OperatingSystem.IsWindows() || _foregroundHook != IntPtr.Zero)
            return;

        _foregroundProc = OnForegroundChanged;
        _foregroundHook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _foregroundProc,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT);
    }

    private void StopForegroundWatch()
    {
        if (_foregroundHook == IntPtr.Zero)
            return;
        NativeMethods.UnhookWinEvent(_foregroundHook);
        _foregroundHook = IntPtr.Zero;
        _foregroundProc = null;
    }

    private void OnForegroundChanged(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (idObject != NativeMethods.OBJID_WINDOW)
            return;
        Dispatcher.UIThread.Post(RestoreTopmostSoon, DispatcherPriority.Send);
    }

    public void Place()
    {
        if (_dragging || !IsVisible)
            return;

        var settings = Program.Settings;
        var width = OverlayWidth();
        var height = OverlayHeight();

        ScreenRect taskbar;
        if (OperatingSystem.IsWindows() && TryGetWindowsTaskbar(out taskbar))
        {
            // real taskbar
        }
        else
        {
            var screen = Screens.Primary?.Bounds ?? ScreenMetrics.Primary();
            if (!OperatingSystem.IsWindows())
                screen = ScreenMetrics.Primary();
            taskbar = new ScreenRect(screen.X, screen.Y + screen.Height - 48, screen.Width, 48);
        }

        if (!settings.UseCustomPosition && height > taskbar.Height && taskbar.Height >= 24)
            height = taskbar.Height;
        if (!settings.UseCustomPosition)
            MaxHeight = taskbar.Height;
        else
            MaxHeight = double.PositiveInfinity;

        var placed = OverlayLayout.Place(settings, taskbar, width, height, VisibleScreens());
        if (settings.UseCustomPosition && (placed.X != settings.CustomX || placed.Y != settings.CustomY))
        {
            settings.CustomX = placed.X;
            settings.CustomY = placed.Y;
        }

        var topmost = KeepAboveOtherWindows();
        var unchanged = _placed
                        && _placedX == placed.X
                        && _placedY == placed.Y
                        && _placedW == width
                        && _placedH == height
                        && _placedTopmost == topmost
                        && Position.X == placed.X
                        && Position.Y == placed.Y;
        if (unchanged)
            return;

        Position = new PixelPoint(placed.X, placed.Y);

        if (OperatingSystem.IsWindows())
        {
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle != IntPtr.Zero)
            {
                var insertAfter = topmost ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST;
                NativeMethods.SetWindowPos(handle, insertAfter, placed.X, placed.Y, width, height,
                    NativeMethods.SWP_NOACTIVATE);
            }
        }

        _placed = true;
        _placedX = placed.X;
        _placedY = placed.Y;
        _placedW = width;
        _placedH = height;
        _placedTopmost = topmost;
    }

    private bool OverlapsTaskbar()
    {
        ScreenRect taskbar;
        if (OperatingSystem.IsWindows() && TryGetWindowsTaskbar(out taskbar))
        {
        }
        else
        {
            var screen = Screens.Primary?.Bounds ?? ScreenMetrics.Primary();
            if (!OperatingSystem.IsWindows())
                screen = ScreenMetrics.Primary();
            taskbar = new ScreenRect(screen.X, screen.Y + screen.Height - 48, screen.Width, 48);
        }

        var overlay = new ScreenRect(Position.X, Position.Y, OverlayWidth(), OverlayHeight());
        var left = Math.Max(overlay.X, taskbar.X);
        var top = Math.Max(overlay.Y, taskbar.Y);
        var right = Math.Min(overlay.Right, taskbar.Right);
        var bottom = Math.Min(overlay.Bottom, taskbar.Bottom);
        return right > left && bottom > top;
    }

    private int OverlayWidth() =>
        Math.Max(48, (int)Math.Ceiling(Bounds.Width > 1 ? Bounds.Width : DesiredSize.Width));

    private int OverlayHeight() =>
        Math.Max(24, (int)Math.Ceiling(Bounds.Height > 1 ? Bounds.Height : DesiredSize.Height));

    private List<ScreenRect> VisibleScreens()
    {
        var list = new List<ScreenRect>();
        foreach (var screen in Screens.All)
        {
            var bounds = screen.Bounds;
            if (bounds.Width > 0 && bounds.Height > 0)
                list.Add(new ScreenRect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
        }

        if (list.Count == 0)
        {
            var fallback = !OperatingSystem.IsWindows()
                ? ScreenMetrics.Primary()
                : Screens.Primary?.Bounds ?? new PixelRect(0, 0, 1280, 720);
            list.Add(new ScreenRect(fallback.X, fallback.Y, fallback.Width, fallback.Height));
        }

        return list;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool TryGetWindowsTaskbar(out ScreenRect rect)
    {
        rect = default;
        var hwnd = NativeMethods.FindWindow("Shell_TrayWnd", null);
        if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var r))
            return false;
        rect = new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        return rect.Width > 0 && rect.Height > 0;
    }
}

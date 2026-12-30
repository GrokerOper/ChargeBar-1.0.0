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
    private readonly Border _chrome;
    private readonly StackPanel _row;
    private readonly DispatcherTimer _placeTimer;
    private IReadOnlyList<KnownDevice> _devices = Array.Empty<KnownDevice>();

    public event Action? OpenSettingsRequested;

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

        _row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };

        _chrome = new Border
        {
            Child = _row,
            Padding = new Thickness(8, 4),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _chrome.PointerPressed += OnPressed;
        Content = _chrome;

        ApplyChrome(Program.Settings);
        Render(Array.Empty<KnownDevice>(), Program.Settings);

        _placeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _placeTimer.Tick += (_, _) => Place();
        Opened += (_, _) =>
        {
            ApplyToolWindow();
            Place();
            _placeTimer.Start();
        };
        Closed += (_, _) => _placeTimer.Stop();
    }

    public void ApplyChrome(AppSettings settings)
    {
        var theme = settings.Theme;
        _chrome.Background = ColorUtil.Brush(theme.Background, "#E6121418");
        _chrome.Opacity = Math.Clamp(theme.Opacity, 0.25, 1);
        _chrome.CornerRadius = new CornerRadius(theme.CornerRadius);
        _chrome.BorderBrush = ColorUtil.Brush(theme.Border, "#33FFFFFF");
        _chrome.BorderThickness = theme.ShowBorder ? new Thickness(1) : new Thickness(0);
        _chrome.Padding = settings.Compact ? new Thickness(8, 2) : new Thickness(8, 4);
        Render(_devices, settings);
        Place();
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
        Place();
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
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed || e.ClickCount >= 1)
            OpenSettingsRequested?.Invoke();
    }

    private void ApplyToolWindow()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
            return;
        var ex = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TOPMOST;
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
    }

    public void Place()
    {
        var settings = Program.Settings;
        var width = Math.Max(48, (int)Math.Ceiling(Bounds.Width > 1 ? Bounds.Width : DesiredSize.Width));
        var height = Math.Max(24, (int)Math.Ceiling(Bounds.Height > 1 ? Bounds.Height : DesiredSize.Height));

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

        if (height > taskbar.Height && taskbar.Height >= 24)
            height = taskbar.Height;
        MaxHeight = taskbar.Height;

        var placed = TaskbarPlacement.PlaceAfterWeather(
            taskbar, width, height, settings.WeatherReservePx, settings.OffsetX, settings.OffsetY);

        Position = new PixelPoint(placed.X, placed.Y);

        if (OperatingSystem.IsWindows())
        {
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle != IntPtr.Zero)
            {
                NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST, placed.X, placed.Y, width, height,
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }
        }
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

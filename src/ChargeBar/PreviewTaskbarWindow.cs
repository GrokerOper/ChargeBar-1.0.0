using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ChargeBar;

public sealed class PreviewTaskbarWindow : Window
{
    public PreviewTaskbarWindow()
    {
        Title = "ChargeBar preview taskbar";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        Background = new SolidColorBrush(Color.Parse("#FF1C1C1C"));
        Height = 48;

        var weather = new Border
        {
            Width = 168,
            Margin = new Thickness(10, 8, 0, 8),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.Parse("#FF2A2A2A")),
            Child = new TextBlock
            {
                Text = "18°  Погода",
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontSize = 12
            }
        };

        var hint = new TextBlock
        {
            Text = "предпросмотр панели задач  ·  ChargeBar ставится сразу после погоды",
            Foreground = new SolidColorBrush(Color.Parse("#FF9AA3AD")),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 18, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            FontSize = 12
        };

        var root = new Grid();
        root.Children.Add(weather);
        root.Children.Add(hint);
        Content = root;

        Opened += (_, _) => Place();
    }

    private void Place()
    {
        var screen = ScreenMetrics.Primary();
        Width = screen.Width;
        Position = new PixelPoint(screen.X, screen.Y + screen.Height - 48);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ChargeBar.Core;

namespace ChargeBar;

public sealed class SettingsWindow : Window
{
    private StackPanel _devicePanel = new() { Spacing = 10 };
    private readonly Dictionary<string, TextBlock> _statusLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly ScrollViewer _scroll;
    private IReadOnlyList<KnownDevice> _devices = Array.Empty<KnownDevice>();
    private string _deviceSignature = "";

    public event Action? SettingsChanged;

    public SettingsWindow()
    {
        Title = "ChargeBar — настройки";
        Width = 520;
        Height = 720;
        MinWidth = 420;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.Parse("#FF121418"));

        var root = new DockPanel { Margin = new Thickness(16) };
        var header = new TextBlock
        {
            Text = "Заряд беспроводных устройств",
            FontSize = 20,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 12)
        };
        DockPanel.SetDock(header, Dock.Top);

        _scroll = new ScrollViewer { Content = BuildForm() };
        root.Children.Add(header);
        root.Children.Add(_scroll);
        Content = root;
        RenderDevices(Array.Empty<KnownDevice>());
    }

    public void RenderDevices(IReadOnlyList<KnownDevice> devices)
    {
        _devices = devices;
        var signature = string.Join("|", devices.OrderBy(d => d.Order).Select(d =>
            $"{d.Id}:{d.Order}:{d.Hidden}:{d.Icon}:{d.CustomIconPath}:{d.Kind}"));
        if (signature == _deviceSignature && _statusLabels.Count > 0)
        {
            foreach (var device in devices)
            {
                if (_statusLabels.TryGetValue(device.Id, out var label))
                    label.Text = StatusLine(device);
            }
            return;
        }

        _deviceSignature = signature;
        _statusLabels.Clear();
        _devicePanel.Children.Clear();
        if (devices.Count == 0)
        {
            _devicePanel.Children.Add(Label("Устройства появятся после первого опроса."));
            return;
        }

        foreach (var device in devices.OrderBy(d => d.Order))
            _devicePanel.Children.Add(BuildDeviceCard(device));
    }

    private void RebuildForm()
    {
        var offset = _scroll.Offset;
        _deviceSignature = "";
        _devicePanel = new StackPanel { Spacing = 10 };
        _scroll.Content = BuildForm();
        RenderDevices(_devices);
        _scroll.Offset = offset;
    }

    private Control BuildForm()
    {
        var s = Program.Settings;
        var panel = new StackPanel { Spacing = 12 };

        panel.Children.Add(Section("Панель"));
        panel.Children.Add(Toggle("Показывать имена", s.ShowNames, v => s.ShowNames = v));
        panel.Children.Add(Toggle("Показывать проценты", s.ShowPercent, v => s.ShowPercent = v));
        panel.Children.Add(Toggle("Показывать иконки", s.ShowIcons, v => s.ShowIcons = v));
        panel.Children.Add(Toggle("Полоска заряда", s.ShowBatteryBar, v => s.ShowBatteryBar = v));
        panel.Children.Add(Toggle("Отметка зарядки", s.ShowCharging, v => s.ShowCharging = v));
        panel.Children.Add(Toggle("Держать отключённые устройства", s.KeepOfflineDevices, v => s.KeepOfflineDevices = v));
        panel.Children.Add(Toggle("Запуск вместе с Windows", s.AutoStart, v => s.AutoStart = v));

        panel.Children.Add(Section("Расположение после погоды"));
        panel.Children.Add(SliderRow("Ширина блока погоды", 80, 360, s.WeatherReservePx, v => s.WeatherReservePx = (int)v));
        panel.Children.Add(SliderRow("Сдвиг по горизонтали", -40, 240, s.OffsetX, v => s.OffsetX = (int)v));
        panel.Children.Add(SliderRow("Сдвиг по вертикали", -20, 20, s.OffsetY, v => s.OffsetY = (int)v));
        panel.Children.Add(SliderRow("Интервал опроса, сек", 3, 60, s.PollSeconds, v => s.PollSeconds = (int)v));

        panel.Children.Add(Section("Оформление"));
        var presets = new ComboBox
        {
            ItemsSource = ThemePresets.All.Keys.ToList(),
            SelectedItem = s.Theme.Preset,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        presets.SelectionChanged += (_, _) =>
        {
            if (presets.SelectedItem is string key && ThemePresets.All.TryGetValue(key, out var preset))
            {
                Program.Settings.Theme = ThemePresets.Clone(preset);
                SettingsChanged?.Invoke();
                RebuildForm();
            }
        };
        panel.Children.Add(Labeled("Пресет", presets));
        panel.Children.Add(ColorRow("Фон", s.Theme.Background, v => Program.Settings.Theme.Background = v));
        panel.Children.Add(ColorRow("Текст", s.Theme.Foreground, v => Program.Settings.Theme.Foreground = v));
        panel.Children.Add(ColorRow("Низкий заряд", s.Theme.Low, v => Program.Settings.Theme.Low = v));
        panel.Children.Add(ColorRow("Средний заряд", s.Theme.Mid, v => Program.Settings.Theme.Mid = v));
        panel.Children.Add(ColorRow("Высокий заряд", s.Theme.High, v => Program.Settings.Theme.High = v));
        panel.Children.Add(ColorRow("Зарядка", s.Theme.Charging, v => Program.Settings.Theme.Charging = v));
        panel.Children.Add(SliderRow("Прозрачность, %", 30, 100, Math.Round(s.Theme.Opacity * 100), v => Program.Settings.Theme.Opacity = v / 100));
        panel.Children.Add(SliderRow("Скругление", 0, 20, Math.Round(s.Theme.CornerRadius), v => Program.Settings.Theme.CornerRadius = v));
        panel.Children.Add(SliderRow("Масштаб, %", 70, 180, Math.Round(s.Theme.Scale * 100), v => Program.Settings.Theme.Scale = v / 100));
        panel.Children.Add(SliderRow("Размер шрифта", 9, 20, Math.Round(s.Theme.FontSize), v => Program.Settings.Theme.FontSize = v));
        panel.Children.Add(SliderRow("Порог низкого заряда", 5, 40, s.LowThreshold, v => s.LowThreshold = (int)v));
        panel.Children.Add(Toggle("Рамка", s.Theme.ShowBorder, v => Program.Settings.Theme.ShowBorder = v));

        panel.Children.Add(Section("Устройства"));
        panel.Children.Add(_devicePanel);

        var path = new TextBlock
        {
            Text = "Настройки: " + Program.Store.FilePath,
            Foreground = new SolidColorBrush(Color.Parse("#FF9AA3AD")),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 16)
        };
        panel.Children.Add(path);
        return panel;
    }

    private Control BuildDeviceCard(KnownDevice device)
    {
        var ov = Program.Settings.Devices.TryGetValue(device.Id, out var existing)
            ? existing
            : new DeviceOverride { Order = device.Order, Icon = device.Icon, Nickname = device.Nickname, Hidden = device.Hidden, CustomIconPath = device.CustomIconPath };
        Program.Settings.Devices[device.Id] = ov;

        var box = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#FF1C2128")),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10),
            BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")),
            BorderThickness = new Thickness(1)
        };
        var stack = new StackPanel { Spacing = 6 };
        var status = new TextBlock
        {
            Text = StatusLine(device),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold
        };
        _statusLabels[device.Id] = status;
        stack.Children.Add(status);
        stack.Children.Add(Label(device.Id));

        var nick = new TextBox { Text = ov.Nickname ?? "", Watermark = "Своё имя" };
        nick.TextChanged += (_, _) =>
        {
            var value = string.IsNullOrWhiteSpace(nick.Text) ? null : nick.Text.Trim();
            if (ov.Nickname == value)
                return;
            ov.Nickname = value;
            SettingsChanged?.Invoke();
        };
        stack.Children.Add(nick);

        var icons = new ComboBox
        {
            ItemsSource = new[] { "auto", "headset", "keyboard", "mouse", "gamepad", "generic" },
            SelectedItem = string.IsNullOrWhiteSpace(ov.Icon) ? "auto" : ov.Icon
        };
        icons.SelectionChanged += (_, _) =>
        {
            if (icons.SelectedItem is string icon)
            {
                ov.Icon = icon;
                Notify();
            }
        };
        stack.Children.Add(Labeled("Иконка", icons));

        var custom = new Button { Content = "Своя иконка…", HorizontalAlignment = HorizontalAlignment.Left };
        custom.Click += async (_, _) =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Иконка устройства",
                AllowMultiple = false,
                FileTypeFilter = [FilePickerFileTypes.ImageAll]
            });
            if (files.Count == 0)
                return;
            var path = files[0].TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
                return;
            var destDir = Path.Combine(Program.Store.DirectoryPath, "icons");
            Directory.CreateDirectory(destDir);
            var dest = Path.Combine(destDir, device.Id.Replace(':', '_') + Path.GetExtension(path));
            File.Copy(path, dest, overwrite: true);
            ov.CustomIconPath = dest;
            Notify();
        };
        stack.Children.Add(custom);

        if (!string.IsNullOrWhiteSpace(ov.CustomIconPath))
        {
            var clearIcon = new Button { Content = "Сбросить свою иконку", HorizontalAlignment = HorizontalAlignment.Left };
            clearIcon.Click += (_, _) =>
            {
                ov.CustomIconPath = null;
                Notify();
            };
            stack.Children.Add(clearIcon);
        }

        var hide = new CheckBox { Content = "Скрыть", IsChecked = ov.Hidden, Foreground = Brushes.White };
        hide.IsCheckedChanged += (_, _) => { ov.Hidden = hide.IsChecked == true; Notify(); };
        stack.Children.Add(hide);

        var order = new NumericUpDown { Minimum = 0, Maximum = 50, Value = ov.Order, Width = 120 };
        order.ValueChanged += (_, _) => { ov.Order = (int)(order.Value ?? 0); Notify(); };
        stack.Children.Add(Labeled("Порядок", order));

        box.Child = stack;
        return box;
    }

    private void Notify()
    {
        Program.Settings.Theme.Preset = Program.Settings.Theme.Preset;
        SettingsChanged?.Invoke();
        RenderDevices(_devices);
    }

    private Control Toggle(string text, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = value, Foreground = Brushes.White };
        box.IsCheckedChanged += (_, _) => { set(box.IsChecked == true); SettingsChanged?.Invoke(); };
        return box;
    }

    private Control SliderRow(string text, double min, double max, double value, Action<double> set)
    {
        var start = Math.Round(Math.Clamp(value, min, max));
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = start,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            SmallChange = 1,
            LargeChange = 1
        };
        var label = Label($"{text}: {start:0}");
        var snapping = false;
        double? last = start;
        slider.ValueChanged += (_, e) =>
        {
            if (snapping)
                return;
            var stepped = Math.Clamp(Math.Round(e.NewValue), min, max);
            if (Math.Abs(e.NewValue - stepped) > 0.001)
            {
                snapping = true;
                slider.Value = stepped;
                snapping = false;
            }
            if (last == stepped)
                return;
            last = stepped;
            set(stepped);
            label.Text = $"{text}: {stepped:0}";
            SettingsChanged?.Invoke();
        };
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(label);
        stack.Children.Add(slider);
        return stack;
    }

    private Control ColorRow(string text, string value, Action<string> set)
    {
        var box = new TextBox { Text = value, Watermark = "#AARRGGBB" };
        box.LostFocus += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(box.Text))
                return;
            set(box.Text.Trim());
            Program.Settings.Theme.Preset = "custom";
            SettingsChanged?.Invoke();
        };
        return Labeled(text, box);
    }

    private static Control Labeled(string text, Control control)
    {
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(Label(text));
        stack.Children.Add(control);
        return stack;
    }

    private static TextBlock Section(string text) => new()
    {
        Text = text,
        FontSize = 15,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brushes.White,
        Margin = new Thickness(0, 8, 0, 0)
    };

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = new SolidColorBrush(Color.Parse("#FFC5CED6")),
        FontSize = 12
    };

    private static string StatusLine(KnownDevice device)
    {
        var status = device.Percent is int p ? $"{p}%" : "нет данных";
        return $"{device.DisplayName}  ·  {status}  ·  {StateText(device)}";
    }

    private static string StateText(KnownDevice device) => device.State switch
    {
        LinkState.Online => "в сети",
        LinkState.Sleeping => "ожидание",
        _ => "отключено, заряд сохранён"
    };
}

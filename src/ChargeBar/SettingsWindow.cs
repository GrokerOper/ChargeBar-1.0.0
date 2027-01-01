using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using ChargeBar.Core;

namespace ChargeBar;

public sealed class SettingsWindow : Window
{
    private StackPanel _devicePanel = new() { Spacing = 10 };
    private readonly Dictionary<string, TextBlock> _statusLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _header;
    private readonly TextBlock _summary;
    private readonly DockPanel _root;
    private IReadOnlyList<KnownDevice> _devices = Array.Empty<KnownDevice>();
    private string _deviceSignature = "";
    private SettingsChrome _chrome = SettingsChrome.From(new ThemeSettings());
    private TextBlock? _hotkeyLabel;
    private TextBlock? _hotkeyStatus;
    private Button? _assignHotkey;
    private bool _capturingHotkey;

    public event Action? SettingsChanged;

    public SettingsWindow()
    {
        Title = "ChargeBar — настройки";
        Width = 540;
        Height = 740;
        MinWidth = 420;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _root = new DockPanel { Margin = new Thickness(16) };
        _header = new TextBlock
        {
            Text = "ChargeBar",
            FontSize = 22,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        };
        _summary = new TextBlock
        {
            Text = "Устройства появятся после первого опроса.",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        };
        var top = new StackPanel { Spacing = 0 };
        top.Children.Add(_header);
        top.Children.Add(_summary);
        DockPanel.SetDock(top, Dock.Top);

        _scroll = new ScrollViewer { Content = new StackPanel() };
        _root.Children.Add(top);
        _root.Children.Add(_scroll);
        Content = _root;
        KeyDown += OnHotkeyKeyDown;
        ApplyTheme();
        RenderDevices(Array.Empty<KnownDevice>());
    }

    public void ApplyTheme()
    {
        _chrome = SettingsChrome.From(Program.Settings.Theme);
        Background = _chrome.WindowBrush;
        RequestedThemeVariant = _chrome.IsLight ? ThemeVariant.Light : ThemeVariant.Dark;
        if (Application.Current is not null)
            Application.Current.RequestedThemeVariant = RequestedThemeVariant;
        _header.Foreground = _chrome.TextBrush;
        _summary.Foreground = _chrome.MutedBrush;
        var offset = _scroll.Offset;
        _deviceSignature = "";
        _devicePanel = new StackPanel { Spacing = 10 };
        _scroll.Content = BuildForm();
        RenderDevices(_devices);
        _scroll.Offset = offset;
        UpdateSummary();
    }

    public void RenderDevices(IReadOnlyList<KnownDevice> devices)
    {
        _devices = devices;
        UpdateSummary();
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

    private void UpdateSummary()
    {
        if (_devices.Count == 0)
        {
            _summary.Text = "Устройства появятся после первого опроса.";
            return;
        }

        var online = _devices.Count(d => d.State != LinkState.Offline);
        var charging = _devices.Count(d => d.Charging == true);
        var parts = new List<string> { $"{_devices.Count} устр.", $"{online} в сети" };
        if (charging > 0)
            parts.Add($"{charging} на зарядке");
        _summary.Text = string.Join("  ·  ", parts);
    }

    private Control BuildForm()
    {
        var s = Program.Settings;
        var panel = new StackPanel { Spacing = 12 };

        panel.Children.Add(Section("Устройства"));
        panel.Children.Add(Hint("Имя, иконка, порядок и скрытие. Заряд обновляется сам."));
        panel.Children.Add(_devicePanel);

        panel.Children.Add(Section("Оформление"));
        panel.Children.Add(Hint("Тема сразу меняет индикатор на панели и это окно."));
        var presets = new ComboBox
        {
            ItemsSource = ThemePresets.Choices,
            SelectedItem = SelectedThemeChoice(s.Theme.Preset),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        presets.SelectionChanged += (_, _) =>
        {
            if (presets.SelectedItem is not ThemeChoice choice)
                return;
            if (string.Equals(choice.Key, ThemePresets.CustomKey, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(Program.Settings.Theme.Preset, ThemePresets.CustomKey, StringComparison.OrdinalIgnoreCase))
                {
                    Program.Settings.Theme.Preset = ThemePresets.CustomKey;
                    SettingsChanged?.Invoke();
                }
                return;
            }

            if (ThemePresets.TryGet(choice.Key, out var preset) &&
                !string.Equals(Program.Settings.Theme.Preset, preset.Preset, StringComparison.OrdinalIgnoreCase))
            {
                Program.Settings.Theme = ThemePresets.Clone(preset);
                SettingsChanged?.Invoke();
                ApplyTheme();
            }
        };
        panel.Children.Add(Labeled("Тема", presets));
        panel.Children.Add(BuildPreview());
        panel.Children.Add(Toggle("Показывать имена", s.ShowNames, v => s.ShowNames = v));
        panel.Children.Add(Toggle("Показывать проценты", s.ShowPercent, v => s.ShowPercent = v));
        panel.Children.Add(Toggle("Показывать иконки", s.ShowIcons, v => s.ShowIcons = v));
        panel.Children.Add(Toggle("Полоска заряда", s.ShowBatteryBar, v => s.ShowBatteryBar = v));
        panel.Children.Add(Toggle("Отметка зарядки", s.ShowCharging, v => s.ShowCharging = v));
        panel.Children.Add(SliderRow("Прозрачность, %", 30, 100, Math.Round(s.Theme.Opacity * 100), v => Program.Settings.Theme.Opacity = v / 100));
        panel.Children.Add(SliderRow("Масштаб, %", 70, 180, Math.Round(s.Theme.Scale * 100), v => Program.Settings.Theme.Scale = v / 100));
        panel.Children.Add(SliderRow("Размер шрифта", 9, 20, Math.Round(s.Theme.FontSize), v => Program.Settings.Theme.FontSize = v));
        panel.Children.Add(SliderRow("Скругление", 0, 20, Math.Round(s.Theme.CornerRadius), v => Program.Settings.Theme.CornerRadius = v));
        panel.Children.Add(Toggle("Рамка", s.Theme.ShowBorder, v => Program.Settings.Theme.ShowBorder = v));
        panel.Children.Add(Toggle("Компактный индикатор", s.Compact, v => s.Compact = v));

        var colors = new StackPanel { Spacing = 8 };
        colors.Children.Add(ColorRow("Фон", s.Theme.Background, v => Program.Settings.Theme.Background = v));
        colors.Children.Add(ColorRow("Текст", s.Theme.Foreground, v => Program.Settings.Theme.Foreground = v));
        colors.Children.Add(ColorRow("Низкий заряд", s.Theme.Low, v => Program.Settings.Theme.Low = v));
        colors.Children.Add(ColorRow("Средний заряд", s.Theme.Mid, v => Program.Settings.Theme.Mid = v));
        colors.Children.Add(ColorRow("Высокий заряд", s.Theme.High, v => Program.Settings.Theme.High = v));
        colors.Children.Add(ColorRow("Зарядка", s.Theme.Charging, v => Program.Settings.Theme.Charging = v));
        panel.Children.Add(Fold("Свои цвета", colors));

        panel.Children.Add(Section("Панель задач"));
        panel.Children.Add(Hint("По умолчанию индикатор стоит внизу слева, сразу после виджета погоды. Чтобы передвинуть его, зажмите индикатор или ручку ⋮⋮ и перетащите. Положение запоминается."));
        panel.Children.Add(Hint(s.UseCustomPosition
            ? "Сейчас индикатор стоит там, куда вы его перетащили."
            : "Сейчас индикатор стоит на обычном месте панели задач."));
        var resetPlace = new Button
        {
            Content = "Вернуть на панель задач",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        resetPlace.Click += (_, _) =>
        {
            OverlayLayout.ResetToTaskbar(Program.Settings);
            SettingsChanged?.Invoke();
            ApplyTheme();
        };
        panel.Children.Add(resetPlace);
        panel.Children.Add(SliderRow("Ширина блока погоды", 80, 360, s.WeatherReservePx, v => s.WeatherReservePx = (int)v));
        panel.Children.Add(SliderRow("Сдвиг по горизонтали", -40, 240, s.OffsetX, v => s.OffsetX = (int)v));
        panel.Children.Add(SliderRow("Сдвиг по вертикали", -20, 20, s.OffsetY, v => s.OffsetY = (int)v));
        panel.Children.Add(Hint("Ползунки сдвига работают, пока индикатор стоит на панели задач."));

        panel.Children.Add(Section("Поверх окон и клавиша"));
        panel.Children.Add(Toggle("Поверх других окон", s.StayOnTop, v => s.StayOnTop = v));
        panel.Children.Add(Hint("Включено по умолчанию: индикатор всегда виден поверх других окон, в том числе во время игры. Выключите, чтобы ChargeBar не оставался поверх полноэкранной игры. На панели задач он тогда по-прежнему виден, пока игра не на весь экран."));
        panel.Children.Add(Hint("Клавиша скрывает и снова показывает ChargeBar. Можно назначить свою клавишу или сочетание."));
        _hotkeyLabel = Label("Сейчас: " + CurrentHotkeyText());
        panel.Children.Add(_hotkeyLabel);
        var hotkeyButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _assignHotkey = new Button { Content = "Назначить клавишу" };
        _assignHotkey.Click += (_, _) => BeginHotkeyCapture();
        var clearHotkey = new Button { Content = "Убрать клавишу" };
        clearHotkey.Click += (_, _) => ClearHotkey();
        hotkeyButtons.Children.Add(_assignHotkey);
        hotkeyButtons.Children.Add(clearHotkey);
        panel.Children.Add(hotkeyButtons);
        _hotkeyStatus = Hint("После «Назначить клавишу» нажмите нужную клавишу. Esc отменяет.");
        panel.Children.Add(_hotkeyStatus);

        var advanced = new StackPanel { Spacing = 10 };
        advanced.Children.Add(Toggle("Держать отключённые устройства", s.KeepOfflineDevices, v => s.KeepOfflineDevices = v));
        advanced.Children.Add(Toggle("Запуск вместе с Windows", s.AutoStart, v => s.AutoStart = v));
        advanced.Children.Add(SliderRow("Интервал опроса, сек", 3, 60, s.PollSeconds, v => s.PollSeconds = (int)v));
        advanced.Children.Add(SliderRow("Порог низкого заряда", 5, 40, s.LowThreshold, v => s.LowThreshold = (int)v));
        advanced.Children.Add(SliderRow("Порог среднего заряда", 20, 80, s.MidThreshold, v => s.MidThreshold = (int)v));
        advanced.Children.Add(new TextBlock
        {
            Text = "Настройки: " + Program.Store.FilePath,
            Foreground = _chrome.MutedBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 8)
        });
        panel.Children.Add(Fold("Дополнительно", advanced));

        return panel;
    }

    private Control BuildPreview()
    {
        var theme = Program.Settings.Theme;
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(PreviewChip("18%", theme.Low));
        row.Children.Add(PreviewChip("40%", theme.Mid));
        row.Children.Add(PreviewChip("86%", theme.High));
        row.Children.Add(PreviewChip("64% +", theme.Charging));

        var box = new Border
        {
            Background = ColorUtil.Brush(theme.Background, "#E6121418"),
            BorderBrush = ColorUtil.Brush(theme.Border, "#33FFFFFF"),
            BorderThickness = theme.ShowBorder ? new Thickness(1) : new Thickness(0),
            CornerRadius = new CornerRadius(Math.Clamp(theme.CornerRadius, 0, 20)),
            Padding = new Thickness(10, 6),
            Child = row,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        return box;
    }

    private static TextBlock PreviewChip(string text, string color) => new()
    {
        Text = text,
        Foreground = ColorUtil.Brush(color, "#F4F6F8"),
        FontWeight = FontWeight.SemiBold,
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center
    };

    private Control BuildDeviceCard(KnownDevice device)
    {
        var ov = Program.Settings.Devices.TryGetValue(device.Id, out var existing)
            ? existing
            : new DeviceOverride { Order = device.Order, Icon = device.Icon, Nickname = device.Nickname, Hidden = device.Hidden, CustomIconPath = device.CustomIconPath };
        Program.Settings.Devices[device.Id] = ov;

        var box = new Border
        {
            Background = _chrome.CardBrush,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10),
            BorderBrush = _chrome.BorderBrush,
            BorderThickness = new Thickness(1)
        };
        var stack = new StackPanel { Spacing = 6 };
        var status = new TextBlock
        {
            Text = StatusLine(device),
            Foreground = _chrome.TextBrush,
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

        var iconChoices = IconChoices.All;
        var icons = new ComboBox
        {
            ItemsSource = iconChoices,
            SelectedItem = iconChoices.FirstOrDefault(c => c.Key == (string.IsNullOrWhiteSpace(ov.Icon) ? "auto" : ov.Icon))
                           ?? iconChoices[0]
        };
        icons.SelectionChanged += (_, _) =>
        {
            if (icons.SelectedItem is IconChoice icon)
            {
                ov.Icon = icon.Key;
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

        var hide = new CheckBox { Content = "Скрыть", IsChecked = ov.Hidden, Foreground = _chrome.TextBrush };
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
        SettingsChanged?.Invoke();
        RenderDevices(_devices);
    }

    private static string CurrentHotkeyText()
    {
        HotkeyBinding.TryParse(Program.Settings.ToggleHotkey, out var binding);
        return binding.FormatPlain();
    }

    private void BeginHotkeyCapture()
    {
        _capturingHotkey = true;
        Focus();
        if (_assignHotkey is not null)
            _assignHotkey.Content = "Нажмите клавишу…";
        if (_hotkeyStatus is not null)
            _hotkeyStatus.Text = "Нажмите свою клавишу или сочетание, например Ctrl и H. Esc — отмена.";
    }

    private void ClearHotkey()
    {
        _capturingHotkey = false;
        Program.Settings.ToggleHotkey = "";
        RefreshHotkeyLabels();
        SettingsChanged?.Invoke();
    }

    private void OnHotkeyKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (!_capturingHotkey)
            return;

        e.Handled = true;
        if (e.Key == Avalonia.Input.Key.Escape)
        {
            _capturingHotkey = false;
            RefreshHotkeyLabels();
            if (_hotkeyStatus is not null)
                _hotkeyStatus.Text = "Назначение отменено.";
            return;
        }

        var modifiers = e.KeyModifiers;
        var keyName = KeyName(e.Key);
        if (!HotkeyBinding.TryFromParts(
                modifiers.HasFlag(Avalonia.Input.KeyModifiers.Control),
                modifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt),
                modifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift),
                modifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta),
                keyName,
                out var binding))
        {
            if (_hotkeyStatus is not null)
                _hotkeyStatus.Text = "Эту клавишу нельзя назначить. Нажмите другую.";
            return;
        }

        _capturingHotkey = false;
        Program.Settings.ToggleHotkey = binding.ToStorage();
        RefreshHotkeyLabels();
        SettingsChanged?.Invoke();
    }

    private void RefreshHotkeyLabels()
    {
        if (_hotkeyLabel is not null)
            _hotkeyLabel.Text = "Сейчас: " + CurrentHotkeyText();
        if (_assignHotkey is not null)
            _assignHotkey.Content = "Назначить клавишу";
        if (_hotkeyStatus is not null)
            _hotkeyStatus.Text = "После «Назначить клавишу» нажмите нужную клавишу. Esc отменяет.";
    }

    private static string? KeyName(Avalonia.Input.Key key) => key switch
    {
        Avalonia.Input.Key.LeftCtrl or Avalonia.Input.Key.RightCtrl
            or Avalonia.Input.Key.LeftAlt or Avalonia.Input.Key.RightAlt
            or Avalonia.Input.Key.LeftShift or Avalonia.Input.Key.RightShift
            or Avalonia.Input.Key.LWin or Avalonia.Input.Key.RWin
            or Avalonia.Input.Key.None => null,
        >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9 => ((char)('0' + (key - Avalonia.Input.Key.D0))).ToString(),
        >= Avalonia.Input.Key.NumPad0 and <= Avalonia.Input.Key.NumPad9 => "NumPad" + (key - Avalonia.Input.Key.NumPad0),
        _ => key.ToString()
    };

    private Control Toggle(string text, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = value, Foreground = _chrome.TextBrush };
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
        var swatch = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(4),
            BorderBrush = _chrome.BorderBrush,
            BorderThickness = new Thickness(1),
            Background = ColorUtil.Brush(value, "#FF888888"),
            VerticalAlignment = VerticalAlignment.Center
        };
        var box = new TextBox { Text = value, Watermark = "#AARRGGBB" };
        box.LostFocus += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(box.Text))
                return;
            set(box.Text.Trim());
            Program.Settings.Theme.Preset = ThemePresets.CustomKey;
            swatch.Background = ColorUtil.Brush(box.Text.Trim(), "#FF888888");
            SettingsChanged?.Invoke();
            ApplyTheme();
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        swatch.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(box, 1);
        row.Children.Add(swatch);
        row.Children.Add(box);
        return Labeled(text, row);
    }

    private Control Labeled(string text, Control control)
    {
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(Label(text));
        stack.Children.Add(control);
        return stack;
    }

    private TextBlock Section(string text) => new()
    {
        Text = text,
        FontSize = 16,
        FontWeight = FontWeight.SemiBold,
        Foreground = _chrome.TextBrush,
        Margin = new Thickness(0, 10, 0, 0)
    };

    private TextBlock Hint(string text) => new()
    {
        Text = text,
        Foreground = _chrome.MutedBrush,
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap
    };

    private TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = _chrome.MutedBrush,
        FontSize = 12
    };

    private Expander Fold(string title, Control content) => new()
    {
        Header = title,
        IsExpanded = false,
        Content = content,
        Foreground = _chrome.TextBrush,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static ThemeChoice SelectedThemeChoice(string? preset)
    {
        var key = ThemePresets.CanonicalKey(preset);
        return ThemePresets.Choices.First(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
    }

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

internal sealed class SettingsChrome
{
    public required IBrush WindowBrush { get; init; }
    public required IBrush CardBrush { get; init; }
    public required IBrush TextBrush { get; init; }
    public required IBrush MutedBrush { get; init; }
    public required IBrush BorderBrush { get; init; }
    public required bool IsLight { get; init; }

    public static SettingsChrome From(ThemeSettings theme)
    {
        var surface = ThemeContrast.EffectiveBackground(theme.Background);
        var opaque = ThemeContrast.Opaque(surface);
        if (ThemeContrast.Parse(theme.Background, default).A < 40)
            opaque = ThemeContrast.Parse(ThemePresets.DarkTaskbar, new Rgba(255, 28, 28, 28));

        var light = ThemeContrast.IsLight(opaque);
        var text = ThemeContrast.Parse(theme.Foreground, light ? new Rgba(255, 27, 31, 36) : new Rgba(255, 244, 246, 248));
        var muted = ThemeContrast.Parse(theme.Muted, light ? new Rgba(255, 92, 103, 112) : new Rgba(255, 154, 163, 173));
        if (ThemeContrast.ContrastRatio(ThemeContrast.Composite(text, opaque), opaque) < 4.5)
            text = light ? new Rgba(255, 27, 31, 36) : new Rgba(255, 244, 246, 248);
        if (ThemeContrast.ContrastRatio(ThemeContrast.Composite(muted, opaque), opaque) < 3.0)
            muted = light ? new Rgba(255, 80, 88, 96) : new Rgba(255, 180, 188, 196);

        var card = light
            ? ThemeContrast.MixToward(opaque, new Rgba(255, 255, 255, 255), 0.55)
            : ThemeContrast.MixToward(opaque, new Rgba(255, 255, 255, 255), 0.08);
        var border = light ? new Rgba(40, 0, 0, 0) : new Rgba(50, 255, 255, 255);

        return new SettingsChrome
        {
            WindowBrush = Brush(opaque),
            CardBrush = Brush(card),
            TextBrush = Brush(ThemeContrast.Opaque(text)),
            MutedBrush = Brush(ThemeContrast.Opaque(muted)),
            BorderBrush = Brush(border),
            IsLight = light
        };
    }

    private static IBrush Brush(Rgba color) =>
        new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
}

internal sealed record IconChoice(string Key, string Label)
{
    public override string ToString() => Label;
}

internal static class IconChoices
{
    public static IReadOnlyList<IconChoice> All { get; } =
    [
        new("auto", "Авто"),
        new("headset", "Наушники"),
        new("keyboard", "Клавиатура"),
        new("mouse", "Мышь"),
        new("gamepad", "Геймпад"),
        new("generic", "Обычная")
    ];
}

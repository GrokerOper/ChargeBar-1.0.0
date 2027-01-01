using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using ChargeBar.Core;
using ChargeBar.Windows;

namespace ChargeBar;

public partial class App : Application
{
    private Window? _host;
    private OverlayWindow? _overlay;
    private PreviewTaskbarWindow? _preview;
    private SettingsWindow? _settings;
    private DevicePoller? _poller;
    private TrayIcon? _tray;
    private DispatcherTimer? _saveTimer;
    private GlobalHotkey? _hotkey;
    private NativeMenuItem? _hideItem;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.Exit += (_, _) =>
            {
                SaveSettings(null, EventArgs.Empty);
                _hotkey?.Dispose();
            };
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                Program.WriteCrash(e.Exception);
                e.Handled = true;
            };

            if (Program.DemoMode)
            {
                _preview = new PreviewTaskbarWindow();
                _preview.Show();
            }

            _overlay = new OverlayWindow();
            _overlay.OpenSettingsRequested += OpenSettings;
            _overlay.HiddenChanged += () =>
            {
                UpdateHideMenu();
                QueueSave();
            };
            _host = new Window
            {
                Title = "ChargeBar",
                Width = 1,
                Height = 1,
                Opacity = 0,
                ShowInTaskbar = false,
                ShowActivated = false,
                SystemDecorations = SystemDecorations.None,
                CanResize = false
            };
            desktop.MainWindow = _host;
            _overlay.Show();

            _hotkey = new GlobalHotkey();
            _hotkey.Pressed += () => Dispatcher.UIThread.Post(() => _overlay?.ToggleUserHidden(), DispatcherPriority.Send);
            _hotkey.Apply(Program.Settings.ToggleHotkey);

            _poller = new DevicePoller(Program.DemoMode);
            _poller.Updated += devices => Dispatcher.UIThread.Post(() =>
            {
                _overlay.Render(devices, Program.Settings);
                _settings?.RenderDevices(devices);
            });
            _poller.Start();

            _tray = BuildTray();
            AutoStart.Apply(Program.Settings.AutoStart);
        }

        base.OnFrameworkInitializationCompleted();
    }

    public void OpenSettings()
    {
        if (_settings is { IsVisible: true })
        {
            _settings.Activate();
            return;
        }

        _settings = new SettingsWindow();
        _saveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveTimer.Tick -= SaveSettings;
        _saveTimer.Tick += SaveSettings;
        _settings.ApplyTheme();
        _settings.SettingsChanged += () =>
        {
            try
            {
                _overlay?.ApplyChrome(Program.Settings);
                _hotkey?.Apply(Program.Settings.ToggleHotkey);
                UpdateHideMenu();
            }
            catch (Exception ex)
            {
                Program.WriteCrash(ex);
            }

            QueueSave();
        };
        _settings.Show();
        _poller?.RefreshNow();
    }

    private void QueueSave()
    {
        _saveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveTimer.Tick -= SaveSettings;
        _saveTimer.Tick += SaveSettings;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void UpdateHideMenu()
    {
        if (_hideItem is null)
            return;
        _hideItem.Header = Program.Settings.OverlayHidden ? "Показать индикатор" : "Скрыть индикатор";
    }

    private void SaveSettings(object? sender, EventArgs e)
    {
        _saveTimer?.Stop();
        try
        {
            lock (Program.SettingsGate)
                Program.Store.Save(Program.Settings);
            AutoStart.Apply(Program.Settings.AutoStart);
        }
        catch (Exception ex)
        {
            Program.WriteCrash(ex);
        }
    }

    private TrayIcon BuildTray()
    {
        var menu = new NativeMenu();
        var settings = new NativeMenuItem("Настройки");
        settings.Click += (_, _) => OpenSettings();
        var refresh = new NativeMenuItem("Обновить заряд");
        refresh.Click += (_, _) => _poller?.RefreshNow();
        _hideItem = new NativeMenuItem(Program.Settings.OverlayHidden ? "Показать индикатор" : "Скрыть индикатор");
        _hideItem.Click += (_, _) => _overlay?.ToggleUserHidden();
        var quit = new NativeMenuItem("Выход");
        quit.Click += (_, _) =>
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
        };
        menu.Add(settings);
        menu.Add(refresh);
        menu.Add(_hideItem);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(quit);

        var tray = new TrayIcon
        {
            Icon = TrayIconFactory.Create(),
            ToolTipText = "ChargeBar",
            Menu = menu,
            IsVisible = true
        };
        tray.Clicked += (_, _) => OpenSettings();
        return tray;
    }
}

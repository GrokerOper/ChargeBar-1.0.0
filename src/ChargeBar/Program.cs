using Avalonia;
using ChargeBar.Core;

namespace ChargeBar;

internal static class Program
{
    public static bool DemoMode { get; private set; }
    public static SettingsStore Store { get; private set; } = null!;
    public static AppSettings Settings { get; set; } = new();
    public static readonly object SettingsGate = new();

    [STAThread]
    public static void Main(string[] args)
    {
        DemoMode = args.Any(a => string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase))
                   || !OperatingSystem.IsWindows();

        Store = new SettingsStore(SettingsStore.DefaultDirectory());
        Settings = Store.Load();
        NormalizeSteps(Settings);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            WriteCrash(e.ExceptionObject as Exception);

        if (!SingleInstance.TryAcquire())
        {
            TellAlreadyRunning();
            return;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            WriteCrash(ex);
            throw;
        }
    }

    public static void WriteCrash(Exception? ex)
    {
        if (ex is null)
            return;
        try
        {
            Directory.CreateDirectory(Store.DirectoryPath);
            File.AppendAllText(
                Path.Combine(Store.DirectoryPath, "chargebar.log"),
                DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
        }
        catch
        {
            // Лог не должен мешать запуску.
        }
    }

    private static void NormalizeSteps(AppSettings settings)
    {
        settings.WeatherReservePx = Math.Clamp(settings.WeatherReservePx, 80, 360);
        settings.OffsetX = Math.Clamp(settings.OffsetX, -40, 240);
        settings.OffsetY = Math.Clamp(settings.OffsetY, -20, 20);
        settings.PollSeconds = Math.Clamp(settings.PollSeconds, 3, 60);
        settings.LowThreshold = Math.Clamp(settings.LowThreshold, 5, 40);
        settings.Theme.Opacity = Math.Clamp(Math.Round(settings.Theme.Opacity * 100), 30, 100) / 100;
        settings.Theme.Scale = Math.Clamp(Math.Round(settings.Theme.Scale * 100), 70, 180) / 100;
        settings.Theme.CornerRadius = Math.Clamp(Math.Round(settings.Theme.CornerRadius), 0, 20);
        settings.Theme.FontSize = Math.Clamp(Math.Round(settings.Theme.FontSize), 9, 20);
        settings.MidThreshold = Math.Clamp(settings.MidThreshold, 20, 80);
        if (settings.MidThreshold <= settings.LowThreshold)
            settings.MidThreshold = Math.Min(80, settings.LowThreshold + 1);
        settings.ToggleHotkey = HotkeyBinding.NormalizeLoaded(settings.ToggleHotkey);
        ThemePresets.NormalizeLoaded(settings.Theme);
    }

    private static void TellAlreadyRunning()
    {
        if (!OperatingSystem.IsWindows())
            return;
        MessageBox(IntPtr.Zero,
            "ChargeBar уже запущен. Иконка находится справа внизу, рядом с часами.",
            "ChargeBar",
            0x00000040);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}

internal static class SingleInstance
{
    private static Mutex? _mutex;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(true, @"Local\ChargeBar.SingleInstance", out var created);
        return created;
    }
}

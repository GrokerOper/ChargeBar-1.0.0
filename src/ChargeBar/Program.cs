using Avalonia;
using ChargeBar.Core;

namespace ChargeBar;

internal static class Program
{
    public static bool DemoMode { get; private set; }
    public static SettingsStore Store { get; private set; } = null!;
    public static AppSettings Settings { get; set; } = new();

    [STAThread]
    public static void Main(string[] args)
    {
        DemoMode = args.Any(a => string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase))
                   || !OperatingSystem.IsWindows();

        Store = new SettingsStore(SettingsStore.DefaultDirectory());
        Settings = Store.Load();

        if (!SingleInstance.TryAcquire())
            return;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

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

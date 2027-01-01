using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChargeBar.Core;

public sealed class SettingsStore
{
    private readonly object _gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsStore(string directory)
    {
        DirectoryPath = directory;
        FilePath = Path.Combine(directory, "settings.json");
    }

    public string DirectoryPath { get; }
    public string FilePath { get; }

    public static string DefaultDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(root))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(root, "ChargeBar");
    }

    public AppSettings Load()
    {
        Directory.CreateDirectory(DirectoryPath);
        if (!File.Exists(FilePath))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Theme ??= new ThemeSettings();
            ThemePresets.NormalizeLoaded(settings.Theme);
            settings.Devices ??= new Dictionary<string, DeviceOverride>(StringComparer.OrdinalIgnoreCase);
            settings.Remembered ??= new List<KnownDevice>();
            settings.PollSeconds = Math.Clamp(settings.PollSeconds, 3, 120);
            settings.ToggleHotkey = HotkeyBinding.NormalizeLoaded(settings.ToggleHotkey);
            if (settings.UseCustomPosition)
                settings.LockPosition = false;
            return settings;
        }
        catch
        {
            var backup = FilePath + ".broken";
            try { File.Copy(FilePath, backup, overwrite: true); } catch { /* keep going with defaults */ }
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(DirectoryPath);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Copy(temp, FilePath, overwrite: true);
            File.Delete(temp);
        }
    }
}

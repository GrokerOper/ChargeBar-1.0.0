using ChargeBar.Core;
using Xunit;

namespace ChargeBar.Tests;

public class ThemeTests
{
    [Fact]
    public void Built_in_presets_keep_old_names_and_add_new_ones()
    {
        foreach (var key in new[] { "graphite", "light", "glass", "razer", "minimal" })
            Assert.True(ThemePresets.All.ContainsKey(key), key);

        foreach (var key in new[] { "midnight", "paper", "ember", "ocean", "contrast" })
            Assert.True(ThemePresets.All.ContainsKey(key), key);

        Assert.Equal(ThemePresets.Keys.Count, ThemePresets.All.Count);
        Assert.Equal("Графит", ThemePresets.DisplayName("graphite"));
        Assert.Equal("Полночь", ThemePresets.DisplayName("midnight"));
        Assert.Equal("Бумага", ThemePresets.DisplayName("paper"));
        Assert.Equal("Угли", ThemePresets.DisplayName("ember"));
        Assert.Equal("Океан", ThemePresets.DisplayName("ocean"));
        Assert.Equal("Контраст", ThemePresets.DisplayName("contrast"));
        Assert.Equal("Своя", ThemePresets.DisplayName("custom"));
    }

    [Fact]
    public void Theme_choices_use_readable_labels()
    {
        Assert.Contains(ThemePresets.Choices, c => c.Key == "graphite" && c.Label == "Графит");
        Assert.Contains(ThemePresets.Choices, c => c.Key == "midnight" && c.Label == "Полночь");
        Assert.DoesNotContain(ThemePresets.Choices, c => c.Label == c.Key && c.Key != "razer");
    }

    [Fact]
    public void Preset_status_colors_are_distinct_and_readable_on_dark_taskbar()
    {
        foreach (var preset in ThemePresets.All.Values)
        {
            var background = ThemeContrast.EffectiveBackground(preset.Background);
            Assert.True(
                ThemeContrast.ContrastOnBackground(preset.Foreground, background) >= 4.5,
                $"{preset.Preset} text contrast");
            Assert.True(
                ThemeContrast.ContrastOnBackground(preset.Muted, background) >= 3.0,
                $"{preset.Preset} muted contrast");

            foreach (var color in new[] { preset.Low, preset.Mid, preset.High, preset.Charging })
            {
                Assert.True(
                    ThemeContrast.ContrastOnBackground(color, background) >= 3.0,
                    $"{preset.Preset} status {color} contrast");
            }

            var statuses = new[] { preset.Low, preset.Mid, preset.High, preset.Charging };
            for (var i = 0; i < statuses.Length; i++)
            {
                for (var j = i + 1; j < statuses.Length; j++)
                {
                    Assert.True(
                        ThemeContrast.ColorDistance(statuses[i], statuses[j]) >= 50,
                        $"{preset.Preset} {statuses[i]} vs {statuses[j]}");
                }
            }
        }
    }

    [Fact]
    public void New_themes_keep_strong_status_contrast()
    {
        foreach (var key in new[] { "midnight", "paper", "ember", "ocean", "contrast" })
        {
            var preset = ThemePresets.All[key];
            var background = ThemeContrast.EffectiveBackground(preset.Background);
            foreach (var color in new[] { preset.Foreground, preset.Low, preset.Mid, preset.High, preset.Charging })
            {
                Assert.True(
                    ThemeContrast.ContrastOnBackground(color, background) >= 4.5,
                    $"{key} {color}");
            }
        }
    }

    [Fact]
    public void Settings_load_old_graphite_file_and_keep_custom_colors()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chargebar-theme-old-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, """
            {
              "version": 1,
              "autoStart": true,
              "keepOfflineDevices": true,
              "showNames": false,
              "showPercent": true,
              "theme": {
                "preset": "graphite",
                "background": "#E6121418",
                "foreground": "#F4F6F8",
                "opacity": 0.94
              }
            }
            """);

        var loaded = new SettingsStore(dir).Load();
        Assert.Equal("graphite", loaded.Theme.Preset);
        Assert.Equal("#E6121418", loaded.Theme.Background);
        Assert.Equal("#F4F6F8", loaded.Theme.Foreground);
        Assert.Equal(0.94, loaded.Theme.Opacity);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Settings_keep_legacy_razer_charging_color_until_preset_is_chosen_again()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chargebar-theme-razer-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(dir);
        var settings = new AppSettings();
        settings.Theme = ThemePresets.Clone(ThemePresets.All["razer"]);
        settings.Theme.Charging = "#44D62C";
        store.Save(settings);

        var loaded = store.Load();
        Assert.Equal("razer", loaded.Theme.Preset);
        Assert.Equal("#44D62C", loaded.Theme.Charging);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Settings_roundtrip_new_preset_and_unknown_preset_stays_custom()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chargebar-theme-new-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(dir);
        var settings = new AppSettings { Theme = ThemePresets.Clone(ThemePresets.All["ocean"]) };
        store.Save(settings);
        var loaded = store.Load();
        Assert.Equal("ocean", loaded.Theme.Preset);
        Assert.Equal("#F20A1C24", loaded.Theme.Background);

        loaded.Theme.Preset = "Ocean ";
        store.Save(loaded);
        Assert.Equal("ocean", store.Load().Theme.Preset);

        loaded.Theme.Preset = "custom";
        loaded.Theme.Background = "#FF112233";
        store.Save(loaded);
        var custom = store.Load();
        Assert.Equal("custom", custom.Theme.Preset);
        Assert.Equal("#FF112233", custom.Theme.Background);
        Directory.Delete(dir, true);
    }
}

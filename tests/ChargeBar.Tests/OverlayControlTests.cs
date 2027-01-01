using ChargeBar.Core;
using Xunit;

namespace ChargeBar.Tests;

public class OverlayControlTests
{
    [Fact]
    public void Stay_on_top_is_on_by_default_and_fullscreen_hides_only_when_off()
    {
        var settings = new AppSettings();
        Assert.True(settings.StayOnTop);
        Assert.False(settings.OverlayHidden);
        Assert.False(OverlayLayout.ShouldHideForFullscreen(true, false, false, true));
        Assert.False(OverlayLayout.ShouldHideForFullscreen(true, false, false, false));
        Assert.True(OverlayLayout.ShouldHideForFullscreen(false, false, false, true));
        Assert.False(OverlayLayout.ShouldHideForFullscreen(false, false, true, true));
        Assert.True(OverlayLayout.ShouldHideForFullscreen(true, true, false, false));
    }

    [Fact]
    public void Desktop_and_taskbar_are_not_treated_as_fullscreen_games()
    {
        Assert.True(OverlayLayout.IsDesktopShellClass("Progman"));
        Assert.True(OverlayLayout.IsDesktopShellClass("WorkerW"));
        Assert.True(OverlayLayout.IsDesktopShellClass("Shell_TrayWnd"));
        Assert.False(OverlayLayout.IsDesktopShellClass("Chrome_WidgetWin_1"));
        Assert.False(OverlayLayout.ShouldHideForFullscreen(false, false, false, false));
        Assert.True(OverlayLayout.ShouldHideForFullscreen(false, false, false, true));
    }

    [Fact]
    public void Fullscreen_window_covers_its_monitor()
    {
        var monitor = new ScreenRect(0, 0, 1920, 1080);
        Assert.True(OverlayLayout.WindowCoversMonitor(new ScreenRect(0, 0, 1920, 1080), monitor));
        Assert.False(OverlayLayout.WindowCoversMonitor(new ScreenRect(0, 0, 1920, 1040), monitor));
    }

    [Fact]
    public void Hotkey_roundtrip_plain_language_and_clear()
    {
        Assert.True(HotkeyBinding.TryParse("Ctrl+Shift+H", out var binding));
        Assert.Equal("Ctrl+Shift+H", binding.ToStorage());
        Assert.Equal("Ctrl + Shift + H", binding.FormatPlain());
        Assert.Equal((uint)'H', binding.VirtualKey());
        Assert.Equal("не назначена", HotkeyBinding.Empty().FormatPlain());

        Assert.True(HotkeyBinding.TryFromParts(true, false, false, false, "Space", out var space));
        Assert.Equal("Ctrl + Пробел", space.FormatPlain());
        Assert.Equal(0x20u, space.VirtualKey());

        Assert.False(HotkeyBinding.TryFromParts(false, false, false, false, "Escape", out _));
        Assert.Equal("", HotkeyBinding.NormalizeLoaded("Ctrl+Shift+Escape"));
        Assert.Equal("Ctrl+H", HotkeyBinding.NormalizeLoaded("ctrl+h"));
    }

    [Fact]
    public void Hotkey_press_gate_accepts_one_toggle_per_press_and_ignores_double_fire()
    {
        var gate = new HotkeyPressGate();
        var hidden = false;
        var toggles = 0;

        void Press(long now, bool down)
        {
            if (!gate.TryAcceptPress(now, down))
                return;
            hidden = !hidden;
            toggles++;
        }

        Press(1000, true);
        Press(1008, true); // duplicate WM_HOTKEY from the same press
        Press(1040, true); // key repeat while held
        Assert.Equal(1, toggles);
        Assert.True(hidden);

        gate.NotifyKeyReleased();
        Press(1300, true);
        Press(1310, true);
        Assert.Equal(2, toggles);
        Assert.False(hidden);

        gate.NotifyKeyReleased();
        Press(1600, true);
        Assert.Equal(3, toggles);
        Assert.True(hidden);
    }

    [Fact]
    public void Hotkey_press_gate_accepts_the_next_press_after_release_or_a_stuck_hold()
    {
        var gate = new HotkeyPressGate();
        Assert.True(gate.TryAcceptPress(0, true));
        Assert.False(gate.TryAcceptPress(20, true));
        Assert.False(gate.TryAcceptPress(200, false));
        Assert.False(gate.WaitingForRelease);

        Assert.True(gate.TryAcceptPress(240, true));

        Assert.False(gate.TryAcceptPress(300, true));
        Assert.True(gate.TryAcceptPress(240 + HotkeyPressGate.StuckPressMs, true));
    }

    [Fact]
    public void Custom_position_clamps_when_monitor_changes_and_reset_returns_to_taskbar()
    {
        var settings = new AppSettings();
        var taskbar = new ScreenRect(0, 1032, 1920, 48);
        var primary = new ScreenRect(0, 0, 1920, 1080);
        var placed = OverlayLayout.Place(settings, taskbar, 160, 32, [primary]);
        Assert.Equal(196, placed.X);
        Assert.Equal(1040, placed.Y);

        OverlayLayout.RememberCustomPosition(settings, 2400, 40);
        Assert.True(settings.UseCustomPosition);

        var smaller = new ScreenRect(0, 0, 1280, 720);
        var clamped = OverlayLayout.Place(settings, taskbar, 160, 32, [smaller]);
        Assert.Equal(1120, clamped.X);
        Assert.Equal(40, clamped.Y);

        OverlayLayout.ResetToTaskbar(settings);
        Assert.False(settings.UseCustomPosition);
        var back = OverlayLayout.Place(settings, taskbar, 160, 32, [primary]);
        Assert.Equal(196, back.X);
        Assert.Equal(1040, back.Y);
    }

    [Fact]
    public void Settings_keep_overlay_controls_after_reload()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chargebar-overlay-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(dir);
        var settings = new AppSettings
        {
            StayOnTop = false,
            ToggleHotkey = "Ctrl+Shift+B",
            OverlayHidden = true,
            UseCustomPosition = true,
            CustomX = 420,
            CustomY = 180
        };
        store.Save(settings);

        var loaded = store.Load();
        Assert.False(loaded.StayOnTop);
        Assert.Equal("Ctrl+Shift+B", loaded.ToggleHotkey);
        Assert.True(loaded.OverlayHidden);
        Assert.True(loaded.UseCustomPosition);
        Assert.Equal(420, loaded.CustomX);
        Assert.Equal(180, loaded.CustomY);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Old_settings_file_keeps_taskbar_place_and_stay_on_top()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chargebar-overlay-old-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "settings.json"), """
            {
              "version": 1,
              "offsetX": 8,
              "weatherReservePx": 188
            }
            """);

        var loaded = new SettingsStore(dir).Load();
        Assert.True(loaded.StayOnTop);
        Assert.Equal("", loaded.ToggleHotkey);
        Assert.False(loaded.UseCustomPosition);
        Assert.False(loaded.OverlayHidden);
        Directory.Delete(dir, true);
    }
}

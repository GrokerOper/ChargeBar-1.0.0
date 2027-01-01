# ChargeBar

[Русский](README.md) | **English** | [Deutsch](README.de.md)

https://github.com/user-attachments/assets/7eab0835-8937-435a-98fe-2ac4a6e0db31

ChargeBar shows the battery charge of wireless headphones, keyboards, mice, and other devices on the Windows taskbar, immediately after the weather widget.

Support — [https://www.donationalerts.com/r/suicidekiddo](https://www.donationalerts.com/r/suicidekiddo)

The ChargeBar window, tray menu, and settings are in Russian. Button and checkbox names below are quoted as they appear in the program.

## What's new in 1.0.1

- You can turn off the «Поверх других окон» checkbox. ChargeBar then hides while a fullscreen window covers the monitor.
- You can assign your own key to hide ChargeBar and show it again. One press toggles the overlay once.
- You can drag ChargeBar anywhere on the screen and put it back on the taskbar with the «Вернуть на панель задач» button.
- After a click on the desktop or a window switch, the overlay stays visible.

## How to start

You do not need to install .NET separately or work through any commands.

1. Open the repository: [https://github.com/GrokerOper/ChargeBar-1.0.1](https://github.com/GrokerOper/ChargeBar-1.0.1)
2. Download the file `ChargeBar-Windows.zip`.
3. Right-click the downloaded archive and choose **Extract All**.
4. Open the extracted folder and double-click `ChargeBar.exe`.

If Windows shows the blue “Windows protected your PC” window, click **More info**, then **Run anyway**. On a Russian Windows install those labels are «Система Windows защитила ваш компьютер», «Подробнее», and «Выполнить в любом случае».

After launch:
- the ChargeBar icon appears in the bottom-right corner, next to the clock;
- device charge appears on the taskbar after the weather widget;
- clicking the overlay or the icon opens settings.

You can put the program on the desktop and start it from that icon. To close it, right-click the icon next to the clock, then choose «Выход». Close the old version before you start a new one.

If keyboard charge does not appear right away, press any key and wait a couple of seconds. Some receivers send the charge only after the device wakes up. For a keyboard with no known protocol, the percent will not appear; the list will show the device itself.

## Features

- Shows wireless headphones, keyboards, mice, and gamepads. If the exact percent cannot be read, the device still stays in the list, and a dash is shown instead of a made-up charge.
- Reads the Bluetooth charge that Windows shows in Settings, standard HID Battery Strength, and documented protocols: Razer (including BlackShark and BlackShark V3 X on `1532:1021`/`1022`), wireless Razer mice and keyboards from the OpenRazer tables, Logitech HID++, SteelSeries Arctis and Nova, HyperX Cloud, Corsair Void and HS80, CompX/Kysona, Glorious, Xenta/ARDOR on VID `1D57`, SONiX, SinoWealth, Sony DualSense and DualShock 4, and Xbox through XInput. For Xbox, Windows reports only four charge states, so the overlay shows 0, 33, 66, or 100.
- The Wireless Gaming Keyboard `05AC:024F` reads charge from collection `FF1C:0092`: ChargeBar sends only a battery request and accepts a reply with the percent in byte 8. On this computer that reply matched the 61% shown by Spirit.exe.
- The ARDOR Spirit keyboard on USB `05AC:0256` is read with the same request. Receiver `05AC:024F` may still be present, but ChargeBar shows one keyboard. The BlackShark V3 X PS headphones also stay as one row when both receiver `1532:1021` and cable `1532:1022` are visible, including while charging. If the collection is silent or the reply does not look like a charge value, no percent is filled in.
- The Wings Tech mouse `2EA8:2203` stays in the list. A percent appears only if the device itself reports a standard HID charge.
- Gaming devices with a published reply description have been added. The Razer Orochi V2 mouse on Bluetooth `1532:0095` is read with the same classic OpenRazer request as the receiver. SteelSeries Arctis Nova 3P/3X, Nova 7P after the update, Arctis 7+, and GameBuds read the same status already described for Nova. The Arctis 7+ headset reports five charge steps, so the overlay shows 0, 25, 50, 75, or 100. Corsair Virtuoso XT and SE are read with the same Bragi request as HS80. Sony PULSE 3D shows a percent only if the receiver itself sent report `0xB0`. Sony INZONE H5, INZONE H9 II, and INZONE Buds read the published charge reply. 8BitDo gamepads show a percent only if an extended report `0x01` or `0x04` has already arrived; ChargeBar does not turn that mode on by itself.
- Nintendo Switch and Switch 2 controllers, HyperX Cloud Flight, Logitech G PRO X 2 LIGHTSPEED, Corsair VOID V2, Virtuoso MAX and HS80 MAX, and SteelSeries Arctis Pro Wireless and Arctis Nova Pro stay in the list by name. No percent is filled in for them: a Switch controller reports a charge step, Cloud Flight reports voltage, and for the others the reply is either ambiguous or this request is not parsed here. If the needed reply did not arrive, a dash stays in place of the percent.
- ARDOR/Xenta receivers with VID `1D57` are read the same way as before. This is not the same receiver as Spirit `05AC:0256`.
- If a device disconnects for a second, falls asleep, or the receiver reconnects, ChargeBar does not forget it: the last charge value and your name and icon stay in place.
- Settings are kept after a restart and after a reboot. Autostart is on by default.
- You can change the theme, colors, opacity, scale, names, icons, device order, and the gap after the weather block.
- By default the overlay sits on the taskbar and stays above other windows. In settings you can turn off «Поверх других окон»; ChargeBar then no longer stays above a fullscreen game.
- You can assign your own key or shortcut to hide ChargeBar and show it again. One press toggles the overlay once. The current key is shown in words, and you can remove it.
- You can drag the overlay by the ⋮⋮ handle or by holding it with the mouse. The position is remembered. The «Вернуть на панель задач» button puts it back at the bottom left, after the weather. If the monitor changes, the overlay stays on a visible screen.
- After a click on the desktop or a window switch, ChargeBar stays visible.
- Settings list devices first, then appearance, then taskbar position. Less common options are grouped under «Дополнительно».
- Themes: Графит, Светлая, Стекло, Razer, Минимальная, Полночь, Бумага, Угли, Океан, Контраст. The older names graphite, light, glass, razer, and minimal are still read from settings.json.
- Sliders move in whole steps: 18, 19, 20, with no fractional values.

## Where settings are stored

Settings are stored separately from the program: `%APPDATA%\ChargeBar\settings.json`.

Example: `C:\Users\<name>\AppData\Roaming\ChargeBar\settings.json`.

## Development

```bash
dotnet test ChargeBar.sln -c Release
dotnet run --project src/ChargeBar/ChargeBar.csproj -- --demo
```

`--demo` turns on sample devices. On Windows, without this flag, the program reads real devices.

A ready Windows file is built like this:

```bash
dotnet publish src/ChargeBar/ChargeBar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ChargeBar-Windows
```

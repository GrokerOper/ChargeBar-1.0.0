# ChargeBar

Минималистичный индикатор заряда беспроводных устройств для панели задач Windows. Окно ставится в левый нижний угол, сразу после виджета погоды, и показывает заряд наушников, клавиатур, мышей и других беспроводных устройств.

На этом компьютере проект лежит в корне репозитория. После установки на Windows программа и её настройки хранятся отдельно от исходников.

## Что умеет

- Показывает заряд Razer BlackShark, ARDOR GAMING Spirit и других беспроводных устройств.
- Читает Bluetooth-заряд, который Windows показывает в параметрах, и несколько распространённых протоколов 2.4 ГГц: Razer, BlackShark PA / MediaTek, Logitech HID++, SONiX, SinoWealth, ARDOR/Xenta.
- Если устройство на секунду отключилось, уснуло или приёмник переподключился, ChargeBar не забывает его: остаётся последнее значение заряда и пользовательские имя с иконкой.
- Настройки переживают перезапуск программы и перезагрузку Windows. Автозапуск включён по умолчанию.
- Можно менять тему, цвета, прозрачность, масштаб, состав панели, имена, иконки, порядок и свои картинки устройств, а также отступ после блока погоды.

## Пути на Windows

| Что | Путь |
| --- | --- |
| Программа после установки | `%LOCALAPPDATA%\ChargeBar\ChargeBar.exe` |
| Настройки, список устройств и свои иконки | `%APPDATA%\ChargeBar\settings.json` |
| Свои иконки | `%APPDATA%\ChargeBar\icons\` |
| Автозапуск | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\ChargeBar` |

Пример: `C:\Users\<имя>\AppData\Local\ChargeBar\ChargeBar.exe` и `C:\Users\<имя>\AppData\Roaming\ChargeBar\settings.json`.

## Установка на Windows

Нужен [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

В PowerShell из папки проекта:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

Скрипт собирает программу, копирует её в `%LOCALAPPDATA%\ChargeBar` и запускает. Иконка ChargeBar появляется в трее, индикатор — на панели задач после погоды.

Запуск без установки:

```powershell
dotnet run --project src\ChargeBar\ChargeBar.csproj -c Release
```

## Как пользоваться

- Клик по индикатору или по иконке в трее открывает настройки.
- Ползунок «Ширина блока погоды» сдвигает панель так, чтобы она стояла сразу после погоды.
- Для устройства можно задать своё имя, иконку, порядок и скрытие.
- Если заряд у конкретной модели не читается, устройство всё равно остаётся в списке, а в подсказке видно, что данных пока нет. Для Bluetooth сначала проверьте, показывает ли заряд само окно «Параметры → Bluetooth и устройства».

## Разработка

```bash
dotnet test ChargeBar.sln -c Release
dotnet run --project src/ChargeBar/ChargeBar.csproj -- --demo
```

`--demo` включает учебные устройства Razer BlackShark и ARDOR GAMING Spirit. На Windows без этого флага программа читает настоящие устройства.

Сборка одного файла для Windows:

```bash
dotnet publish src/ChargeBar/ChargeBar.csproj -c Release -r win-x64 --self-contained true -o publish/win-x64
```

Итоговый файл: `publish/win-x64/ChargeBar.exe`.

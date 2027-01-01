# ChargeBar

[Русский](README.md) | [English](README.en.md) | **Deutsch**

https://github.com/user-attachments/assets/7eab0835-8937-435a-98fe-2ac4a6e0db31

ChargeBar zeigt den Akkustand von kabellosen Kopfhörern, Tastaturen, Mäusen und anderen Geräten in der Windows-Taskleiste an, direkt nach dem Wetter-Widget.

Unterstützen — [https://www.donationalerts.com/r/suicidekiddo](https://www.donationalerts.com/r/suicidekiddo)

Fenster, Infobereich-Menü und Einstellungen von ChargeBar sind auf Russisch. Die Namen von Schaltflächen und Kontrollkästchen stehen unten so, wie sie im Programm erscheinen.

## Neu in 1.0.1

- Das Kontrollkästchen «Поверх других окон» lässt sich ausschalten. ChargeBar blendet sich dann aus, solange ein Vollbildfenster den Monitor bedeckt.
- Sie können eine eigene Taste festlegen, um ChargeBar aus- und wieder einzublenden. Ein Tastendruck schaltet die Anzeige einmal um.
- ChargeBar lässt sich an eine beliebige Stelle auf dem Bildschirm ziehen und mit der Schaltfläche «Вернуть на панель задач» zurück auf die Taskleiste setzen.
- Nach einem Klick auf den Desktop oder einem Fensterwechsel bleibt die Anzeige sichtbar.

## So starten Sie das Programm

Sie müssen .NET nicht extra installieren und keine Befehle eingeben.

1. Öffnen Sie das Repository: [https://github.com/GrokerOper/ChargeBar-1.0.1](https://github.com/GrokerOper/ChargeBar-1.0.1)
2. Laden Sie die Datei `ChargeBar-Windows.zip` herunter.
3. Klicken Sie mit der rechten Maustaste auf das Archiv und wählen Sie **Alle extrahieren**.
4. Öffnen Sie den entpackten Ordner und doppelklicken Sie auf `ChargeBar.exe`.

Wenn Windows das blaue Fenster „Der Computer wurde durch Windows geschützt“ zeigt, klicken Sie auf **Weitere Informationen** und dann auf **Trotzdem ausführen**. Unter einem russischen Windows heißen diese Beschriftungen «Система Windows защитила ваш компьютер», «Подробнее» und «Выполнить в любом случае».

Nach dem Start:
- rechts unten, neben der Uhr, erscheint das ChargeBar-Symbol;
- in der Taskleiste, nach dem Wetter, erscheint der Akkustand der Geräte;
- ein Klick auf die Anzeige oder auf das Symbol öffnet die Einstellungen.

Sie können das Programm auf den Desktop legen und danach nur noch dieses Symbol starten. Zum Beenden klicken Sie mit der rechten Maustaste auf das Symbol neben der Uhr und wählen «Выход». Schließen Sie die alte Version, bevor Sie eine neue starten.

Wenn der Akkustand der Tastatur nicht sofort erscheint, drücken Sie eine beliebige Taste und warten Sie ein paar Sekunden: Manche Empfänger senden den Ladestand erst, wenn das Gerät aufgewacht ist. Bei Tastaturen ohne bekanntes Protokoll erscheint kein Prozentwert; in der Liste steht dann das Gerät selbst.

## Funktionen

- Zeigt kabellose Kopfhörer, Tastaturen, Mäuse und Gamepads. Lässt sich der genaue Prozentwert nicht auslesen, bleibt das Gerät trotzdem in der Liste, und statt eines erfundenen Ladestands steht ein Gedankenstrich.
- Liest den Bluetooth-Ladestand, den Windows in den Einstellungen anzeigt, den Standard HID Battery Strength und dokumentierte Protokolle: Razer (einschließlich BlackShark und BlackShark V3 X auf `1532:1021`/`1022`), kabellose Razer-Mäuse und -Tastaturen aus den OpenRazer-Tabellen, Logitech HID++, SteelSeries Arctis und Nova, HyperX Cloud, Corsair Void und HS80, CompX/Kysona, Glorious, Xenta/ARDOR auf VID `1D57`, SONiX, SinoWealth, Sony DualSense und DualShock 4 sowie Xbox über XInput. Bei Xbox meldet Windows nur vier Ladestufen, deshalb stehen in der Anzeige 0, 33, 66 oder 100.
- Die Tastatur Wireless Gaming Keyboard `05AC:024F` liest den Ladestand aus der Collection `FF1C:0092`: ChargeBar sendet nur die Batterieabfrage und nimmt die Antwort entgegen, in der der Prozentwert in Byte 8 steht. Auf diesem Computer stimmte diese Antwort mit den 61 % überein, die Spirit.exe angezeigt hat.
- Die Tastatur ARDOR Spirit über USB `05AC:0256` wird mit derselben Abfrage gelesen. Der Empfänger `05AC:024F` kann dabei im System bleiben, ChargeBar zeigt aber eine Tastatur. Die Kopfhörer BlackShark V3 X PS bleiben ebenfalls eine Zeile, wenn Empfänger `1532:1021` und Kabel `1532:1022` gleichzeitig sichtbar sind, auch während des Ladens. Schweigt die Collection oder sieht die Antwort nicht nach einem Ladestand aus, wird kein Prozentwert eingesetzt.
- Die Maus Wings Tech `2EA8:2203` bleibt in der Liste. Ein Prozentwert erscheint nur, wenn das Gerät selbst einen Standard-HID-Ladestand liefert.
- Hinzugekommen sind Gaming-Geräte, für die eine veröffentlichte Beschreibung der Antwort vorliegt. Die Maus Razer Orochi V2 über Bluetooth `1532:0095` wird mit derselben klassischen OpenRazer-Abfrage gelesen wie der Empfänger. Die Kopfhörer SteelSeries Arctis Nova 3P/3X, Nova 7P nach dem Update, Arctis 7+ und GameBuds lesen denselben Status, der bereits für Nova beschrieben ist. Bei Arctis 7+ liefert das Headset fünf Ladestufen, deshalb stehen in der Anzeige 0, 25, 50, 75 oder 100. Corsair Virtuoso XT und SE werden mit derselben Bragi-Abfrage gelesen wie HS80. Sony PULSE 3D zeigt einen Prozentwert nur, wenn der Empfänger selbst den Bericht `0xB0` gesendet hat. Sony INZONE H5, INZONE H9 II und INZONE Buds lesen die veröffentlichte Antwort zum Ladestand. 8BitDo-Gamepads zeigen einen Prozentwert nur, wenn bereits ein erweiterter Bericht `0x01` oder `0x04` angekommen ist; ChargeBar schaltet diesen Modus nicht selbst ein.
- Controller für Nintendo Switch und Switch 2, HyperX Cloud Flight, Logitech G PRO X 2 LIGHTSPEED, Corsair VOID V2, Virtuoso MAX und HS80 MAX sowie SteelSeries Arctis Pro Wireless und Arctis Nova Pro bleiben mit ihrem Namen in der Liste. Ein Prozentwert wird für sie nicht eingesetzt: Der Switch-Controller meldet eine Ladestufe, Cloud Flight liefert eine Spannung, und bei den übrigen ist die Antwort entweder mehrdeutig oder diese Abfrage wird hier nicht ausgewertet. Ist die nötige Antwort nicht angekommen, bleibt statt des Prozentwerts ein Gedankenstrich.
- ARDOR/Xenta-Empfänger mit VID `1D57` werden auf die bisherige Weise gelesen. Das ist nicht derselbe Empfänger wie Spirit `05AC:0256`.
- Wenn ein Gerät für eine Sekunde getrennt wird, einschläft oder der Empfänger neu verbindet, vergisst ChargeBar es nicht: Der letzte Ladestand sowie Ihr Name und Ihr Symbol bleiben erhalten.
- Die Einstellungen bleiben nach einem Neustart und nach einem Reboot erhalten. Der Autostart ist standardmäßig eingeschaltet.
- Sie können Design, Farben, Transparenz, Maßstab, Namen, Symbole, die Gerätereihenfolge und den Abstand nach dem Wetterblock ändern.
- Die Anzeige steht standardmäßig in der Taskleiste und über anderen Fenstern. In den Einstellungen können Sie «Поверх других окон» ausschalten; dann bleibt ChargeBar nicht über einem Vollbildspiel.
- Sie können eine eigene Taste oder Tastenkombination festlegen, um ChargeBar aus- und wieder einzublenden. Ein Tastendruck schaltet die Anzeige einmal um. Die aktuelle Taste wird in Worten angezeigt und lässt sich entfernen.
- Die Anzeige lässt sich am Griff ⋮⋮ oder durch Festhalten mit der Maus ziehen. Die Position wird gespeichert. Die Schaltfläche «Вернуть на панель задач» setzt sie wieder nach unten links, nach dem Wetter. Wechselt der Monitor, bleibt die Anzeige auf einem sichtbaren Bildschirm.
- Nach einem Klick auf den Desktop oder einem Fensterwechsel bleibt ChargeBar sichtbar.
- In den Einstellungen stehen zuerst die Geräte, dann das Erscheinungsbild, dann die Position in der Taskleiste. Seltenere Punkte sind unter «Дополнительно» zusammengefasst.
- Designs: Графит, Светлая, Стекло, Razer, Минимальная, Полночь, Бумага, Угли, Океан, Контраст. Die alten Namen graphite, light, glass, razer und minimal werden weiterhin aus settings.json gelesen.
- Die Schieberegler bewegen sich in ganzen Schritten: 18, 19, 20, ohne Nachkommastellen.

## Wo die Einstellungen liegen

Die Einstellungen werden getrennt vom Programm gespeichert: `%APPDATA%\ChargeBar\settings.json`.

Beispiel: `C:\Users\<Name>\AppData\Roaming\ChargeBar\settings.json`.

## Entwicklung

```bash
dotnet test ChargeBar.sln -c Release
dotnet run --project src/ChargeBar/ChargeBar.csproj -- --demo
```

`--demo` schaltet Beispielgeräte ein. Unter Windows liest das Programm ohne dieses Flag echte Geräte.

Die fertige Windows-Datei wird so gebaut:

```bash
dotnet publish src/ChargeBar/ChargeBar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ChargeBar-Windows
```

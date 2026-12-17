# Quest Air Bridge 0.6.0 bauen

Diese Anleitung richtet sich an Entwickler. Für die normale Installation nutze das [klassische Windows-Setup](README.md#installation) oder die [Linux-Pakete](linux/README.md#installation-unter-ubuntu-und-debian).

## Linux

Für das Debian-Paket genügt Python ab 3.10 auf einem Windows- oder Linux-Rechner. Für die grafischen Tests unter Ubuntu zusätzlich die [Linux-Abhängigkeiten](linux/README.md), `xvfb` und `xauth` installieren. Alle Befehle beginnen im Projektstamm.

```sh
python3 -B -m unittest discover -s linux -q
python3 -B linux/build_deb.py --output publish
xvfb-run -a /usr/bin/python3 -B linux/check_gui.py
```

Der Paketbau liest die Version aus `linux/start.sh` und verwendet nur eine feste Dateiliste. Der [Workflow](.github/workflows/check.yml) vergleicht die Versionen beider Plattformen. Der Installer installiert keine Treiber. Für die portable Ausgabe den Ordner `linux/` einschließlich `images/` gemeinsam weitergeben.

## Windows

- Windows x64, PowerShell 7 und [.NET SDK 10.0.405](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) gemäß [global.json](global.json)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php), lokal mit 6.5.4 und den Sprachdateien für Deutsch und Englisch geprüft
- Für den ersten Build werden die NuGet-Pakete und die .NET-Laufzeit für win-x64 benötigt. Nur für das Offline-Setup brauchst du zusätzlich eine lokale Kopie des Realtek-Treibers.

Die WPF-App erzeugt WLAN-QR-Codes mit `Net.Codecrete.QrCodeGenerator` 3.2.1. Die Oberflächentests lesen das erzeugte Bild mit `ZXing.Net` 0.16.11 zurück. Nur das Testprojekt benötigt den Decoder. Die [Drittanbieterhinweise](THIRD-PARTY-NOTICES.txt) gehören zum Setup.

## Tests und Installer

Die Versionsnummer in `AirBridge.App/AirBridge.App.csproj` gilt für Desktop-App, Helfer und Installationsprogramm. Bei einem Versionswechsel die bisherigen Desktop-Versionen in `ReadInstallation` in `packaging/QuestAirBridge.iss` berücksichtigen.

Im Projektstamm in einer normalen PowerShell ausführen.

```powershell
dotnet --version
pwsh -NoProfile -File .\packaging\Test-Setup.ps1
dotnet run --project .\AirBridge.Tests -c Release
dotnet run --project .\AirBridge.UiTests -c Release
.\packaging\Build-Setup.ps1 -PassThru
```

Der [optionale Gerätetest](AirBridge.Tests/README.md) mit `--hardware` prüft die tatsächliche USB-Erkennung und Schnittstellenzuordnung. Er startet keinen Hotspot. Für aktuelle Ansichten aus der echten GUI mit Beispieldaten die Oberflächentests mit `-- --images .\docs\images` aufrufen.

Der [Build](packaging/Build-Setup.ps1) veröffentlicht zuerst den ICS-Lesehelfer und den Treiberhelfer. Deren SHA-256-Prüfsummen fließen als `IcsHelperHash` und `DriverHelperHash` in den Build der Oberfläche ein. Das [Inno-Skript](packaging/QuestAirBridge.iss) verpackt die drei Programme samt .NET-Laufzeit, die WPF-Bibliotheken, die Drittanbieterhinweise und das [VR-Symbol](packaging/Assets/QuestAirBridge.ico). Die Verknüpfungen nutzen die installierte Datei `QuestAirBridge-Headset.ico`. Die Ausgabe landet unter `packaging/out/Setup-…`. Ein anderer Compilerpfad lässt sich mit `-IsccPath` angeben. `-NoRestore` nur nach erfolgreicher Wiederherstellung für denselben Zieltyp verwenden. Nach jedem Update der eingebetteten Laufzeit neu bauen und testen.

Die SHA-256-Prüfsumme von `Quest-Air-Bridge-0.6.0-x64-Setup.exe` steht im Buildprotokoll. Ein erneuter Build kann eine abweichende Prüfsumme erzeugen.

Die einzelne Setup-Datei nutzt den Sprachdialog von Inno Setup. Skripte können die Sprache mit `/LANG=de` oder `/LANG=en` vorgeben. Bei stiller Installation bleibt die App geschlossen.

Optional prüft `dotnet run --project AirBridge.UiTests -c Release -- --soak 600` die WPF-Zeitgeber und das wiederholte Starten und Stoppen für zehn Minuten. Die simulierte Sitzung verwendet keine Funkhardware. Der Lauf protokolliert nur Zähler und den Ressourcenverbrauch des Testprozesses.

Für einen [privaten Offline-Build](packaging/README.md#optionales-offline-setup-mit-lokaler-treiberkopie) verwende `-IncludeLocalDriver`. Nur diese Variante enthält die zehn geprüften Treiberdateien. Der reguläre Build übernimmt auch dann keine Treiberdateien, wenn der Projektordner eine lokale Kopie enthält.

## Ausführung und Rückbau

Die GUI läuft mit normalen Benutzerrechten. Bei einer Neuinstallation ist ihr Ziel ein neuer oder leerer Ordner auf einem lokalen, festen Laufwerk ohne Pfadumleitung. Der ICS-Lesehelfer, der Treiberhelfer und das Deinstallationsprogramm liegen unter `%ProgramFiles%\Quest Air Bridge Desktop`.

Die [Treiberinstallation](docs/DRIVER.md#deutsch) setzt genau eine angeschlossene DWA-F18 mit fehlendem Treiber (Windows-Code 28) oder einer älteren Version als `1.27.831.2023` voraus. **Treiber installieren …** startet nach Bestätigung und UAC den Treiberhelfer `AirBridge.DriverInstall.exe`. Er prüft das Paket und übergibt die INF-Datei gezielt für `USB\VID_2001&PID_3323` an [UpdateDriverForPlugAndPlayDevicesW](https://learn.microsoft.com/en-us/windows/win32/api/newdev/nf-newdev-updatedriverforplugandplaydevicesw). Die Installation erzwingt keinen Wechsel und startet den PC nicht neu.

Vor dem Update muss [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax#export-driver) die bisherige OEM-INF samt Dateien unter `%ProgramFiles%\Quest Air Bridge Driver Recovery` sichern. Nur beim [Zurücksetzen](docs/DRIVER.md#treiber-zurücksetzen) auf derselben DWA-F18 mit zugewiesener Projektversion oder nach einem abgebrochenen Update ohne Treiberbindung (Code 28) darf der Helfer die gesicherte ältere Version gezielt einspielen. Bei einer Erstinstallation ohne Vorgänger löst er nur die Gerätebindung. Die Deinstallation lässt die Sicherung und den Windows-Treiberspeicher unangetastet.

Das [Kurzmenü](AirBridge.App/MainWindow.Tray.cs) nutzt den [Windows-Infobereich](https://learn.microsoft.com/en-us/windows/win32/shell/notification-area). Ein bewusst aktivierter [Autostart](AirBridge.App/StartupSettings.cs) registriert die App über den [Run-Schlüssel](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys) im aktuellen Benutzerkonto. Der Schalter entfernt den eigenen Eintrag wieder. Die Fensterwahl bleibt unter `HKCU\Software\QuestAirBridge\StartupMinimized` gespeichert. Erfolgt die Deinstallation mit einem anderen Konto, vorher den Autostart im ursprünglichen Benutzerkonto ausschalten.

Vor der UAC-Anforderung gleicht die [ICS-Prüfung](AirBridge.Core/ElevatedIcsProbe.cs) den GUI-Pfad mit `InstallLocation` im Inno-Deinstallationseintrag der 64-Bit-Ansicht von `HKLM` ab. Den Helfer prüft sie am festen Pfad anhand des eingebetteten SHA-256-Werts. Eine lose EXE aus dem Buildordner kann deshalb die erhöhte Prüfung nicht starten.

Der [Leistungsmodus](README.md#leistungsmodus) startet eine zweite Instanz derselben EXE mit `--session-guard` und normalen Benutzerrechten. Der [Wächter](AirBridge.App/PerformanceGuard.cs) versucht auch bei einem unerwarteten Ende der GUI, die Änderungen an Energieplan und Prioritäten zurückzunehmen. Bleibt ein Eintrag in `%LOCALAPPDATA%\QuestAirBridge\performance-restore.json`, versucht die App beim nächsten Start die Wiederherstellung erneut.

Die [Prozessauswahl](AirBridge.Core/PerformanceProcesses.cs) berücksichtigt den Vordergrund und eine feste Programmliste. Vor jeder Änderung prüft der Wächter die Windows-Sitzung, die Startzeit und die Priorität des Prozesses. Die Priorität wird über dasselbe Handle gesetzt und kontrolliert. Bei unklarer Lesbarkeit bleibt die Rücknahme vorgemerkt.

Die [Sitzungsüberwachung](AirBridge.Core/BridgeController.Monitor.cs) erlaubt bei vorübergehenden DNS- oder HTTPS-Fehlern und unveränderter Route und Senderzuordnung eine kurze Gegenprüfung. Nach 200 ms Wartezeit stehen dafür höchstens zwei Sekunden innerhalb des gemeinsamen Acht-Sekunden-Zeitlimits zur Verfügung.

Der [Datenverlauf](AirBridge.Core/BridgeController.Traffic.cs) nutzt die Bytezähler der bestätigten Hotspot-Schnittstelle. Für jede Richtung teilt die App die insgesamt übertragenen Bits durch die Gesamtdauer der letzten bis zu 15 Messintervalle. Ein Senderwechsel, ein Zählerrücklauf oder eine Messlücke von mehr als zehn Sekunden setzt den Verlauf zurück.

Für Änderungen die Sitzung stoppen, die App schließen und das [Setup erneut öffnen](README.md#bestehende-installation-ändern). Auch beim Update von 0.5.22 auf 0.6.0 bleibt der bisherige Ordner erhalten. Ein Ordnerwechsel erfordert vor der Neuinstallation die separat bestätigte Deinstallation. Zum Entfernen genügt die Option **Deinstallieren** oder **Einstellungen → Apps → Installierte Apps**. Ein bereits in Windows installierter Treiber bleibt erhalten.

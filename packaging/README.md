# Windows-Setup 0.6.0

- [Installation](../README.md#installation) · [Installation in English](../README.en.md#installation)
- [Voraussetzungen und Build](../BUILD.md)
- [Treiber installieren und prüfen](../docs/DRIVER.md#deutsch)

Starte das Setup per Doppelklick und bestätige die Windows-Administratorabfrage. Wähle im normalen Sprachdialog Deutsch oder Englisch. Der anschließende Installationsassistent bleibt im Vordergrund. Für die Rückfrage der Deinstallation gibt er den Vordergrund frei. Die Option **Quest Air Bridge jetzt starten** ist zunächst ausgeschaltet. Beim normalen Doppelklick startet die App auf Wunsch mit den Rechten des ursprünglichen Benutzers.

Das [VR-Symbol](Assets/QuestAirBridge.ico) ist im Quellpaket enthalten. Bei Änderungen erzeugt `pwsh -STA -File .\packaging\Build-Icon.ps1` die zehn Größen von 16 bis 256 Pixeln aus der [Zeichnung im Skript](Build-Icon.ps1). Für den normalen Build entfällt dieser Schritt.

[Build-Setup.ps1](Build-Setup.ps1) erzeugt mit [Inno Setup](QuestAirBridge.iss) die Datei `Quest-Air-Bridge-0.6.0-x64-Setup.exe`. Das Setup enthält die .NET-Laufzeit und die [Drittanbieterhinweise](../THIRD-PARTY-NOTICES.txt) zur QR-Bibliothek. Das Desktop-Symbol ist optional. Beim Standard-Build werden die Treiber separat bezogen.

Für die GUI ist ein neuer oder leerer Ordner auf einem lokalen, festen Laufwerk ohne Umleitung wählbar. Beide Setup-Varianten legen den ICS-Helfer, den separaten Treiberhelfer `AirBridge.DriverInstall.exe` und das Deinstallationsprogramm unter `%ProgramFiles%\Quest Air Bridge Desktop` ab. Vor einer erhöhten Freigabeprüfung gleicht die App ihren Pfad mit dem Inno-Eintrag `InstallLocation` in der 64-Bit-Ansicht von `HKLM` ab.

Die [Treiberinstallation](../docs/DRIVER.md#deutsch) beginnt erst auf Wunsch in der App über **☰ → Treiberhilfe → Treiber installieren …**. Bei genau einer DWA-F18 mit fehlendem oder älterem Treiber kann die App Realtek `1.27.831.2023` anbieten. Nach deiner Bestätigung benötigt der Installationshelfer Administratorrechte. Weder das Setup noch die App starten die EXE-Dateien aus dem Realtek-Paket direkt. Beim Entfernen der App bleibt ein in Windows installierter Treiber erhalten.

Ein Treiberupdate erfordert eine erfolgreiche Sicherung unter `%ProgramFiles%\Quest Air Bridge Driver Recovery`. Diese bleibt nach der Deinstallation erhalten. Die [Rücknahme](../docs/DRIVER.md#treiber-zurücksetzen) erfolgt separat über **☰ → Treiberhilfe → Zurücksetzen …**.

Der Startmenüeintrag **Quest Air Bridge (Desktop)** und die optionale Desktop-Verknüpfung verwenden `QuestAirBridge-Headset.ico` im Ordner des ICS-Helfers. Das Setup aktualisiert bestehende Verknüpfungen nur, wenn sie auf dieselbe Programmdatei zeigen und keine Startargumente enthalten.

Für die Desktop-Versionen 0.4.0 bis 0.4.3, 0.5.0 bis 0.5.25 und 0.6.0 bietet der [Assistent](../README.md#bestehende-installation-ändern) eine Aktualisierung oder Reparatur am bisherigen Ort, einen Ordnerwechsel mit separat bestätigter Deinstallation oder die reine Deinstallation an.

Bei der Deinstallation prüft der Assistent im ausführenden Benutzerkonto den Autostartwert `QuestAirBridge` unter `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Er entfernt ihn nur, wenn der vollständige Pfad in Anführungszeichen exakt zur deinstallierten EXE passt und als einziges Argument `--autostart` oder `--autostart-minimized` folgt. Die Fensterpräferenz bleibt erhalten.

## Optionales Offline-Setup mit lokaler Treiberkopie

Lege die zehn unveränderten Dateien des [Treiberpakets](../docs/DRIVER.md) im Projekt unter `drivers\DWA-F18-1.27.831.2023` ab. Verwende für diesen privaten Build nur eine Kopie, die du dafür verwenden darfst. Starte im Projektordner folgenden Befehl.

```powershell
pwsh -File .\packaging\Build-Setup.ps1 -IncludeLocalDriver
```

Der Prüfer gleicht Dateinamen, Größen und SHA-256-Prüfsummen ab. Fehlende, zusätzliche oder geänderte Dateien und Verzeichnisumleitungen brechen den Build ab. Es gibt keinen automatischen Treiberdownload. Das geprüfte Paket und `Quest-Air-Bridge-0.6.0-x64-Offline-Setup.exe` liegen in einem eigenen Ordner unter `packaging\out\Offline-Setup-*`.

Das Offline-Setup kopiert das Paket nach `drivers\DWA-F18-1.27.831.2023` im gewählten App-Ordner. Bei einer Reparatur ergänzt das Setup fehlende Dateien. Bei unerwarteten Dateien, abweichendem Inhalt oder Umleitungen im Paketordner bricht es ab.

Bei der [Auswahl des Pakets](../docs/DRIVER.md#paketquellen) haben der App-Ordner und der Windows-Treiberspeicher Vorrang. Alternativ kannst du einen lokalen Ordner auswählen oder den Abruf aus diesem GitHub-Projekt bestätigen, sofern das Paket dort veröffentlicht wurde.

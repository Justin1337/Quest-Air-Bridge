# Quest Air Bridge 0.4.3 bauen

Wer die App verwenden möchte, braucht nur das [klassische Windows-Setup](README.md#installation) und einen passenden DWA-F18-Treiber. Diese Anleitung richtet sich an Entwickler.

## Werkzeuge für den Build

- Windows x64, PowerShell 7 und [.NET SDK 10.0.405](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) gemäß [global.json](global.json)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php), lokal mit 6.5.4 und den Sprachdateien für Deutsch und Englisch geprüft
- Für den ersten Build werden die NuGet-Pakete und die .NET-Laufzeit für win-x64 benötigt. Es gibt keine Abhängigkeit vom Treiberpaket eines Drittanbieters.

## Tests und Installer

Im Projektstamm in einer normalen PowerShell ausführen.

```powershell
dotnet --version
dotnet run --project .\AirBridge.Tests -c Release
dotnet run --project .\AirBridge.UiTests -c Release
.\packaging\Build-Setup.ps1 -PassThru
```

Der [optionale Gerätetest](AirBridge.Tests/README.md) mit `--hardware` prüft die tatsächliche USB-Erkennung und Schnittstellenzuordnung. Er startet keinen Hotspot. Für aktuelle Ansichten aus der echten GUI mit Beispieldaten die Oberflächentests mit `-- --images .\docs\images` aufrufen.

Der [Build](packaging/Build-Setup.ps1) veröffentlicht zuerst den ICS-Lesehelfer. Dessen SHA-256 fließt als `IcsHelperHash` in den Build der Oberfläche ein. Beide enthalten ihre .NET-Laufzeit. Das [Inno-Skript](packaging/QuestAirBridge.iss) verpackt die beiden Programme, die nötigen WPF-Bibliotheken und das [VR-Symbol](packaging/Assets/QuestAirBridge.ico) für die Verknüpfungen. Die Ausgabe landet unter `packaging/out/Setup-…`. Ein anderer Compilerpfad lässt sich mit `-IsccPath` angeben. `-NoRestore` nur nach erfolgreicher Wiederherstellung für denselben Zieltyp verwenden. Nach jedem Update der eingebetteten Laufzeit neu bauen und testen.

Vor einer Veröffentlichung die SHA-256-Prüfsumme von `Quest-Air-Bridge-0.4.3-x64-Setup.exe` aus der Buildausgabe festhalten und den [Gerätetest](TESTSTAND.md) mit genau diesem Installer abschließen. Ein erneuter Build kann eine abweichende Prüfsumme erzeugen.

## Ausführung und Rückbau

Die GUI läuft mit normalen Benutzerrechten. Bei einer Neuinstallation ist ihr Ziel ein neuer oder leerer Ordner auf einem lokalen, festen Laufwerk ohne Pfadumleitung. Der ICS-Lesehelfer und das Deinstallationsprogramm liegen immer unter `%ProgramFiles%\Quest Air Bridge Desktop`.

Vor der UAC-Anforderung gleicht die [ICS-Prüfung](AirBridge.Core/ElevatedIcsProbe.cs) den GUI-Pfad mit `InstallLocation` im Inno-Deinstallationseintrag der 64-Bit-Ansicht von `HKLM` ab. Den Helfer prüft sie am festen Pfad anhand des eingebetteten SHA-256-Werts. Eine lose EXE aus dem Buildordner kann deshalb die erhöhte Prüfung nicht starten.

Für Änderungen die Sitzung stoppen, die App schließen und das [Setup erneut öffnen](README.md#bestehende-installation-ändern). Aktualisierung und Reparatur verwenden den bisherigen Ordner. Ein Ordnerwechsel erfordert vor der Neuinstallation die separat bestätigte Deinstallation. Zum Entfernen genügt die Option **Deinstallieren** oder **Einstellungen → Apps → Installierte Apps**. Die MSIX-Testinstallation bleibt eigenständig. Das Setup installiert weder Treiber noch Zertifikate.

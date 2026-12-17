# Quest Air Bridge 0.6.0 bauen

Führe alle Befehle im Projektstamm aus. Für die Installation gibt es eigene Anleitungen für [Windows](README.md#installation) und [Linux](linux/README.md#installation).

## Windows-Setup für x64

Du brauchst Windows x64, PowerShell 7, das in [global.json](global.json) festgelegte [.NET SDK 10.0.405](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) und [Inno Setup 6](https://jrsoftware.org/isinfo.php) mit den Sprachdateien für Deutsch und Englisch. Beim ersten Build lädt .NET die NuGet-Pakete und die Laufzeit für `win-x64`.

```powershell
pwsh -NoProfile -File .\packaging\Build-Setup.ps1
```

Das [Buildskript](packaging/Build-Setup.ps1) erstellt beide Hilfsprogramme, bettet ihre SHA-256-Prüfsummen in die App ein und verpackt alles mit der .NET-Laufzeit. Es gibt den Pfad zu `Quest-Air-Bridge-0.6.0-x64-Setup.exe` unter `packaging/out/` und die SHA-256-Prüfsumme aus. Liegt `ISCC.exe` außerhalb des Standardordners, gib den vollständigen Pfad mit `-IsccPath` an.

Das reguläre Setup enthält keine Treiber. Für ein [privates Offline-Setup](packaging/README.md#optionales-offline-setup-mit-lokaler-treiberkopie) lege die zehn unveränderten Treiberdateien unter `drivers\DWA-F18-1.27.831.2023` ab und ergänze den Befehl um `-IncludeLocalDriver`. Verwende nur eine Kopie, die du dafür nutzen darfst.

## Linux-Pakete

Für beide Formate genügt Python ab 3.10 mit der Standardbibliothek. Die [Laufzeitabhängigkeiten](linux/README.md#voraussetzungen) brauchst du erst zum Starten der App. Die folgenden Befehle verwenden eine Linux-Shell.

### Debian-Paket

```sh
python3 -B linux/build_deb.py --output publish
```

Das [Paketwerkzeug](linux/build_deb.py) erzeugt `publish/quest-air-bridge_0.6.0_all.deb` und gibt die SHA-256-Prüfsumme aus. Unter Windows funktioniert derselbe Befehl mit `python` anstelle von `python3`.

### Portable ZIP

Die ZIP verwendet dieselben Laufzeitdateien wie das Debian-Paket. Hinzu kommen `install.py` für den Menüeintrag, das große Programmsymbol und die Lizenz. Die 18 Dateien liegen gemeinsam im Ordner `Quest-Air-Bridge-0.6.0-Linux`.

```sh
python3 -B - <<'PY'
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo
from linux.build_deb import RUNTIME, _read

name = "Quest-Air-Bridge-0.6.0-Linux"
out = Path("publish") / (name + ".zip")
out.parent.mkdir(exist_ok=True)
with ZipFile(out, "w") as archive:
    for file in sorted((*RUNTIME, "install.py", "quest-256.png", "LICENSE")):
        entry = ZipInfo(f"{name}/{file}")
        entry.create_system = 3
        entry.external_attr = (0o100755 if file == "start.sh" else 0o100644) << 16
        archive.writestr(entry, _read(file), compress_type=ZIP_DEFLATED)
print(out)
PY
```

## Version und Lizenz

Die Windows-Version steht in [AirBridge.App.csproj](AirBridge.App/AirBridge.App.csproj), die Linux-Version in [start.sh](linux/start.sh). Bei einem Versionswechsel passe auch den ZIP-Namen und die unterstützten Vorgängerversionen in `ReadInstallation` im [Inno-Skript](packaging/QuestAirBridge.iss) an.

Behalte bei der Weitergabe den Urheberrechtsvermerk und die [MIT-Lizenz](LICENSE) bei. Das Windows-Setup enthält die [Drittanbieterhinweise](THIRD-PARTY-NOTICES.txt) zu `Net.Codecrete.QrCodeGenerator` 3.2.1. Beide Linux-Pakete enthalten die [Linux-Lizenzdatei](linux/LICENSE).

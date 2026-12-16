# Windows-Setup 0.4.3

[Anleitung auf Deutsch](../README.md#installation) · [Instructions in English](../README.en.md#installation)

**Der öffentliche Download ist nach dem [Quest-Test](../TESTSTAND.md) geplant.** Das klassische x64-Setup enthält die App und den ICS-Lesehelfer. Du benötigst weder ein Zertifikat noch PowerShell oder ein SDK. Prüfe vor dem Öffnen die Herkunft und die veröffentlichte SHA-256-Prüfsumme. Das Setup ist unsigniert. Brich ab, wenn SmartScreen den Start blockiert.

- **Installation** · Öffne `Quest-Air-Bridge-0.4.3-x64-Setup.exe` und bestätige die Windows-Administratorabfrage. Wähle für die Oberfläche einen neuen oder leeren Ordner ohne Umleitung auf einer lokalen Festplatte oder SSD. Das Desktop-Symbol ist optional. Öffne im Startmenü **Quest Air Bridge (Desktop)** mit dem VR-Headset. Das alte **Q** gehört zur separaten MSIX-App. Der ICS-Lesehelfer und das Deinstallationsprogramm bleiben unter `%ProgramFiles%\Quest Air Bridge Desktop`.
- **Änderungen** · Stoppe die Sitzung, schließe die App und öffne das Setup erneut. Es erkennt klassische Installationen von 0.4.0 bis 0.4.3. **Aktualisieren oder reparieren** behält den bisherigen Pfad. **Installationsordner wechseln** startet vor der Neuinstallation das reguläre Deinstallationsprogramm mit eigener Bestätigung.
- **Diagnose** · Öffne **☰ → Probleme erkennen**. Bei verweigertem Zugriff auf die Windows-Internetfreigaben kann die App die gesonderte Windows-Bestätigung für den Lesehelfer anfordern. Bei einer aktiven eigenen Sitzung wird die erwartete Freigabe nicht als Konflikt gewertet. Eine abgebrochene oder unzugängliche Prüfung wird als offen angezeigt.
- **Treiber** · [Treiberhilfe](DRIVER.md) mit optionalem Download und Hinweisen zur lokalen Sicherung.
- **Entfernen** · Wähle im Assistenten **Deinstallieren** oder entferne den klassischen Eintrag über **Einstellungen → Apps → Installierte Apps**. Die MSIX-Testversion 0.3.0.0 und ihre früheren Zertifikatseinträge bleiben separat erhalten.

## Veröffentlichung

Für die Veröffentlichung den geprüften Installer, dessen SHA-256, das bereinigte Quellarchiv und die Testergebnisse verwenden. Keine lokalen Treiberdateien, Testzertifikate, Schlüssel, Netzwerknamen, Diagnoseprotokolle oder alte Buildpakete aufnehmen. [Buildanleitung](../BUILD.md)

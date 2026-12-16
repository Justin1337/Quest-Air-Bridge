# Windows-Setup 0.4.3

- [Installation](../README.md#installation) · [Installation in English](../README.en.md#installation)
- [Voraussetzungen und Build](../BUILD.md)
- [Treiberbezug und lokale Sicherung](../docs/DRIVER.md)
- [Geprüfte Funktionen und offene Gerätetests](../TESTSTAND.md)

Das [VR-Symbol](Assets/QuestAirBridge.ico) ist im Quellpaket enthalten. Bei Änderungen erzeugt `pwsh -STA -File .\packaging\Build-Icon.ps1` die zehn Größen von 16 bis 256 Pixeln aus der [Zeichnung im Skript](Build-Icon.ps1). Für den normalen Build entfällt dieser Schritt.

[Build-Setup.ps1](Build-Setup.ps1) erzeugt mit [Inno Setup](QuestAirBridge.iss) die Datei `Quest-Air-Bridge-0.4.3-x64-Setup.exe` mit eigener .NET-Laufzeit und optionalem Desktop-Symbol. Das Setup enthält keine Treiber. Die frühere MSIX-App behält ihr Q im Startmenü.

Für die GUI ist ein neuer oder leerer Ordner auf einem lokalen, festen Laufwerk ohne Umleitung wählbar. Der ICS-Helfer und das Deinstallationsprogramm bleiben unter `%ProgramFiles%\Quest Air Bridge Desktop`. Vor einer erhöhten Freigabeprüfung gleicht die App ihren Pfad mit dem Inno-Eintrag `InstallLocation` in der 64-Bit-Ansicht von `HKLM` ab.

Der Startmenüeintrag **Quest Air Bridge (Desktop)** und die optionale Desktop-Verknüpfung verwenden `QuestAirBridge-VR.ico` im Ordner des ICS-Helfers. Das Setup aktualisiert bestehende Verknüpfungen nur, wenn sie auf dieselbe Programmdatei zeigen und keine Startargumente enthalten.

Für die klassischen Versionen 0.4.0 bis 0.4.3 bietet der [Assistent](../README.md#bestehende-installation-ändern) eine Aktualisierung oder Reparatur am bisherigen Ort, einen Ordnerwechsel mit separat bestätigter Deinstallation oder die reine Deinstallation an.

# Quest Air Bridge

**Deutsch** · [Read in English](README.en.md)

[Installation](#installation) · [WLAN einrichten](#wlan-einrichten) · [Menü](docs/images/menu.png) · [Treiber](docs/DRIVER.md#deutsch) · [Deinstallation](#deinstallation)

Quest Air Bridge baut unter Windows mit der D-Link DWA-F18 ein eigenes 5-GHz-WLAN für die Meta Quest auf. Der PC bleibt über seinen bisherigen LAN- oder WLAN-Adapter online. Für die Bildübertragung brauchst du zusätzlich eine Streaming-App auf dem PC und der Quest.

**Version 0.4.3 ist ein Vorabstand.** Die [Abnahme mit der Quest](TESTSTAND.md) steht noch aus. [Informationen zum Installer](docs/INSTALLER-STATUS.md)

![Quest Air Bridge mit Status links und WLAN-Eingabe rechts](docs/images/quest-air-bridge.png)

## Was du brauchst

- Einen x64-PC mit Windows 11 ab 24H2, eine DWA-F18 mit funktionierendem Treiber und eine separate Internetverbindung. Der Modus für ältere Windows-Versionen ist experimentell.
- Einen zweiten 5-GHz-WLAN-Adapter im PC, um das Signal zu prüfen. Dafür eignet sich auch die WLAN-Karte, über die der PC online ist. Bei Internet über LAN muss neben der DWA-F18 genau ein weiterer WLAN-Adapter erkennbar sein.
- USB 3 ist keine Voraussetzung. Die Streaming-Leistung im USB-2.0-Modus ist noch ungetestet.

## Installation

Mit funktionierendem Treiber genügt das klassische Setup. Du brauchst weder ein Zertifikat noch PowerShell oder ein SDK. Das VR-Headset ist das gemeinsame Symbol für Setup, Programmdatei und Titelleiste.

1. Prüfe die Herkunft von `Quest-Air-Bridge-0.4.3-x64-Setup.exe` und vergleiche die SHA-256-Prüfsumme mit der veröffentlichten Angabe. Das Setup ist unsigniert. Falls Windows SmartScreen den Start blockiert, brich ab.
2. Öffne das Setup per Doppelklick und bestätige die Windows-Administratorabfrage. Wähle für die App einen neuen oder leeren Ordner auf einer lokalen Festplatte oder SSD. Netzlaufwerke, Laufwerkswurzeln und umgeleitete Ordner sind ausgeschlossen. Ein Desktop-Symbol ist optional.
3. Öffne **Quest Air Bridge (Desktop)** im Startmenü. Die App läuft mit normalen Benutzerrechten. Deutsch ist voreingestellt. **EN** und **DE** wechseln die Sprache.

Der Helfer für die Freigabeprüfung und das Deinstallationsprogramm bleiben immer unter `%ProgramFiles%\Quest Air Bridge Desktop`. Das alte **Q** im Startmenü gehört zur separaten MSIX-Version `0.3.0`. Schließe sie und öffne **Quest Air Bridge (Desktop)** mit dem VR-Headset.

### Bestehende Installation ändern

Stoppe die Sitzung, schließe die App und öffne das Setup erneut. Der Assistent erkennt die klassischen Versionen 0.4.0 bis 0.4.3 und bietet drei Möglichkeiten.

- **Aktualisieren oder reparieren** behält den bisherigen Installationsordner bei. Das Setup aktualisiert passende Verknüpfungen im Startmenü und bei gewähltem Desktop-Symbol auch auf dem Desktop. Beide verwenden eine eigene Symboldatei.
- **Installationsordner wechseln** lässt dich zuerst einen neuen Ordner wählen. Bestätige den Wechsel und anschließend die reguläre Deinstallation. Danach installiert der Assistent die App am neuen Ort.
- **Deinstallieren** entfernt die klassische Version ohne Neuinstallation.

## WLAN einrichten

**Windows 11 ab 24H2** · Schließe die DWA-F18 an und wähle in der App einen eindeutigen WLAN-Namen und ein Passwort für diese Sitzung. Die App speichert das Passwort nicht in einer Datei. **Kopieren** legt es in die Windows-Zwischenablage.

**Ältere Windows-Versionen ab Windows 10 Version 2004 (x64)** · Der Kompatibilitätsmodus ist ungetestet. Öffne über den Link in der App **Mobiler Hotspot** in den Windows-Einstellungen. Lass den Hotspot ausgeschaltet. Lege Namen und Passwort fest und wähle als Netzwerkband **5 GHz**. Gib in der App exakt denselben Namen ein. Verwende auf der Quest das Windows-Hotspotpasswort. Die App liest es nicht aus und überschreibt das Profil nicht. Wenn Windows das Funkband nicht festlegen oder melden kann, ist dieser Modus nicht nutzbar.

1. Wähle **Starten**. Das WLAN-Symbol ist im Ruhezustand und beim Start **rot**. Es wird **grün**, sobald die App die DWA-F18 als Sender und das 5-GHz-Signal bestätigt hat.
2. Verbinde die Quest mit dem angezeigten WLAN. Prüfe, ob sie eine IP-Adresse erhält und den PC lokal erreicht. Öffne dann die Streaming-App.
3. Während der Sitzung zeigt **↑** die gesendete und **↓** die empfangene Datenrate der Hotspot-Schnittstelle am PC in Mbit/s. Die Werte sagen nichts über die Latenz oder den Durchsatz bis zur Quest aus.
4. Wähle **Stoppen**, wenn du fertig bist.

![Der PC bleibt online und nutzt die DWA-F18 für das WLAN zur Quest](docs/images/netzwerk-schema.svg)

## Hilfe und Details

Öffne das [Menü](docs/images/menu.png) über **☰**. **Probleme erkennen** zeigt mögliche Ursachen und Lösungsschritte. Die Diagnose ändert weder Netzwerk, Firewall, Freigaben, Dienste noch Treiber. Für die Prüfung bestehender Internetfreigaben (ICS) kann Windows beim Start oder bei der Diagnose separat Administratorrechte anfordern.

Mit **Tab** wechselst du zwischen den Bedienelementen. Am Menüknopf zeigt ein weißer Rahmen den Tastaturfokus an. Nach einem Mausklick verschwindet er.

- **Treiber** · Behalte einen funktionierenden Treiber. Falls er fehlt, prüfe **Optionale Windows-Updates**. **Treiber herunterladen …** lädt nach deiner Bestätigung zehn Dateien aus einem festgelegten GitHub-Stand von AlanBacker. Die App prüft Größe und SHA-256 vor dem Speichern. Die [Installation im Geräte-Manager](docs/DRIVER.md#deutsch) erfolgt manuell.
- **WLAN-Zugriff** · [Windows kann die Standortfreigabe verlangen](https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes), weil WLAN-Daten Rückschlüsse auf den Standort erlauben. Die App fragt keine Koordinaten ab.
- **PC-Internet** · Die App prüft die Route zu `1.1.1.1` sowie DNS und HTTPS für `www.microsoft.com`. Bei einem Routenwechsel oder einer fehlgeschlagenen Prüfung versucht sie, ihre eigene Sitzung zu beenden. Auch eine blockierte Testadresse kann einen Stopp auslösen.

## Deinstallation

Wähle **Stoppen** und schließe die App. Du kannst **Quest Air Bridge 0.4.3 (x64)** auch über **Windows-Einstellungen → Apps → Installierte Apps** entfernen. Auf Windows 10 heißt die Liste **Apps & Features**.

## Herkunft und Lizenz

Als technische Referenz diente [VR-AirBridge-Hotspot von AlanBacker](https://github.com/AlanBacker/VR-AirBridge-Hotspot). Das [Originalsetup v1.0.4](https://github.com/AlanBacker/VR-AirBridge-Hotspot/releases/tag/v1.0.4) installiert das ursprüngliche Projekt. [UPSTREAM.md](UPSTREAM.md) dokumentiert Herkunft und Lizenz.

[MIT-Lizenz](LICENSE) · [Build](BUILD.md) · [Tests](AirBridge.Tests/RESULTS.md) · [Gerätetest](TESTSTAND.md)

# Quest Air Bridge

**Für Windows und Linux**

**Downloads** · [Windows-Setup (x64)](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-x64-Setup.exe) · [Linux-Paket (.deb)](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) · [Linux (portable ZIP)](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip)

**Deutsch** · [English](README.en.md) · [Version 0.6.0](https://github.com/Justin1337/Quest-Air-Bridge/releases/tag/v0.6.0) · [SHA-256-Prüfsummen](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt)

Mit der D-Link DWA-F18 verbindest du deinen PC und eine Meta Quest über ein eigenes 5-GHz-WLAN. Über einen zweiten LAN- oder WLAN-Adapter bleibt dein PC online. Für die Bildübertragung brauchst du zusätzlich eine Streaming-App auf dem PC und der Quest.

[Windows installieren](#installation) · [Windows-Treiber](docs/DRIVER.md#deutsch) · [Linux installieren](linux/README.md) · [Hilfe für Linux](linux/README.md#wenn-der-start-nicht-gelingt)

![Quest Air Bridge mit Verbindungsstatus und WLAN-Einstellungen](docs/images/quest-air-bridge.png)

## Linux

Wir empfehlen **Ubuntu 26.04 LTS** für die DWA-F18. Schließe den Stick direkt an den PC an. Wenn der PC online bleiben soll, nutze dafür Ethernet oder einen zweiten WLAN-Adapter.

| Dein System | Download und Anleitung |
| --- | --- |
| Ubuntu, Debian oder Linux Mint auf Ubuntu-Basis | [Debian-Paket installieren](linux/README.md#empfohlenes-debian-paket) |
| Fedora, Arch Linux, openSUSE oder ein anderer Linux-Desktop mit NetworkManager und GTK 3 | [Portable ZIP einrichten](linux/README.md#portable-zip) |

**Schnellstart für Ubuntu, Debian und Mint**

1. Lade das [Debian-Paket](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) herunter und [prüfe die Datei](linux/README.md#empfohlenes-debian-paket).
2. Öffne im Dateimanager den Ordner mit der Datei. Klicke mit der rechten Maustaste auf eine freie Stelle und wähle **Im Terminal öffnen**.
3. Führe diesen Befehl aus und bestätige die Installation.

```sh
sudo apt install ./quest-air-bridge_0.6.0_all.deb
```

Öffne **Quest Air Bridge** im Anwendungsmenü. Klicke auf **Starten** und verbinde die Quest mit dem angezeigten WLAN, sobald **Air Bridge aktiv** erscheint. Bei fehlendem Adapter hilft die [Treiberprüfung](linux/README.md#treiber-prüfen).

## Windows

[WLAN einrichten](#wlan-einrichten) · [QR-Code](#wlan-qr-code) · [Datenverlauf](#datenverlauf) · [Leistungsmodus](#leistungsmodus) · [Menü](docs/images/menu.png) · [Deinstallation](#deinstallation)

### Was du brauchst

- Einen x64-PC mit Windows 11 ab 24H2, eine DWA-F18 mit funktionierendem Treiber und eine separate Internetverbindung. Unter Windows 10 ab Version 2004 und Windows 11 vor 24H2 benötigt der [Kompatibilitätsmodus](#wlan-einrichten) ein Windows-Hotspotprofil mit festem 5-GHz-Band.
- Einen zweiten 5-GHz-WLAN-Adapter im PC, um das Signal zu prüfen. Dafür eignet sich auch die WLAN-Karte, über die der PC online ist. Bei Internet über LAN muss neben der DWA-F18 genau ein weiterer WLAN-Adapter erkennbar sein.
- Auch ein USB-2.0-Anschluss ist möglich. Der verfügbare Durchsatz kann die Streaming-Qualität begrenzen.

## Installation

Das [Windows-Setup](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-x64-Setup.exe) enthält die App, die .NET-Laufzeit und den Helfer zur Treiberinstallation. Für die Installation brauchst du weder ein eigenes Zertifikat noch PowerShell oder ein SDK. Falls der Realtek-Treiber fehlt, brauchst du die Treiberdateien separat. [Treiberquellen und Rücknahme](docs/DRIVER.md#deutsch) · [Selbst bauen](BUILD.md)

1. Lade das Setup aus dem oben verlinkten GitHub-Release herunter. Öffne im Download-Ordner ein Terminal und führe `certutil -hashfile Quest-Air-Bridge-0.6.0-x64-Setup.exe SHA256` aus. Fahre nur fort, wenn der Wert mit dem Eintrag für das Setup in [SHA256SUMS.txt](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt) übereinstimmt. Das Setup ist unsigniert. Falls Windows SmartScreen den Start blockiert, brich ab.
2. Öffne das Setup per Doppelklick. Bestätige die Windows-Administratorabfrage und wähle im Sprachdialog **Deutsch** oder **English**. Wähle für die App einen neuen oder leeren Ordner auf einer lokalen Festplatte oder SSD. Netzlaufwerke, Laufwerkswurzeln und umgeleitete Ordner sind ausgeschlossen. Ein Desktop-Symbol ist optional.
3. Für den direkten Start setze auf der letzten Seite den Haken bei **Quest Air Bridge jetzt starten** und klicke auf **Fertigstellen**. Du kannst die App auch später über **Quest Air Bridge (Desktop)** im Startmenü öffnen. Deutsch ist voreingestellt. **EN** und **DE** wechseln die Sprache.
4. **Falls der Treiber fehlt oder veraltet ist**, schließe genau eine DWA-F18 an und wähle **☰ → Treiberhilfe → Treiber installieren …**. Die App prüft die installierte Version. Sie bietet Realtek `1.27.831.2023` nur bei fehlendem oder älterem Treiber an. Bestätige die Installation in der App und anschließend die Windows-Administratorabfrage. [Treiberanleitung](docs/DRIVER.md#deutsch)

Die Helfer für Treiberinstallation und Freigabeprüfung sowie das Deinstallationsprogramm liegen unter `%ProgramFiles%\Quest Air Bridge Desktop`. Falls du zwei Startmenüeinträge siehst, wähle den mit dem VR-Headset.

### Bestehende Installation ändern

Stoppe die Sitzung, schließe die App und öffne das Setup derselben oder einer neueren Version. Erkennt der Assistent deine Desktop-Installation, bietet er drei Möglichkeiten.

- **Aktualisieren oder reparieren** behält den bisherigen Installationsordner bei. Das Setup aktualisiert passende Verknüpfungen im Startmenü und bei gewähltem Desktop-Symbol auch auf dem Desktop. Ohne Haken bleibt ein vorhandenes Desktop-Symbol unverändert. Beide Verknüpfungen verwenden `QuestAirBridge-Headset.ico`.
- **Installationsordner wechseln** lässt dich zuerst einen neuen Ordner wählen. Bestätige den Wechsel und anschließend die reguläre Deinstallation. Danach installiert der Assistent die App am neuen Ort.
- **Deinstallieren** entfernt die klassische Version ohne Neuinstallation.

## WLAN einrichten

Beim Öffnen liest die App die Gerätedaten und die lokale Route. Die erste Anzeige bestätigt noch keinen Internetzugang. **Erneut prüfen** führt die vollständige Diagnose aus. **Starten** prüft Verbindung, Freigaben und Funk unabhängig von der Vorschau.

**Windows 11 ab 24H2** · Schließe die DWA-F18 an und wähle in der App einen eindeutigen WLAN-Namen und ein Passwort für diese Sitzung. Die App speichert das Passwort nicht in einer Datei. **Kopieren** legt es in die Windows-Zwischenablage.

Mit **Passwort zeigen** kannst du das Passwort ablesen. **Esc** verdeckt es sofort. Das passiert auch nach einer Minute ohne Eingabe, beim Kopieren, beim Öffnen des Menüs und beim Fenster- oder Sprachwechsel. Während die Air Bridge läuft, kannst du den Namen und das eingeblendete Passwort markieren. Änderungen sind nach dem Stoppen wieder möglich.

**Ältere Windows-Versionen ab Windows 10 Version 2004 (x64)** · Öffne im Kompatibilitätsmodus über den Link in der App **Mobiler Hotspot** in den Windows-Einstellungen. Lass den Hotspot ausgeschaltet. Lege Namen und Passwort fest und wähle als Netzwerkband **5 GHz**. Gib in der App exakt denselben Namen ein. Verwende auf der Quest das Windows-Hotspotpasswort. Die App liest es nicht aus und überschreibt das Profil nicht. Wenn Windows das Funkband nicht festlegen oder melden kann, ist dieser Modus nicht nutzbar.

1. Wähle **Starten**. Das WLAN-Symbol ist im Ruhezustand und beim Start **rot**. Es wird **grün**, sobald die App die DWA-F18 als Sender und das 5-GHz-Signal bestätigt hat.
2. Wähle auf der Quest das angezeigte WLAN und gib das Passwort ein oder nutze den [QR-Code](#wlan-qr-code). Prüfe, ob sie eine IP-Adresse erhält und den PC lokal erreicht. Öffne dann die Streaming-App.
3. Öffne bei Bedarf den [Datenverlauf](#datenverlauf), um die Sende- und Empfangsraten des PCs zu sehen.
4. Wähle **Stoppen**, wenn du fertig bist.

**Stoppen** funktioniert auch während der Startvorbereitung und bei **Erneut prüfen**. Wenn Windows den Start bereits bearbeitet, wartet die App auf die Antwort und beendet nur eine bestätigte eigene Sitzung. Lass das Fenster dafür geöffnet.

![Der PC bleibt online und nutzt die DWA-F18 für das WLAN zur Quest](docs/images/netzwerk-schema.svg)

**Vor dem Standby** möglichst **Stoppen** wählen. Geht der PC während des Betriebs in den Standby, blendet die App den QR-Code und die Datenrate aus und fordert die Rücknahme des Leistungsmodus an. Beim Aufwachen prüft sie die Verbindung neu. Ein noch aktiver Hotspot kann inzwischen zu einer anderen App gehören. Bei **Hotspot unklar** prüfe **Windows-Einstellungen → Netzwerk und Internet → Mobiler Hotspot**. Wenn der Hotspot aus ist, wähle **Erneut prüfen**.

## WLAN-QR-Code

Ab Windows 11 24H2 kannst du bei einer aktiven, von der App gestarteten Sitzung **☰ → WLAN-QR-Code** wählen. Scanne den Code mit einem Gerät, das WLAN-QR-Codes unterstützt. Ohne Scanner oder im Kompatibilitätsmodus wählst du das WLAN auf der Quest und gibst das Passwort manuell ein.

Halte den gesamten Code samt weißem Rand im Kamerabild. Falls der Scanner ihn nicht erkennt, vergrößere das App-Fenster. Der Code passt sich der Fenstergröße und der Skalierung des Monitors an.

WLAN-Namen dürfen bis zu 32 Byte lang sein. Umlaute und Emoji benötigen mehrere Byte pro Zeichen. Der QR-Code kennzeichnet solche Namen als UTF-8. Prüfe vor dem Verbinden, ob der Scanner den angezeigten Namen richtig übernommen hat.

**Der Code enthält dein WLAN-Passwort.** Die App erzeugt ihn lokal im Arbeitsspeicher und sendet ihn nicht übers Netzwerk. Er verschwindet nach 60 Sekunden, beim Fensterwechsel oder am Sitzungsende. Mit **Code ausblenden** schließt du ihn sofort.

## Datenverlauf

**☰ → Datenverlauf** ist verfügbar, sobald die App die aktive Sitzung bestätigt hat. **↑ PC sendet** und **↓ PC empfängt** zeigen die Datenraten in Mbit/s für alle Geräte am Hotspot zusammen.

- Die große Zahl zeigt die aktuelle Datenrate aus dem letzten Messintervall.
- **Ø** zeigt den Durchschnitt aus bis zu 15 Messintervallen. Längere Intervalle zählen entsprechend stärker.
- **Geräte** zeigt die zuletzt bekannte Anzahl verbundener Geräte. Die App fragt sie etwa alle 20 Sekunden ab.
- **Paketfehler** und **Verworfen** summieren die Windows-Zähler des virtuellen Adapters in beiden Richtungen für den angezeigten Zeitraum. Bei einer Messlücke oder einem zurückgesetzten Zähler steht dort ein Strich. Auch bei null Fehlern können Daten auf dem Funkweg verloren gehen oder zu spät ankommen. Die App sendet dafür keine Testpakete.

**Gelbe Bereiche** markieren Messlücken. Wenn Windows vorübergehend keine Zähler liefert, zeigt die App einen Strich, bis wieder zwei gültige Werte vorliegen. Diese Zeit zählt nicht zum Durchschnitt. Gemessene Nullwerte zählen mit.

Bleibt eine Messung länger als zehn Sekunden aus, blendet die App die alte Datenrate und den Verlauf aus. Die Messpause allein schaltet den Hotspot nicht ab. Nach einer solchen Pause oder einem Senderwechsel beginnt der Verlauf neu.

Wenn beim letzten Abgleich kein Gerät verbunden war, erinnert dich die App an die WLAN-Auswahl auf der Quest. Bei verbundenen Geräten meldet sie eine Datenpause ab sechs Sekunden über mehrere Messungen. Die Sitzung läuft weiter.

Die Anzeige nutzt die vorhandenen Zähler der Hotspot-Schnittstelle. Sie löst keine zusätzlichen Pings oder WLAN-Scans aus und berechnet keine Latenz. [Vorschau mit Beispieldaten](docs/images/traffic.png)

## Kurzmenü und Autostart

Minimiere das Fenster und klicke auf das **Headset-Symbol** neben der Windows-Uhr. Falls es ausgeblendet ist, klicke zuerst auf den Pfeil neben der Uhr. Bei offenem Hauptfenster holt das Symbol die App nach vorn.

Du kannst im Kurzmenü mehrere Einstellungen nacheinander ändern und die Air Bridge starten oder stoppen. Ein Klick außerhalb, **Esc** oder **Fenster wiederherstellen** schließt das Menü.

![Kurzmenü bei aktiver Air Bridge und minimiertem Fenster](docs/images/tray.png)

Im Kurzmenü und beim Zeigen auf das Headset siehst du die zuletzt bestätigte Gerätezahl. Die App aktualisiert sie bei der regulären Verbindungsprüfung, normalerweise alle 20 Sekunden. **0 Geräte** bedeutet, dass niemand verbunden ist. **Geräte –** bedeutet, dass Windows keine Zahl geliefert hat. Bei einem Signalverlust verschwindet die Zahl bis zur erneuten Bestätigung.

- **Minimieren** blendet das Hauptfenster aus. Die Verbindung und die Messung der Datenrate laufen weiter. **Fenster wiederherstellen**, ein Doppelklick auf das Headset oder das erneute Öffnen der App holt das Fenster mit dem neuesten Messwert zurück. Ist ein Monitor inzwischen getrennt, prüft die App, ob du die Titelleiste noch erreichen kannst.
- **Mit Windows starten** ist anfangs aus und gilt für dein Benutzerkonto. Wähle **Normal** oder **Minimiert**. Beim Aus- und Wiedereinschalten bleibt die Wahl erhalten. Die Anmeldung startet nur die App. Hotspot und Leistungsmodus schaltest du selbst ein.
- **Wenn die Taskleiste noch lädt**, wartet die App beim minimierten Start einige Sekunden auf das Headset-Symbol. Bleibt es unerreichbar, erscheint das Hauptfenster, ohne den Fokus vom Spiel zu holen.
- **Stoppen und beenden** und das **×** beenden die eigene Sitzung. Falls Windows den Stopp nicht bestätigt, erscheint das Hauptfenster zur Kontrolle.

Mit **Tab** wechselst du im Kurzmenü zwischen den Einträgen. Die **Leertaste** betätigt den markierten Schalter. **Esc** schließt nur das Kurzmenü. Ist der Autostart nicht lesbar oder durch eine andere Installation belegt, zeigt das Menü einen Hinweis und lässt den Eintrag unverändert. Prüfe nach einem Wechsel des Installationsordners, ob du **Mit Windows starten** wieder einschalten musst.

## Leistungsmodus

**Leistungsmodus** ist standardmäßig aus. Der Schalter im Kurzmenü und unter **☰** wirkt sofort, auch vor dem WLAN-Start. Der Stromverbrauch kann steigen.

**Für virtuelle Monitore** öffne **☰ → Hilfe & Details**, setze den Haken bei **Desktop-Arbeit** und schalte dann den Leistungsmodus ein. Das funktioniert auch ohne Spiel. Zum Wechseln schaltest du den Modus kurz aus. Die Auswahl gilt bis zum Schließen der App.

Dieses Profil berücksichtigt nur Mixed Reality Link, Meta Remote Desktop und Virtual Desktop Streamer an den unterstützten Windows-Installationsorten. Es hebt die Priorität von „Normal“ auf „Höher als normal“ an. Bereits höher priorisierte Prozesse, Spiele und andere Programme bleiben unverändert. Der Zähler zeigt nur tatsächlich angehobene Prioritäten an. Die Energieplanregeln gelten für beide Profile.

Kann Windows den Sender kurzzeitig nicht bestätigen, wechselt das WLAN-Symbol auf Rot. QR-Code und Datenrate verschwinden. Die App prüft einmal nach. War die Internetprüfung gerade erfolgreich, prüft sie nach 200 Millisekunden nur den lokalen Sender, den Adapter und die Route. Bestätigt die Prüfung die laufende Sitzung, bleibt der Leistungsmodus eingeschaltet. Andernfalls stellt die App die vorherigen Einstellungen wieder her. Du kannst den Modus jederzeit ausschalten.

- **Energieplan** · Im Netzbetrieb kann die App einen bereits vorhandenen Plan **Ultimative Leistung** aktivieren. Wenn du das Netzteil abziehst, nimmt die App ihren Planwechsel bei der nächsten Prüfung zurück. Möchtest du den Plan nach dem Einstecken wieder nutzen, schalte den Leistungsmodus aus und erneut ein.
- **Planstatus** · Unter **☰ → Leistungsmodus** siehst du, ob der Plan aktiv ist. Du kannst den Hinweis auch im Kurzmenü lesen, wenn du den Mauszeiger über den Schalter bewegst. Die App unterscheidet zwischen fehlender Netzstrombestätigung, einem fehlenden passenden Plan, einem Wechsel außerhalb der App und einem Fehler beim Lesen oder Umschalten. Eine eigene Planwahl in Windows bleibt erhalten.
- **Standardprofil** · Die App kann Steam, SteamVR, den Meta-VR-Server, Virtual Desktop Streamer und ALVR Dashboard bevorzugen. Das gilt auch für Spiele aus `steamapps\common`, die im Vordergrund laufen. Im Hintergrund kann sie die Priorität von Steam WebHelper, Epic WebHelper und OneDrive Standalone Updater senken. Sie verwendet keine Echtzeitpriorität und garantiert keine bestimmte Latenz. [Programmliste und Auswahlregeln](AirBridge.Core/PerformanceTuning.cs)

Im Standardprofil prüft die App etwa alle acht Sekunden, welches Fenster aktiv ist. Wechselst du vom Spiel zu einer anderen App, gibt sie die erhöhte Spielpriorität beim nächsten Durchlauf wieder frei. Die Streaming-Programme bleiben bevorzugt. Eine zwischenzeitlich von dir geänderte Priorität behält die App für diesen Prozess bei.

Beim Ausschalten, Stoppen und Schließen stellt ein separater Prozess die ursprünglichen Einstellungen wieder her. Ein orangefarbener Hinweis erscheint nur bei offener Rücknahme. Klicke dann erneut auf den Schalter, um die Rücknahme zu wiederholen. Die App versucht es auch beim nächsten Start. Nach erfolgreicher Rücknahme kannst du den Modus wieder einschalten.

## Hilfe und Details

Öffne das [Menü](docs/images/menu.png) über **☰**. **Probleme erkennen** zeigt mögliche Ursachen und Lösungsschritte. Die Diagnose ändert weder Netzwerk, Firewall, Freigaben, Dienste noch Treiber. Für die Prüfung bestehender Internetfreigaben (ICS) kann Windows beim Start oder bei der Diagnose separat Administratorrechte anfordern.

Mit **☰ → Probleme erkennen → Kurzbericht** öffnest du die [Vorschau](docs/images/report.png). Sie enthält die App-Version und vorformulierte, anonymisierte Befunde. Kennungen, WLAN-Namen, Adressen und Rohmeldungen bleiben außen vor. Erst mit **Kopieren** legst du den Bericht in die Windows-Zwischenablage. Die App versendet ihn nicht automatisch.

Mit **Tab** wechselst du zwischen den sichtbaren Bedienelementen. **Esc** schließt zuerst den QR-Code oder Datenverlauf und danach das Menü. Am Menüknopf zeigt ein weißer Rahmen den Tastaturfokus an. Nach einem Mausklick verschwindet er.

- **Treiberhilfe** · Stoppe die Air Bridge vor der [Treiberinstallation](docs/DRIVER.md#deutsch). Die App sucht das Paket im App-Ordner und im Windows-Treiberspeicher. Alternativ kannst du einen lokalen Ordner auswählen oder dem Download aus diesem GitHub-Projekt zustimmen. Ist das Paket dort nicht verfügbar, prüfe **Optionale Windows-Updates**. **Ordner prüfen …** kontrolliert alle zehn Dateien, ohne etwas zu ändern.
- **[Treiber zurücksetzen](docs/DRIVER.md#treiber-zurücksetzen)** · Vor einem Update sichert die App den bisherigen Treiber. Meldet Windows nach einem abgebrochenen Update Code 28 und ist der DWA-F18 kein Treiber mehr zugewiesen, wähle zuerst **☰ → Treiberhilfe → Zurücksetzen …**. War schon vor der Erstinstallation kein Treiber zugewiesen, löst die Rücknahme nur die Zuordnung. Windows kann den Treiber erneut zuweisen.
- **WLAN-Zugriff** · [Windows kann die Standortfreigabe verlangen](https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes), weil WLAN-Daten Rückschlüsse auf den Standort erlauben. Die App fragt keine Koordinaten ab.
- **Hotspot schaltet sich in Pausen aus** · Öffne **Probleme erkennen**, solange die Air Bridge aktiv und kein Gerät verbunden ist. Wenn Windows die Einstellung meldet, siehst du, ob die [automatische Abschaltung](https://learn.microsoft.com/en-us/uwp/api/windows.networking.networkoperators.networkoperatortetheringmanager.isnoconnectionstimeoutenabled?view=winrt-26100) eingeschaltet ist. Windows kann den Hotspot fünf Minuten nach dem Trennen des letzten Geräts ausschalten. Die App ändert diese Einstellung nicht.
- **PC-Internet** · Die App prüft die Route zu `1.1.1.1` sowie DNS und HTTPS für `www.microsoft.com`. Fehlt während der automatischen Prüfung das Windows-Internetprofil oder gibt es eine vorübergehende DNS- oder HTTPS-Störung, prüft die App bei unveränderter Route und aktivem Sender einmal kurz nach. Bei einem Routenwechsel oder anhaltendem Fehler versucht sie, die eigene Sitzung zu beenden.

## Deinstallation

Wähle **Stoppen** und schließe die App. Öffne **Windows-Einstellungen → Apps → Installierte Apps** und suche nach **Quest Air Bridge**. Wähle den Eintrag mit deiner Versionsnummer und dem Zusatz **(x64)**. Auf Windows 10 heißt die Liste **Apps & Features**. Der installierte DWA-F18-Treiber und die lokale Treibersicherung bleiben erhalten.

## Herkunft und Lizenz

Als technische Referenz diente [VR-AirBridge-Hotspot von AlanBacker](https://github.com/AlanBacker/VR-AirBridge-Hotspot). Das [Originalsetup v1.0.4](https://github.com/AlanBacker/VR-AirBridge-Hotspot/releases/tag/v1.0.4) installiert das ursprüngliche Projekt. [UPSTREAM.md](UPSTREAM.md) dokumentiert Herkunft und Lizenz.

[MIT-Lizenz](LICENSE) · [Drittanbieterhinweise](THIRD-PARTY-NOTICES.txt) · [Build](BUILD.md)

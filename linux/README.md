# Quest Air Bridge für Linux

[**Debian-Paket (.deb)**](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) · [**Portable ZIP**](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip) · [SHA-256-Prüfsummen](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt)

[English](README.en.md) · [Quest Air Bridge auf GitHub](https://github.com/Justin1337/Quest-Air-Bridge)

Die D-Link DWA-F18 verbindet den PC und ein Headset über ein eigenes 5-GHz-WLAN. Zum Streamen brauchst du zusätzlich eine passende Anwendung auf beiden Geräten. Die Oberfläche startet auf Deutsch. Oben rechts kannst du auf Englisch umschalten.

## Installation

**Ubuntu 26.04 LTS** ist unsere Empfehlung für die DWA-F18. Wähle eine der beiden Varianten. Die Dateien „Source code“ auf GitHub brauchst du für die Installation nicht.

| Dein System | Passende Variante |
| --- | --- |
| Ubuntu, Debian oder Linux Mint auf Ubuntu-Basis | [Debian-Paket](#empfohlenes-debian-paket) mit automatischer Installation der benötigten Pakete über APT |
| Fedora, Arch Linux, openSUSE oder ein anderer Linux-Desktop | [Portable ZIP](#portable-zip) mit separat installierten [Voraussetzungen](#voraussetzungen) |

**Vor dem Start** · Schließe eine DWA-F18 direkt am PC an. Halte den Stick für die Quest frei. Für den Internetzugang des PCs und zum Nachladen von Paketen eignen sich Ethernet oder ein zweiter WLAN-Adapter. Der 5-GHz-Treiber und die Firmware kommen von deiner Distribution.

### Empfohlenes Debian-Paket

**1. Datei herunterladen**

Lade [quest-air-bridge_0.6.0_all.deb](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) herunter. Lass die Datei unverändert. Falls du schon die ZIP-Version nutzt, [entferne zuerst deren Menüeintrag und Autostart](#entfernen).

**2. Terminal im richtigen Ordner öffnen**

Öffne im Dateimanager den Ordner, in dem die Datei liegt. Klicke mit der rechten Maustaste auf eine freie Stelle und wähle **Im Terminal öffnen**. Liegt die Datei im üblichen Ordner `Downloads`, kannst du auch ein Terminal öffnen und `cd ~/Downloads` eingeben.

**3. Download prüfen**

Kopiere die ganze Zeile ins Terminal und drücke die Eingabetaste. Sie prüft die Datei gegen die [veröffentlichte SHA-256-Summe](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt) für Version 0.6.0.

```sh
echo '488092dffcd25d5bad57419ce42e435b37132a9693cf233fd649b2611c41abc4  quest-air-bridge_0.6.0_all.deb' | sha256sum -c -
```

Fahre nur bei **OK** fort. Wird die Datei nicht gefunden, prüfe Ordner und Dateinamen. Bei einer falschen Prüfsumme lade die Datei erneut herunter.

**4. Installieren**

```sh
sudo apt install ./quest-air-bridge_0.6.0_all.deb
```

Lass das `./` vor dem Dateinamen stehen. Gib bei der Abfrage dein Linux-Passwort ein. Dabei erscheinen normalerweise keine Zeichen. Prüfe die Paketliste und bestätige die Installation. APT braucht Internetzugang, wenn es Pakete nachladen muss. Dazu kann auch `python3-qrcode` für den optionalen WLAN-QR-Code gehören.

**5. App öffnen**

Öffne **Quest Air Bridge** im Anwendungsmenü oder gib `quest-air-bridge` im Terminal ein. Starte die App ohne `sudo`. Mit `quest-air-bridge --version` kannst du die Installation prüfen. Die Ausgabe für diesen Download lautet `Quest Air Bridge 0.6.0`.

[Weiter zur Verbindung mit der Quest](#verbinden) · [Hilfe bei Problemen](#wenn-der-start-nicht-gelingt)

### Portable ZIP

**1. Pakete bereitstellen**

Die ZIP läuft direkt aus dem entpackten Ordner. Installiere zuerst die [benötigten Pakete](#voraussetzungen) über die Paketverwaltung deiner Distribution. Unter Ubuntu, Debian und Linux Mint auf Ubuntu-Basis kannst du dafür folgenden Befehl verwenden.

```sh
sudo apt install python3 python3-gi gir1.2-gtk-3.0 gir1.2-gdkpixbuf-2.0 librsvg2-common iw iproute2 network-manager wpasupplicant dnsmasq-base python3-qrcode
```

**2. Herunterladen und prüfen**

Lade [Quest-Air-Bridge-0.6.0-Linux.zip](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip) herunter. Klicke im Ordner mit der ZIP mit der rechten Maustaste auf eine freie Stelle, wähle **Im Terminal öffnen** und prüfe die Datei.

```sh
echo '97d442ccb20cca24f0d2c818f6091966225f81b2e49357e9bb313c289a8e2e9c  Quest-Air-Bridge-0.6.0-Linux.zip' | sha256sum -c -
```

**3. Entpacken und starten**

Entpacke die ZIP erst nach **OK** vollständig an einen dauerhaften Ort, etwa in deinen persönlichen Ordner. Öffne den entpackten Ordner `Quest-Air-Bridge-0.6.0-Linux`. Sobald du `start.sh` und `app.py` siehst, öffne **dort** ein neues Terminal und starte die App ohne `sudo`.

```sh
sh start.sh
```

Mit `sh start.sh --version` kannst du die Version anzeigen. [So verbindest du die Quest.](#verbinden)

**4. Optional ins Anwendungsmenü aufnehmen**

Schließe die App und führe im selben Ordner folgenden Befehl aus.

```sh
python3 -B install.py
```

Der Menüeintrag verweist auf diesen Ordner. Lasse ihn deshalb an seinem Platz. Den [Autostart](#hilfe-und-details) richtest du separat in der App ein. Das WLAN startest du jeweils selbst.

## Verbinden

1. Stecke den Stick ein und klicke auf **Erneut prüfen**. Wenn der PC den Stick für den Internetzugang nutzt, wechsle zuerst auf Ethernet oder einen zweiten WLAN-Adapter.
2. Sobald **Bereit zum Start** erscheint, prüfe den WLAN-Namen und verwende das erzeugte Passwort oder ein eigenes. Klicke auf **Starten**. Linux kann eine Bestätigung verlangen.
3. Warte auf **Air Bridge aktiv**. Das grüne WLAN-Symbol zeigt an, dass die App ihren eigenen 5-GHz-Sender und eine lokale IPv4-Adresse am PC bestätigt hat.
4. Wähle das WLAN auf der Quest, gib das Passwort ein und prüfe auf dem Headset die IP-Adresse. Öffne anschließend deine Streaming-App.
5. **Stoppen** beendet die eigene Sitzung. Beim Schließen gibt die App auch ein angefordertes Leistungsprofil frei.

Mit **Passwort zeigen** kannst du das Kennwort ablesen. **Esc** verbirgt es sofort. Die App verdeckt es auch beim Kopieren, beim Öffnen des Menüs, beim Fenster- oder Sprachwechsel und nach 60 Sekunden ohne Passworteingabe. Während die Air Bridge läuft, kannst du den WLAN-Namen und das sichtbare Passwort markieren. Änderungen sind nach dem Stoppen wieder möglich.

![Hauptfenster mit Beispieldaten](images/linux-ready.png)

## Voraussetzungen

- Einen Linux-Desktop, auf dem NetworkManager das WLAN verwaltet. Zusätzlich brauchst du `iw`, `iproute2`, `wpa_supplicant` und `dnsmasq`. Die Paketnamen unterscheiden sich je nach Distribution.
- System-Python ab 3.10 unter `/usr/bin/python3`, PyGObject (`gi`), GTK 3 und GdkPixbuf mit SVG-Unterstützung. Nur für den WLAN-QR-Code brauchst du zusätzlich das Python-Modul `qrcode`.
- Bei der Debian-Version installiert APT die benötigten Pakete. Bei der ZIP installierst du sie über die Paketverwaltung deiner Distribution.
- Genau eine angeschlossene DWA-F18 mit USB-Kennung `2001:3323`, einem Linux-Treiber mit AP-Unterstützung und passender Firmware. USB 2 ist zulässig. Verwende nach Möglichkeit einen schnellen direkten Anschluss.
- Die DWA-F18 muss frei sein. Nutze für den Internetzugang des PCs Ethernet oder einen zweiten WLAN-Adapter. NetworkManager teilt beim Start einen verfügbaren Internetzugang mit verbundenen Geräten.
- Der Treiber muss mindestens einen der 5-GHz-Kanäle 36, 40, 44 oder 48 zum Senden freigeben. Beachte die Funkvorschriften deines tatsächlichen Standorts.

### Treiber prüfen

Mit diesem Befehl prüfst du, ob das Treibermodul die USB-Kennung `2001:3323` der DWA-F18 aufführt.

```sh
modinfo -F alias rtw89_8852au | grep -i 'v2001p3323'
```

Eine Trefferzeile bestätigt nur die Gerätekennung im Modul. **Probleme erkennen** prüft anschließend Treiber und verfügbare Kanäle. Bleibt die Ausgabe leer oder fehlt die WLAN-Schnittstelle, prüfe die Kernel- und Firmware-Aktualisierungen deiner Distribution. Weder das Debian-Paket noch das ZIP enthalten einen Treiber.

## Hilfe und Details

![Menü mit Beispieldaten](images/linux-menu.png)

- **Probleme erkennen** prüft unter anderem USB, Treiber, Funkregion und Kanäle. Der kopierbare Kurzbericht enthält keine WLAN-Namen, Kennwörter oder Geräteadressen.
- **WLAN-QR-Code** ist nur bei bestätigter eigener Sitzung verfügbar und enthält das Passwort. Zeige ihn nur Personen, denen du Zugang geben willst. Kopieren legt das Passwort in der Systemzwischenablage ab.
- **Datenverlauf** zeigt den Durchsatz des Adapters in den letzten 30 Sekunden. Der Durchschnitt gewichtet die Messwerte nach ihrer Dauer. Gelbe Bereiche markieren Messlücken und zählen nicht mit. Die Anzeige misst keine VR-Latenz.
- **Leistungsmodus** fordert ein temporäres Leistungsprofil an, sofern der Linux-Energiedienst es anbietet. Das kann den Stromverbrauch erhöhen. Prozessprioritäten bleiben unverändert.
- **Mit Linux starten** öffnet die App bei der Anmeldung normal oder minimiert. Der Sender bleibt dabei aus. **Aus** entfernt den Autostart. Der Schalter im Kurzmenü merkt sich die letzte Startart.
- **Minimieren** zeigt das Headset-Symbol in einer kompatiblen Leiste. Öffne darüber das **Kurzmenü** oder wähle **Fenster wiederherstellen**. Unter Wayland bestimmt der Desktop die Position des Kurzmenüs.
- **Kein Symbol zu sehen?** Verwende die Fensterübersicht oder starte die App erneut. In derselben Sitzung mit D-Bus öffnet ein normaler Start das vorhandene Fenster. Unter Ubuntu übernimmt AppIndicators das Symbol. Unter X11 kann auch eine klassische Symbolleiste mit XEmbed verwendet werden.

[Diagnose](images/linux-checks.png) · [Datenverlauf](images/linux-traffic.png) · [Kurzmenü](images/linux-tray.png)

Alle Abbildungen zeigen die echte Oberfläche mit Beispieldaten.

## Wenn der Start nicht gelingt

- **Datei nicht gefunden** – `pwd` zeigt den aktuellen Ordner, `ls` die enthaltenen Dateien. Führe den APT-Befehl dort aus, wo die `.deb` liegt. Für die ZIP muss das Terminal im entpackten Ordner mit `start.sh` geöffnet sein.
- **Pakete fehlen** – Prüfe unter Ubuntu, Debian oder Linux Mint die Internetverbindung, führe `sudo apt update` aus und wiederhole die Installation. Meldet die ZIP einen GTK-Fehler, prüfe die [benötigten Pakete](#voraussetzungen).
- **Air Bridge fehlt** – Schließe die DWA-F18 direkt am PC an und klicke auf „Erneut prüfen“. Erscheint der Stick weiterhin nicht, prüfe mit `lsusb -d 2001:3323`, ob Linux ihn erkennt.
- **Funkregion prüfen** – `iw reg get` zeigt die geltenden Einstellungen. Bei `no IR` darf die App auf dem markierten Kanal kein eigenes Netz starten. Die App ändert die Funkregion nicht.
- **Freigabe abgelehnt** – Prüfe in deiner lokalen grafischen Sitzung die NetworkManager-Berechtigungen mit `nmcli general permissions`. Starte die Oberfläche ohne sudo.
- **Verbindung wird unterbrochen** – Prüfe NetworkManager, die Verfügbarkeit von dnsmasq und die lokale IPv4-Vergabe. Eine aktive Route allein bestätigt keinen Internetzugang.

## Aktualisieren

Stoppe die Air Bridge und schließe die App. Lade die neue Version herunter und prüfe die SHA-256-Summe.

- **Debian-Paket** · Wiederhole den APT-Befehl mit dem neuen Dateinamen. APT ersetzt die bisherige Version. Der Autostart bleibt erhalten. Das Paket richtet keine zusätzliche Paketquelle ein.
- **ZIP** · Entferne die alten Menü- und Autostarteinträge mit `python3 -B install.py --remove` im alten Ordner. Entpacke die neue ZIP in einen leeren Ordner und richte Menüeintrag und Autostart bei Bedarf wieder ein.

## Entfernen

Stoppe die Air Bridge und schließe die App.

**Debian-Paket** · Der erste Befehl entfernt den passenden Autostart deines Benutzerkontos. Der zweite entfernt das Paket vom PC.

```sh
quest-air-bridge --remove-autostart
sudo apt remove quest-air-bridge
```

APT lässt Benutzerordner unangetastet. Ein verbliebener Autostart ist ohne installiertes Programm inaktiv und könnte bei einer Neuinstallation wieder wirksam werden. Du kannst ihn nachträglich im entpackten ZIP-Ordner mit `python3 -B install.py --remove-package-autostart` entfernen. Der Befehl lässt bearbeitete und fremde Einträge bestehen.

**ZIP** · Führe im ursprünglichen Ordner `python3 -B install.py --remove` aus. Lösche den Ordner erst, wenn die zugehörigen Menü- und Autostarteinträge entfernt sind. Falls die App einen geänderten oder fremden Menüeintrag meldet, öffne sie im alten Ordner, schalte den Autostart aus und prüfe den Menüeintrag.

**Einstellungen zurücksetzen** · Schalte zuerst den Autostart aus und schließe die App. Lösche dann `language` und `last-autostart-mode` unter `$XDG_CONFIG_HOME/quest-air-bridge/` oder standardmäßig `~/.config/quest-air-bridge/`.

## Technische Hinweise

Die App nutzt ein flüchtiges, an ihren [NetworkManager-D-Bus-Client](https://networkmanager.pages.freedesktop.org/NetworkManager/NetworkManager/gdbus-org.freedesktop.NetworkManager.html) gebundenes Profil. Sie speichert selbst keine WLAN-Passwörter in einer Datei.

Mit `python3 -B build_deb.py --output publish` im Quellordner `linux/` erstellst du das Debian-Paket und erhältst seine SHA-256-Summe. Für den Paketbau genügt die Python-Standardbibliothek ab Version 3.10.

Die technische Referenz für das Projekt ist [VR-AirBridge-Hotspot von AlanBacker](https://github.com/AlanBacker/VR-AirBridge-Hotspot). Das [ursprüngliche Setup für Windows](https://github.com/AlanBacker/VR-AirBridge-Hotspot/releases/tag/v1.0.4) gehört zum Referenzprojekt.

[MIT-Lizenz](LICENSE)

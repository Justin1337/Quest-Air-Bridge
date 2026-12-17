# Quest Air Bridge für Linux

[**Debian-Paket (.deb)**](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) · [**Portable ZIP**](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip) · [SHA-256-Prüfsummen](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt)

[English](README.en.md) · [Quest Air Bridge auf GitHub](https://github.com/Justin1337/Quest-Air-Bridge)

Die D-Link DWA-F18 verbindet den PC und ein Headset über ein eigenes 5-GHz-WLAN. Zum Streamen brauchst du zusätzlich eine passende Anwendung auf beiden Geräten. Die Oberfläche startet auf Deutsch. Oben rechts kannst du auf Englisch umschalten.

![Hauptfenster mit Beispieldaten](images/linux-ready.png)

Für die DWA-F18 empfehlen wir **Ubuntu 26.04 LTS**. Du brauchst einen passenden Treiber und die WLAN-Firmware deiner Distribution.

- **Debian-Paket (.deb)** für Ubuntu, Debian und Linux Mint auf Ubuntu-Basis.
- **Portable ZIP** für andere Distributionen wie Fedora, Arch Linux oder openSUSE, sofern die Voraussetzungen erfüllt sind. Installiere die Abhängigkeiten über den jeweiligen Paketmanager.

## Voraussetzungen

- Linux-Desktop mit Python ab 3.10, GTK 3 und NetworkManager.
- Genau eine angeschlossene DWA-F18 mit USB-Kennung `2001:3323`, einem Linux-Treiber mit AP-Unterstützung und passender Firmware. USB 2 ist zulässig. Verwende nach Möglichkeit einen schnellen direkten Anschluss.
- Die DWA-F18 muss frei sein. Nutze für den Internetzugang des PCs Ethernet oder einen zweiten WLAN-Adapter. NetworkManager teilt beim Start einen verfügbaren Internetzugang mit verbundenen Geräten.
- Der Treiber muss mindestens einen der 5-GHz-Kanäle 36, 40, 44 oder 48 zum Senden freigeben. Beachte die Funkvorschriften deines tatsächlichen Standorts.

### Treiber prüfen

Mit diesem Befehl prüfst du, ob das Treibermodul die USB-Kennung `2001:3323` der DWA-F18 aufführt.

```sh
modinfo -F alias rtw89_8852au | grep -i 'v2001p3323'
```

Eine Trefferzeile bestätigt nur die Gerätekennung im Modul. **Probleme erkennen** prüft anschließend Treiber und verfügbare Kanäle. Bleibt die Ausgabe leer oder fehlt die WLAN-Schnittstelle, prüfe die Kernel- und Firmware-Aktualisierungen deiner Distribution. Weder das Debian-Paket noch das ZIP enthalten einen Treiber.

## Installation

### Empfohlenes Debian-Paket

Lade das [Debian-Paket](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) herunter. Öffne im Download-Ordner ein Terminal und berechne die Prüfsumme.

```sh
sha256sum quest-air-bridge_0.6.0_all.deb
```

Vergleiche das Ergebnis mit der Zeile für die `.deb`-Datei in [SHA256SUMS.txt](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt). Installiere das Paket nur bei Übereinstimmung.

```sh
sudo apt install ./quest-air-bridge_0.6.0_all.deb
```

APT lädt fehlende Abhängigkeiten aus den Paketquellen deiner Distribution. Öffne danach **Quest Air Bridge** im Anwendungsmenü oder starte `quest-air-bridge` im Terminal. Die App läuft ohne sudo. Mit `quest-air-bridge --version` prüfst du die Version. Für den optionalen WLAN-QR-Code empfiehlt das Paket `python3-qrcode`.

**Wechsel von der ZIP-Version** · Schließe die App und führe im bisherigen Ordner `python3 -B install.py --remove` aus. So vermeidest du zwei Menüeinträge. Das Paket überschreibt keinen vorhandenen Autostart der ZIP-Version. Richte den Autostart anschließend in der installierten App ein. Beide Varianten verwenden dieselbe Sprachwahl und merken sich die letzte Startart.

### Portable ZIP

Lade die [portable ZIP-Datei](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip) herunter. Öffne im Download-Ordner ein Terminal und prüfe die Datei mit `sha256sum Quest-Air-Bridge-0.6.0-Linux.zip`. Fahre nur fort, wenn der Wert mit der ZIP-Zeile in [SHA256SUMS.txt](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt) übereinstimmt.

1. Entpacke die ZIP-Datei vollständig in einen Ordner, den du behalten möchtest.
2. Öffne ein Terminal im Ordner mit `start.sh`. Starte die App als normaler Benutzer mit `sh start.sh`.
3. Optional fügt `python3 -B install.py` einen Eintrag im Anwendungsmenü hinzu. Der Eintrag verweist auf diesen Ordner.

Mit `sh start.sh --version` prüfst du die Version. Falls Pakete fehlen, installiere sie aus den Paketquellen. Für den WLAN-QR-Code ist `python3-qrcode` optional. Der folgende Befehl gilt für Ubuntu, Debian und Linux Mint auf Ubuntu-Basis.

```sh
sudo apt install python3 python3-gi gir1.2-gtk-3.0 gir1.2-gdkpixbuf-2.0 librsvg2-common iw iproute2 network-manager wpasupplicant dnsmasq-base python3-qrcode
```

### Aktualisieren

Stoppe die Air Bridge und schließe die App. Lade die neue Version herunter und prüfe die SHA-256-Summe.

- **Debian-Paket** · Wiederhole den APT-Befehl mit dem neuen Dateinamen. APT ersetzt die bisherige Version. Der Autostart bleibt erhalten. Das Paket richtet keine zusätzliche Paketquelle ein.
- **ZIP** · Entferne die alten Menü- und Autostarteinträge mit `python3 -B install.py --remove` im alten Ordner. Entpacke die neue ZIP in einen leeren Ordner und richte Menüeintrag und Autostart bei Bedarf wieder ein.

## Verbinden

1. Stecke den Stick ein und klicke auf **Erneut prüfen**. Nutzt der PC diesen Stick schon als Internetzugang, sichere zuerst einen anderen Internetweg.
2. Bestätige den WLAN-Namen und verwende das erzeugte Passwort oder ein eigenes. Klicke **Starten**. Die Systemrichtlinie kann eine Bestätigung verlangen.
3. Warte auf **Air Bridge aktiv**. Das grüne WLAN-Symbol zeigt an, dass die App ihren eigenen 5-GHz-Sender und eine lokale IPv4-Adresse am PC bestätigt hat.
4. Wähle das WLAN auf der Quest, gib das Passwort ein und prüfe auf dem Headset die IP-Adresse. Öffne anschließend deine Streaming-App.
5. **Stoppen** beendet die eigene Sitzung. Beim Schließen gibt die App auch ein angefordertes Leistungsprofil frei.

Mit **Passwort zeigen** kannst du das Kennwort ablesen. **Esc** verbirgt es sofort. Die App verdeckt es auch beim Kopieren, beim Öffnen des Menüs, beim Fenster- oder Sprachwechsel und nach 60 Sekunden ohne Passworteingabe. Während die Air Bridge läuft, kannst du den WLAN-Namen und das sichtbare Passwort markieren. Änderungen sind nach dem Stoppen wieder möglich.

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

- **Air Bridge fehlt** – Schließe die DWA-F18 direkt am PC an und klicke auf „Erneut prüfen“. Erscheint der Stick weiterhin nicht, prüfe mit `lsusb -d 2001:3323`, ob Linux ihn erkennt.
- **Funkregion prüfen** – `iw reg get` zeigt die geltenden Einstellungen. Bei `no IR` darf die App auf dem markierten Kanal kein eigenes Netz starten. Die App ändert die Funkregion nicht.
- **Freigabe abgelehnt** – Prüfe in deiner lokalen grafischen Sitzung die NetworkManager-Berechtigungen mit `nmcli general permissions`. Starte die Oberfläche ohne sudo.
- **Verbindung wird unterbrochen** – Prüfe NetworkManager, die Verfügbarkeit von dnsmasq und die lokale IPv4-Vergabe. Eine aktive Route allein bestätigt keinen Internetzugang.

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

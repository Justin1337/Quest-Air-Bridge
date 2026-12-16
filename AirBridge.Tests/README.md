# Tests unter Windows

Im Projektverzeichnis mit dem [festgelegten .NET SDK](../BUILD.md) ausführen.

Die Starttests verwenden kontrollierte Windows-Antworten. Die WPF-Sitzungstests steuern die Schaltflächen und schließen Fenster im Speicher. Dabei bleiben der Hotspot und die Leistungseinstellungen des PCs unverändert.

Die Treibertests verwenden synthetische Dateien, Geräte und Versionen. Sie simulieren Paketübertragung, Exportfehler, beschädigte Sicherungen, Update und Rücknahme. Der optionale Hardwaretest liest die zugeordnete OEM-INF und die Version. Kein Test ruft eine Treiberinstallation auf.

Für den Energieplan simulieren die Tests unter anderem einen Wechsel zwischen Sicherung und Umstellung sowie während der Rücknahme. Der Wächter meldet über die echte Prozessverbindung, wenn sich der Netzbetrieb nicht bestätigen lässt. Die WPF-Tests vergleichen die deutsche und englische Anzeige im Hauptfenster mit dem Hinweis und dem Hilfetext für Bedienhilfen im Kurzmenü.

Optional prüft `dotnet run --project .\AirBridge.UiTests -c Release -- --tray-shell` in einer interaktiven Windows-Sitzung das Infobereichssymbol, die DPI-Einstellung, die Rückkehr aus einer außerhalb liegenden Bildschirmposition und das verzögerte Zeichnen der Datenrate. Nur das transparente Testfenster wird versetzt. Der Test ändert weder Autostart noch Monitoreinstellungen.

Mit `dotnet run --project .\AirBridge.Tests -c Release -- --verify-driver <Ordner>` lässt sich ein lokaler Treiberordner ohne Installation prüfen. Der Rückgabewert ist bei Übereinstimmung aller zehn Originaldateien 0.

Für Standby und Aufwachen rufen die Tests die Nachrichtenbehandlung des Fensters direkt auf. Sie verzögern dazu die Antworten auf Start, Senderprüfung und Diagnose. Die Testfälle prüfen auch doppelte Meldungen, ausstehende Aufträge und einen Sprachwechsel während der Prüfung. Der PC bleibt wach.

Für den Kurzbericht prüft der Testläufer alle Befundcodes in beiden Sprachen mit unterschiedlichen lokalen Detailtexten. Die WPF-Prüfungen verwenden eine simulierte Zwischenablage. Sie vergleichen den sichtbaren Text mit der Kopie und prüfen leere Ergebnisse, eine belegte Zwischenablage und das Schließen während einer Diagnose.

Für die automatische Hotspot-Abschaltung liefert der Test die Zustände ein, aus, unbekannt und Zugriff verweigert. Er zählt die Abfragen bei leerem Hotspot, fehlender Gerätezahl und verbundenen Geräten. Nach einer simulierten Wiederverbindung muss die WPF-Vorschau den früheren Leerlaufhinweis entfernen. Dabei bleibt die Windows-Einstellung unberührt.

```powershell
dotnet run --project .\AirBridge.Tests -c Release
```

Der optionale zweite Lauf benötigt eine angeschlossene DWA-F18 mit Treiber und die Windows-Hotspot-API. Die USB-Geschwindigkeit spielt für die Zuordnungsprüfung keine Rolle.

```powershell
dotnet run --project .\AirBridge.Tests -c Release -- --hardware
```

Der Testläufer nennt die Anzahl der Tests und Fehler und meldet bei einem Fehler den Exitcode 1. Er startet weder einen Hotspot noch den erhöhten ICS-Helfer. Die Prüfung der lokalen Kommunikation verwendet einen eigenen Testprozess ohne Administratorrechte.

Der Modus `--benchmark` liest die Zähler und den Anzeigenamen einer aktiven WLAN- oder Ethernet-Schnittstelle. Nach zehn Aufwärmrunden vergleicht er für beide Aufgaben je 101 gezielte Windows-Abfragen mit 101 vollständigen Adapteraufzählungen. Der Name muss bei beiden Verfahren übereinstimmen und bleibt lokal. Die Messung erfasst Laufzeit und .NET-Zuweisungen auf dem Messthread. Sie sendet keine Testpakete und misst keine Spiel- oder Funklatenz.

Der optionale Modus `--process-benchmark` vergleicht die bisherige Prozessauswahl mit der Vorauswahl über die Windows-Prozessliste in 31 abwechselnden Durchläufen je Variante. Die Messung liest den Zustand der infrage kommenden Prozesse. Sie ändert keine Prioritäten und gibt nur Zeit- und Speicherwerte aus.

Für den Wächtertest mit demselben Windows-Subsystem wie die Desktop-App den Testläufer gesondert als `WinExe` bauen. Die zehn Fälle simulieren alle Änderungen am System. Ein Fall beendet den Test-Elternprozess zwischen dem Sichern der bisherigen Priorität und dem ersten Schreibzugriff. Der Prozess meldet das Ergebnis über seinen Exitcode.

```powershell
dotnet build .\AirBridge.Tests -c Release -p:GuardWindowTest=true -o .\AirBridge.Tests\bin\GuardWinExe
if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen' }
$test = Start-Process -FilePath '.\AirBridge.Tests\bin\GuardWinExe\AirBridge.Tests.exe' -ArgumentList '--guard-window-test' -WindowStyle Hidden -Wait -PassThru
if ($test.ExitCode -ne 0) { throw 'Wächtertest fehlgeschlagen' }
```

Die zusätzliche Zeitstempelsimulation in `--benchmark` spielt acht Stunden in 14.400 Schritten durch. Sie prüft die gespeicherten Werte, den zeitgewichteten Mittelwert und die Zuweisungen auf dem Messthread bei geschlossenem Menü. Die Simulation läuft ohne Wartezeit und ohne VR-Übertragung.

## Abdeckung

- **Leistungsmodus** prüft die Zuordnung des eigenen Testprozesses lesend. Simulierte Tests decken die Auswahl, Fokuswechsel, manuelle Prioritätsänderungen, wiederverwendete Prozess-IDs, unlesbare Prozesse, Rücknahme, Wechsel auf Akku und fehlgeschlagene Wiederherstellung ab.
- **Sitzungswächter** verwendet echte Testprozesse mit simulierten Einstellungen. Der Test beendet nur seinen eigenen Test-Elternprozess unvermittelt und prüft, ob der Wächter alle simulierten Werte wiederherstellt.
- **QR-Code** prüft im WPF-Test die Freigabe bei bestätigtem WLAN, das Entfernen des Bildes und die Lesbarkeit mit einem unabhängigen Decoder. Die Testdaten enthalten Unicode und reservierte Zeichen.

- **Windows-Setup und Diagnose** prüfen die Bindung an den erwarteten Programmordner, Hinweise auf eine mögliche VPN-Route, USB-Erkennung unabhängig vom Netzwerktreiber und das Zurückweisen eines veränderten Treiberdownloads vor dem Speichern.
- **Datenraten** prüfen Byte- und Zeitdifferenzen, Zählerneustart und den Wechsel des Senders. Der Verlauf berücksichtigt die Dauer der Messintervalle, verwirft Lücken und behält höchstens 15 Werte. Die Tests erzeugen keinen künstlichen Netzwerkverkehr.

- **Sprache und Profil** prüfen die englische Anzeige mit dynamischen Werten. Der ältere Startweg akzeptiert nur den genauen Namen eines 5-GHz-Profils. Dazu werden simulierte Werte verwendet.
- **Überwachung** prüft verlorenes IPv4, Schnittstellenwechsel, Ausnahmen beim Lesen eines Anzeigenamens und verspätete Abschlüsse unter einer Sperre.

- **Adapterwahl** prüft ähnliche Hardwarekennungen, vertauschte Reihenfolgen sowie fehlende, leere oder doppelte Schnittstellen-IDs.
- **Senderzuordnung** unterscheidet eine echte virtuelle IPv4-Schnittstelle von gleich adressierten Filtern und lehnt mehrere passende Sender ab.
- **Funkprüfung** prüft die Wahl eines zweiten WLAN-Adapters und die Bewertung von Frequenzangaben in kHz. Mehrere Treffer, fehlende Werte und Frequenzen im 2,4- oder 6-GHz-Band dürfen keinen 5-GHz-Nachweis liefern. Der Test für den nativen WLAN-Eintrag prüft zusätzlich den Netzwerknamen, den Empfangszeitpunkt und unvollständige Daten. Diese Tests verwenden feste Eingaben.
- **Sitzungsbesitz** erlaubt einen Stop nur bei erfolgreichem eigenem Start und bestätigtem Zustand `On`. Eine bereits aktive Sitzung oder ein Zwischenzustand genügen nicht.
- **ICS-Helfer** prüft den einmaligen Prüfwert, Antwortlänge, Status und Prozess-ID. Ein Testprozess sendet über eine lokale Windows-Pipe und beendet sich sofort. Die Antwort muss danach noch dem richtigen Prozess zugeordnet werden können.
- **Hardwaretest** liest die präsente PnP-Instanz, den Gerätestart und die Zuordnung von `NetCfgInstanceId` zu genau einer WLAN-Schnittstelle.

Prüfe Funkfrequenz, Windows-Berechtigungen, die Quest-Verbindung und die Wiederherstellung zusätzlich am Gerät.

## Oberfläche prüfen

Der [WPF-Test](../AirBridge.UiTests/Program.cs) erzeugt die Fenster im Arbeitsspeicher. Er prüft beide Sprachen, beide Varianten der WLAN-Eingabe, Funksymbol, Verlauf, Standorthilfe und Kurzmenü. Für Autostart, Leistungsmodus, Zwischenablage und Hotspot verwendet er simulierte Daten. Mit `-- --images .\docs\images` entstehen die zehn Vorschauen aus Beispieldaten.

```powershell
dotnet run --project .\AirBridge.UiTests -c Release
```

## Bleiben zusätzliche Netzwerkadapter zurück?

Das optionale [Vergleichsskript](Compare-AdapterInventory.ps1) liest die Windows-Geräteliste und alle Netzwerkschnittstellen einschließlich ausgeblendeter Einträge. In derselben PowerShell 7.1 oder neuer vor dem Start und nach dem Stoppen ausführen. Für dieses Skript wird .NET 5 oder neuer benötigt.

```powershell
# Vor dem Start einmal ausführen und das PowerShell-Fenster offen lassen.
$vorher = .\AirBridge.Tests\Compare-AdapterInventory.ps1

# Während des Betriebs und einige Sekunden nach dem Stopp vergleichen.
.\AirBridge.Tests\Compare-AdapterInventory.ps1 -Referenz $vorher
```

Die Spalten **Neu** und **Entfallen** zählen geänderte Identitäten, auch wenn die Gesamtzahl gleich bleibt. Ein Wechsel von „Getrennt“ zu „Aktiv“ zählt nicht als neuer Adapter. Bei Abweichungen nach dem Stopp den Vergleich wiederholen und die Herkunft der Einträge prüfen. Windows kann getrennte virtuelle Adapter für die nächste Sitzung bereithalten. Das Skript entfernt keine Geräte und speichert keine Dateien. Die Referenz enthält abgeleitete Gerätekennungen und bleibt lokal.

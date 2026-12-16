# Tests unter Windows

Im Projektverzeichnis mit dem [festgelegten .NET SDK](../BUILD.md) ausführen.

```powershell
dotnet run --project .\AirBridge.Tests -c Release
```

Der optionale zweite Lauf benötigt eine angeschlossene DWA-F18 mit Treiber und die Windows-Hotspot-API. Die USB-Geschwindigkeit spielt für die Zuordnungsprüfung keine Rolle.

```powershell
dotnet run --project .\AirBridge.Tests -c Release -- --hardware
```

Der Testläufer nennt die Anzahl der Tests und Fehler und meldet bei einem Fehler den Exitcode 1. Er startet weder einen Hotspot noch den erhöhten ICS-Helfer. Die Prüfung der lokalen Kommunikation verwendet einen eigenen Testprozess ohne Administratorrechte.

## Abdeckung

- **Windows-Setup und Diagnose** prüfen die Bindung an den erwarteten Programmordner, Hinweise auf eine mögliche VPN-Route, USB-Erkennung unabhängig vom Netzwerktreiber und das Zurückweisen eines veränderten Treiberdownloads vor dem Speichern.
- **Datenraten** prüfen Byte- und Zeitdifferenzen, Zählerneustart und den Wechsel des Senders. Die Tests erzeugen keinen künstlichen Netzwerkverkehr.

- **Sprache und Profil** prüfen die englische Anzeige mit dynamischen Werten. Der ältere Startweg akzeptiert nur den genauen Namen eines 5-GHz-Profils. Dazu werden simulierte Werte verwendet.
- **Überwachung** prüft verlorenes IPv4, Schnittstellenwechsel, Ausnahmen beim Lesen eines Anzeigenamens und verspätete Abschlüsse unter einer Sperre.

- **Adapterwahl** prüft ähnliche Hardwarekennungen, vertauschte Reihenfolgen sowie fehlende, leere oder doppelte Schnittstellen-IDs.
- **Senderzuordnung** unterscheidet eine echte virtuelle IPv4-Schnittstelle von gleich adressierten Filtern und lehnt mehrere passende Sender ab.
- **Funkprüfung** prüft die Wahl eines zweiten WLAN-Adapters und die Bewertung von Frequenzangaben in kHz. Mehrere Treffer, fehlende Werte und Frequenzen im 2,4- oder 6-GHz-Band dürfen keinen 5-GHz-Nachweis liefern. Der Test für den nativen WLAN-Eintrag prüft zusätzlich den Netzwerknamen, den Empfangszeitpunkt und unvollständige Daten. Diese Tests verwenden feste Eingaben.
- **Sitzungsbesitz** erlaubt einen Stop nur bei erfolgreichem eigenem Start und bestätigtem Zustand `On`. Eine bereits aktive Sitzung oder ein Zwischenzustand genügen nicht.
- **ICS-Helfer** prüft den einmaligen Prüfwert, Antwortlänge, Status und Prozess-ID. Ein Testprozess sendet über eine lokale Windows-Pipe und beendet sich sofort. Die Antwort muss danach noch dem richtigen Prozess zugeordnet werden können.
- **Hardwaretest** liest die präsente PnP-Instanz, den Gerätestart und die Zuordnung von `NetCfgInstanceId` zu genau einer WLAN-Schnittstelle.

Die [bisherigen Ergebnisse](RESULTS.md) sind nach Teststand getrennt. Für den Nachweis der tatsächlichen Funkfrequenz, Windows-Berechtigungen, Quest-Verbindung und Wiederherstellung ist der [Gerätetest](../TESTSTAND.md) erforderlich.

## Oberfläche prüfen

Der [WPF-Test](../AirBridge.UiTests/Program.cs) erzeugt das Fenster im Arbeitsspeicher. Er öffnet keine Sitzung und prüft beide Sprachen, die beiden Varianten der WLAN-Eingabe, das Funksymbol und die Standorthilfe. Mit der zusätzlichen Option `-- --images .\docs\images` werden die beiden README-Vorschauen aus den Beispieldaten neu erzeugt.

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

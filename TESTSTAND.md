# Gerätetest der Quest Air Bridge

Version 0.4.3 ist ein Vorabstand. Die [Testübersicht](AirBridge.Tests/RESULTS.md) beschreibt die automatisierten Prüfungen. Vor und nach einem Funkversuch den [Adapterbestand prüfen](AirBridge.Tests/README.md#bleiben-zusätzliche-netzwerkadapter-zurück).

## Offene Abnahme

| Bereich | Was zu prüfen ist |
| --- | --- |
| Bedienung | Beide Monitore, Mauszeiger, Fokus, Titelleiste, Statusmeldungen und Bedienung ohne Scrollen. |
| Netzwerk | Die Quest verbinden, ihre IP-Adresse und den lokalen Datenweg zum PC prüfen. Internetroute, DNS und HTTPS vor, während und nach der Verbindung prüfen. |
| Bildübertragung | [Virtual Desktop](STREAMER.md) mindestens 15 Minuten ohne Abbruch nutzen. Einstellungen, Verbindungsqualität und Auffälligkeiten protokollieren. [Steam Link](STEAM_LINK.md) bei Bedarf gesondert testen. |
| Fehler und Wiederanlauf | Falscher Adapter, fehlende Berechtigung, konkurrierende Sitzung, Zeitüberschreitung mit verspätetem Abschluss, wiederholtes Starten und Stoppen, USB-Verlust und erneutes Verbinden. |
| Rückbau | Fehlgeschlagenen Rückbau und erneuten Versuch prüfen. Eigene Sitzung und Installation gezielt entfernen, ursprüngliche Freigaben und Verbindung vergleichen, danach den Betrieb wiederherstellen. |
| Neustart | Nach einem geplanten Windows-Neustart erneut verbinden. Standby bei Bedarf gesondert testen. |

PCVR, Kanalbreite, WLAN-Standard und Streaming-Latenz sind bisher ungemessen. Die [automatischen Tests](AirBridge.Tests/RESULTS.md) decken nur einen Teil der Prüfungen ab.

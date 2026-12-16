# Testergebnisse

## Desktop-App 0.5.20

Alle **31 Kerntests** einschließlich lesender Hardwareerkennung und die neun zusätzlichen Wächterfälle bestanden. Die WPF-Tests decken beide WLAN-Modi in Deutsch und Englisch ab.

- **Kurzmenü** · Bei Start, Stopp, wiederholtem Umschalten des Leistungsmodus, Autostart und Änderungen der Startansicht blieb das transparente Testfenster offen. Die Tests simulierten auch einen Speicherkonflikt, Escape und Fokusverlust. Wiederherstellen und Beenden schlossen das Menü.
- **Treiber** · Die lesende Geräteprüfung ordnete der angeschlossenen DWA-F18 die installierte Version, die OEM-INF und die Netzwerkschnittstelle zu. Synthetische Fälle prüften die zweite Modellkennung im Paket, gleichzeitige Geräte, fehlende oder unklare Treiber sowie ältere, gleiche und neuere Versionen.
- **Rücknahme** · Tests mit Beispieldateien prüften abgebrochene Übertragungen, fehlgeschlagene Exporte, veränderte Sicherungen, Wechsel des Geräts sowie die Rückkehr zur vorherigen Version oder zum Zustand ohne Treiberzuordnung.
- **Unterbrochenes Update** · Bei Windows-Code 28 ohne Treiberzuordnung blieb die vorherige Version für dasselbe Gerät verfügbar. Eine erneute Installation konnte den Rücksetzpunkt nicht überschreiben. Ein bereits verbrauchter Rücksetzpunkt blieb bei einer späteren Zuordnung inaktiv.

Die Tests ändern keine Windows-Treiber. Die echte Installation und die Rücknahme auf einem Gerät mit fehlendem oder älterem Treiber wurden damit nicht geprüft.

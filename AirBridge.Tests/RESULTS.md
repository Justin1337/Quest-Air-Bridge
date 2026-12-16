# Testergebnisse

## Desktop-App 0.4.3

Alle **19 Tests** mit `--hardware` sowie die WPF-Prüfungen in Deutsch und Englisch liefen erfolgreich. Eine getrennte, rein lesende Prüfung des Inno-Codes erkannte Version 0.4.2 in beiden Sprachen. Die Prüfung zur Aktualisierung von Verknüpfungen akzeptierte den vorhandenen Startmenüeintrag mit passendem Ziel und eine neue Verknüpfung. Bei einem abweichenden Ziel lehnte sie die Aktualisierung ab.

Der Vergleich des DWA-F18-Treibers im Windows-Treiberspeicher mit dem zuvor abgerufenen Paket ergab zehn identische SHA-256-Werte. SignTool bestätigte die Zugehörigkeit aller neun Nutzdateien zum signierten Katalog. Es erfolgte kein Treiberwechsel.

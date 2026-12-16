using AirBridge.Core;

internal static class DiagnosticReportCases
{
    internal static void Run()
    {
        var ok = new DiagnosticRow("Beispiel A", "Testwert A", 0, DiagnosticFinding.InternetOk);
        var error = new DiagnosticRow("Beispiel B", "Testwert B", 2, DiagnosticFinding.UsbMissing);
        var invalid = (DiagnosticFinding)127;
        Check(!Enum.IsDefined(invalid), "Ungültiger Testcode erforderlich");

        foreach (bool english in new[] { false, true })
        {
            Check(DiagnosticReport.Create([], english) == string.Empty, "Leerer Bericht");
            foreach (var finding in Enum.GetValues<DiagnosticFinding>().Append(invalid))
            foreach (int level in new[] { 0, 1, 2 })
            {
                var row = new DiagnosticRow("Musterfeld-X", "Testzeile-Y\r\nZusatz-Z", level, finding);
                var result = DiagnosticReport.Create([row], english);
                var changed = row with { Name = "Feld Ω", Detail = "Wert Δ" };
                Check(result == DiagnosticReport.Create([changed], english) &&
                      !result.Contains(row.Name) && !result.Contains("Testzeile-Y") && !result.Contains("Zusatz-Z"),
                    "Rohdaten beeinflussen den Bericht");
            }

            // Die Einzelberichte liefern die lokalisierten Vergleichstexte.
            var good = DiagnosticReport.Create([ok], english).Trim();
            var bad = DiagnosticReport.Create([error], english).Trim();
            var mixed = DiagnosticReport.Create([ok, error], english);
            int first = mixed.IndexOf(bad, StringComparison.Ordinal);
            int second = mixed.IndexOf(good, StringComparison.Ordinal);
            Check(bad.Length > 0 && good.Length > 0 && first >= 0 && first < second,
                "Fehler vor erfolgreicher Prüfung");
            Check(mixed == DiagnosticReport.Create([error, ok], english),
                "Reihenfolge unabhängig von der Eingabe");
            Check(mixed == DiagnosticReport.Create([error, ok, error with { Detail = "Zusatz-Z" }], english),
                "Identische Befunde nur einmal anzeigen");
            var fallback = DiagnosticReport.Create([error with { Finding = invalid }], english);
            Check(fallback.Length > 0 && fallback != bad && fallback != good &&
                  fallback == DiagnosticReport.Create([ok with { Level = -1 }], english),
                "Unbekannte Codes und Stufen ergeben einen neutralen Hinweis");
        }
        Check(DiagnosticReport.Create([error, ok], false) != DiagnosticReport.Create([error, ok], true),
            "Sprachwahl im Bericht");
    }

    internal static void EmptyHotspot()
    {
        foreach (bool english in new[] { false, true })
        {
            int calls = 0;
            bool? Read() { calls++; return true; }
            // Nur eine bestätigte Null ist ein leerer Hotspot. Kein Nachlesen
            // bei fehlendem Sender, unbekannter Zahl oder verbundenen Geräten.
            foreach (uint? count in new uint?[] { null, 1, 2, null, uint.MaxValue })
                Check(BridgeController.EmptyHotspotHint(count, english, Read) is null && calls == 0,
                    "Unnötige Windows-Abfrage");

            var enabled = BridgeController.EmptyHotspotHint(0, english, Read)!;
            Check(calls == 1 && enabled.Finding == DiagnosticFinding.NoClientsAutoOff &&
                enabled.Detail.Contains(english ? "five minutes" : "fünf Minuten"), "Abschaltung eingeschaltet");
            var disabled = BridgeController.EmptyHotspotHint(0, english, () => false)!;
            Check(disabled.Finding == DiagnosticFinding.NoClientsTimeoutDisabled &&
                disabled.Detail.Contains(english ? "disabled" : "ist aus"), "Abschaltung ausgeschaltet");
            var unknown = BridgeController.EmptyHotspotHint(0, english, () => null)!;
            var denied = BridgeController.EmptyHotspotHint(0, english,
                () => throw new UnauthorizedAccessException("Rohmeldung"));
            Check(unknown.Finding == DiagnosticFinding.NoClients && unknown == denied &&
                  !unknown.Detail.Contains("Rohmeldung"), "Windows-Einstellung nicht lesbar");
            foreach (var row in new[] { enabled, disabled, unknown })
            {
                var report = DiagnosticReport.Create([row with { Detail = "Rohmeldung" }], english);
                Check(row.Level == 1 && row.Name == (english ? "Hotspot clients" : "Geräte am Hotspot") &&
                    report == (english ? "[Warning] " : "[Hinweis] ") + row.Detail, "Text der Kurzfassung");
                Check(DiagnosticReport.Create([row], !english) != report &&
                    !DiagnosticReport.Create([row], !english).Contains(row.Detail), "Sprache der Kurzfassung");
            }
            Check(BridgeController.EmptyHotspotHint(1, english, Read) is null && calls == 1,
                "Alter Leerlaufhinweis nach erneuter Verbindung");
        }
    }

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("Diagnosebericht: " + step);
    }
}

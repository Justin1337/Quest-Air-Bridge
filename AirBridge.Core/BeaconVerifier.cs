using Windows.Devices.WiFi;

namespace AirBridge.Core;

internal enum BeaconState { Unknown, WrongBand, FiveGHz }

internal readonly record struct BeaconResult(BeaconState State, string Detail, string? Bssid = null)
{
    internal bool Verified => State == BeaconState.FiveGHz;
    // Die MAC-Adresse dient nur dem Abgleich im Speicher.
    public override string ToString() => Detail;
}

/// <summary>
/// Vergleicht zwei Funkaufnahmen auf einem zweiten WLAN-Adapter. Der
/// Vorher-Nachher-Vergleich belegt das neu sichtbare Netz und sein Band.
/// Die Zuordnung des sendenden Geräts bleibt Aufgabe der PnP-Prüfung.
/// </summary>
internal sealed class BeaconVerifier
{
    private readonly WiFiAdapter? _receiver;
    private readonly string _ssid;
    private readonly Guid _receiverId;

    internal bool Ready => _receiver is not null;
    internal string Detail { get; }

    private BeaconVerifier(string detail, WiFiAdapter? receiver = null, Guid receiverId = default, string ssid = "")
    {
        Detail = detail;
        _receiver = receiver;
        _receiverId = receiverId;
        _ssid = ssid;
    }

    internal static async Task<BeaconVerifier> PrepareAsync(IReadOnlyList<WiFiAdapter> adapters,
        Guid? upstreamGuid, Guid targetGuid, string ssid, CancellationToken cancel = default)
    {
        try
        {
            cancel.ThrowIfCancellationRequested();
            var ids = adapters.Select(a => a.NetworkAdapter.NetworkAdapterId).ToArray();
            var index = ReceiverIndex(ids, upstreamGuid, targetGuid);
            if (index < 0)
                return new("Für die Funkprüfung fehlt ein eindeutig zugeordneter zweiter WLAN-Adapter.");

            var receiver = adapters[index];
            var id = ids[index];
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var began = DateTimeOffset.UtcNow;
            var source = await RefreshAsync(receiver, id, ssid, timeout.Token);
            if (source == ScanSource.Changed)
                return new("Der WLAN-Empfänger hat sich geändert.");

            bool checkBss = source == ScanSource.Native;
            if (source == ScanSource.WinRT)
            {
                var previous = receiver.NetworkReport?.Timestamp ?? DateTimeOffset.MinValue;
                began = DateTimeOffset.UtcNow;
                ScanReport ReadReport()
                {
                    var report = receiver.NetworkReport;
                    var stamp = report?.Timestamp ?? DateTimeOffset.MinValue;
                    // Den alten Cache beim Warten nicht wiederholt durchsuchen.
                    int count = report is null || stamp <= previous || stamp < began ? 0 :
                        report.AvailableNetworks.Where(n => string.Equals(n.Ssid, ssid, StringComparison.Ordinal))
                            .Take(2).Count();
                    return new(receiver.NetworkAdapter.NetworkAdapterId, stamp, count);
                }

                timeout.Token.ThrowIfCancellationRequested();
                var scan = receiver.ScanAsync().AsTask();
                var matches = await WaitForReportAsync(scan, id, previous, began, ReadReport, timeout.Token);
                if (matches is null)
                    return new("Windows lieferte vor dem Start keinen aktuellen WLAN-Scan. Bitte erneut prüfen.");
                if (matches > 1)
                    return new("Mehrere Netze haben diesen WLAN-Namen. Bitte einen anderen Namen wählen.");
                checkBss = matches == 1;
            }
            timeout.Token.ThrowIfCancellationRequested();
            if (checkBss)
            {
                // Nach gezieltem Scan immer die BSS-Liste lesen. Bei WinRT kann
                // ein einzelner Treffer noch aus der letzten Sitzung stammen.
                var check = Task.Run(() => NativeBeacon.Read(id, ssid, began.ToFileTime()), cancel);
                ObserveFault(check);
                if (await check.WaitAsync(TimeSpan.FromSeconds(3), cancel) is not null)
                    return new("Der WLAN-Name ist bereits sichtbar. Bitte einen anderen Namen wählen oder den nächsten Scan abwarten.");
            }
            cancel.ThrowIfCancellationRequested();
            if (receiver.NetworkAdapter.NetworkAdapterId != id)
                return new("Der WLAN-Empfänger hat sich geändert.");
            return new("WLAN-Name ist frei.", receiver, id, ssid);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) { return new(ScanError(ex)); }
    }

    internal enum ScanSource { Changed, Native, WinRT }

    // Öffnen und Abmelden des nativen WLAN-Handles können blockieren.
    // Nur der Zugriff auf den WinRT-Empfänger bleibt im aufrufenden Kontext.
    private static Task<ScanSource> RefreshAsync(WiFiAdapter receiver, Guid id, string ssid, CancellationToken token) =>
        SelectScanAsync(id, () => receiver.NetworkAdapter.NetworkAdapterId,
            () => Task.Run(() => NativeBeacon.RefreshAsync(id, ssid, token), token), token);

    // Nur eine nicht gestartete Anfrage erlaubt den WinRT-Ersatzweg.
    // Fehler, Abbruch und Empfängerwechsel dürfen keinen zweiten Scan auslösen.
    internal static async Task<ScanSource> SelectScanAsync(Guid expected, Func<Guid> current,
        Func<Task<bool>> refresh, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (expected == Guid.Empty || current() != expected) return ScanSource.Changed;
        var request = refresh();
        ObserveFault(request);
        bool complete = await request.WaitAsync(token);
        token.ThrowIfCancellationRequested();
        if (current() != expected) return ScanSource.Changed;
        return complete ? ScanSource.Native : ScanSource.WinRT;
    }

    internal static int ReceiverIndex(IReadOnlyList<Guid> ids, Guid? upstream, Guid target)
    {
        if (target == Guid.Empty || upstream is null || upstream == Guid.Empty || upstream == target ||
            ids.Count(id => id == target) != 1)
            return -1;

        // Bei WLAN bevorzugen wir den bekannten Uplink. Für einen LAN-Uplink
        // muss sich genau ein weiterer Empfänger eindeutig bestimmen lassen.
        var candidates = Enumerable.Range(0, ids.Count)
            .Where(i => ids[i] != target && ids[i] != Guid.Empty).ToArray();
        var preferred = candidates.Where(i => ids[i] == upstream).ToArray();
        if (preferred.Length > 0)
            return preferred.Length == 1 ? preferred[0] : -1;
        return candidates.Length == 1 ? candidates[0] : -1;
    }

    internal async Task<BeaconResult> VerifyAsync(long startTime, CancellationToken cancel = default)
    {
        if (_receiver is null) return new(BeaconState.Unknown, Detail);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            var source = await RefreshAsync(_receiver, _receiverId, _ssid, timeout.Token);
            if (source == ScanSource.Changed)
                return new(BeaconState.Unknown, "Der WLAN-Empfänger hat sich geändert.");
            // Auch nach Scanabschluss sind aktuelle Frequenz und BSSID Pflicht.
            // Im WinRT-Ersatzweg können die BSS-Daten vor dem Abschluss eintreffen.
            Task? scan = null;
            if (source == ScanSource.WinRT)
            {
                timeout.Token.ThrowIfCancellationRequested();
                scan = _receiver.ScanAsync().AsTask();
                ObserveFault(scan);
            }
            for (int attempt = 0; attempt < 22; attempt++)
            {
                timeout.Token.ThrowIfCancellationRequested();
                var check = Task.Run(() => NativeBeacon.Read(_receiverId, _ssid, startTime), timeout.Token);
                ObserveFault(check);
                var result = await check.WaitAsync(timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                if (scan is { IsCompleted: true }) await scan;
                if (_receiver.NetworkAdapter.NetworkAdapterId != _receiverId)
                    return new(BeaconState.Unknown, "Der WLAN-Empfänger hat sich geändert.");
                if (result.HasValue) return result.Value;
                await Task.Delay(500, timeout.Token);
            }
            return new(BeaconState.Unknown, "Kein aktuelles Signal vom zweiten WLAN-Adapter erhalten.");
        }
        catch (Exception ex) { return new(BeaconState.Unknown, ScanError(ex)); }
    }

    internal readonly record struct ScanReport(Guid Receiver, DateTimeOffset Timestamp, int Matches);

    // Der Bericht kann bereits aktualisiert sein, obwohl WinRT den Abschluss
    // noch nicht meldet. Während des Wartens keinen zweiten Scan auslösen.
    internal static async Task<int?> WaitForReportAsync(Task scan, Guid receiver, DateTimeOffset previous,
        DateTimeOffset began, Func<ScanReport> read, CancellationToken cancel)
    {
        ObserveFault(scan);
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            if (scan.IsCompleted) await scan;
            var report = read();
            cancel.ThrowIfCancellationRequested();
            if (receiver == Guid.Empty || report.Receiver != receiver ||
                report.Timestamp > DateTimeOffset.UtcNow || report.Matches < 0)
                return null;
            if (report.Timestamp > previous && report.Timestamp >= began)
            {
                if (scan.IsCompleted) await scan;
                return report.Matches;
            }
            var pause = Task.Delay(250, cancel);
            if (scan.IsCompleted) await pause;
            else await Task.WhenAny(scan, pause);
        }
    }

    private static void ObserveFault(Task task) =>
        _ = task.ContinueWith(done => _ = done.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    internal static BeaconResult Classify(int[]? frequencies)
    {
        if (frequencies is null)
            return new(BeaconState.Unknown, "Kein aktueller Funkbericht vom zweiten WLAN-Adapter.");
        if (frequencies.Length == 0)
            return new(BeaconState.Unknown, "Der zweite WLAN-Adapter konnte das neue Netz nicht empfangen.");
        if (frequencies.Length > 1)
            return new(BeaconState.Unknown, "Mehrere Netze haben diesen WLAN-Namen. Bitte einen anderen Namen wählen.");

        // Windows liefert die tatsächlich empfangene Mittenfrequenz in kHz.
        // Kanalnummern allein sind mehrdeutig. Auch 5935 MHz gehört zu 6 GHz.
        int khz = frequencies[0];
        if (khz is >= 5_150_000 and <= 5_895_000)
            return new(BeaconState.FiveGHz, $"5 GHz mit zweitem WLAN-Adapter bestätigt ({khz / 1000d:0.###} MHz).");
        if (khz is >= 2_400_000 and <= 2_500_000 or >= 5_925_000 and <= 7_125_000)
            return new(BeaconState.WrongBand, $"Falsches Funkband gemessen ({khz / 1000d:0.###} MHz).");
        return new(BeaconState.Unknown, "Windows meldet keine eindeutige WLAN-Frequenz.");
    }

    private static string ScanError(Exception ex) => ex switch
    {
        OperationCanceledException or TimeoutException => "Windows hat die Messung abgebrochen oder das Zeitlimit ist abgelaufen.",
        System.ComponentModel.Win32Exception e => $"Windows konnte das Testnetz nicht prüfen (WLAN-Fehler {e.NativeErrorCode}).",
        UnauthorizedAccessException => "Windows verweigert den WLAN-Scan. Standortzugriff prüfen und App im Vordergrund lassen.",
        _ => $"WLAN-Scan fehlgeschlagen (0x{ex.HResult:X8})."
    };
}

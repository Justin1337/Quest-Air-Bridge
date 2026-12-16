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
            var ids = adapters.Select(a => a.NetworkAdapter.NetworkAdapterId).ToArray();
            var index = ReceiverIndex(ids, upstreamGuid, targetGuid);
            if (index < 0)
                return new("Für die Funkprüfung fehlt ein eindeutig zugeordneter zweiter WLAN-Adapter.");

            var receiver = adapters[index];
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var began = DateTime.UtcNow.ToFileTimeUtc();
            var before = await ScanAsync(receiver, ids[index], ssid, timeout.Token);
            if (before is null)
                return new("Windows lieferte vor dem Start keinen aktuellen WLAN-Scan. Bitte erneut prüfen.");
            // Ein alter Eintrag der letzten Sitzung kann noch im Bericht
            // enthalten sein. Nur ein frisch empfangener Sender belegt eine
            // aktuelle Namenskollision. Nach Start bleibt der MAC-Abgleich Pflicht.
            if (before.Length > 0 && await Task.Run(() => NativeBeacon.Read(ids[index], ssid, began))
                    .WaitAsync(timeout.Token) is not null)
                return new("Der WLAN-Name ist bereits sichtbar. Bitte einen anderen Namen wählen oder den nächsten Scan abwarten.");
            return new("WLAN-Name ist frei.", receiver, ids[index], ssid);
        }
        catch (Exception ex) { return new(ScanError(ex)); }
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
            if (_receiver.NetworkAdapter.NetworkAdapterId != _receiverId)
                return new(BeaconState.Unknown, "Der WLAN-Empfänger hat sich geändert.");
            // Der WinRT-Abschluss kann ausbleiben, obwohl Windows den
            // Empfang bereits meldet. Der Windows-WLAN-Dienst stellt die
            // BSS-Daten unabhängig vom Abschluss dieser Aufgabe bereit.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            cancel.ThrowIfCancellationRequested();
            var scan = _receiver.ScanAsync().AsTask();
            _ = scan.ContinueWith(done => _ = done.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            for (int attempt = 0; attempt < 22; attempt++)
            {
                var result = await Task.Run(() => NativeBeacon.Read(_receiverId, _ssid, startTime))
                    .WaitAsync(timeout.Token);
                if (result.HasValue) return result.Value;
                if (scan.IsFaulted) await scan;
                await Task.Delay(500, timeout.Token);
            }
            return new(BeaconState.Unknown, "Kein aktuelles Signal vom zweiten WLAN-Adapter erhalten.");
        }
        catch (Exception ex) { return new(BeaconState.Unknown, ScanError(ex)); }
    }

    private static async Task<WiFiAvailableNetwork[]?> ScanAsync(WiFiAdapter receiver, Guid receiverId,
        string ssid, CancellationToken deadline)
    {
        deadline.ThrowIfCancellationRequested();
        if (receiver.NetworkAdapter.NetworkAdapterId != receiverId) return null;
        var started = DateTimeOffset.UtcNow;
        var scan = receiver.ScanAsync().AsTask();
        try { await scan.WaitAsync(deadline); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            // Ein verspäteter Scan hat keine Start-/Stop-Folgen. Seinen
            // möglichen Fehler dennoch beobachten und keinen weiteren starten.
            _ = scan.ContinueWith(completed => _ = completed.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            throw;
        }

        var report = receiver.NetworkReport;
        if (report is null || receiver.NetworkAdapter.NetworkAdapterId != receiverId ||
            report.Timestamp < started || report.Timestamp > DateTimeOffset.UtcNow)
            return null;

        // Keine SSIDs oder MAC-Adressen aus der Umgebung protokollieren.
        // Bereits zwei Treffer schließen eine eindeutige Bandzuordnung aus.
        return report.AvailableNetworks
            .Where(n => string.Equals(n.Ssid, ssid, StringComparison.Ordinal))
            .Take(2).ToArray();
    }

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
        OperationCanceledException => "Windows hat die Messung abgebrochen oder das Zeitlimit ist abgelaufen.",
        System.ComponentModel.Win32Exception e => $"Windows konnte das Testnetz nicht prüfen (WLAN-Fehler {e.NativeErrorCode}).",
        UnauthorizedAccessException => "Windows verweigert den WLAN-Scan. Standortzugriff prüfen und App im Vordergrund lassen.",
        _ => $"WLAN-Scan fehlgeschlagen (0x{ex.HResult:X8})."
    };
}

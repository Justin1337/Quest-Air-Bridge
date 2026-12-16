using AirBridge.Core;
using System.Diagnostics;

internal static class SessionContinuityCases
{
    internal static void Run()
    {
        var session = new SessionContinuity();
        int submitted = 0;
        Task<int> Submit() => Task.FromResult(++submitted);

        int first = session.Generation;
        Check(!session.Current && session.SubmitStopAsync(first, Submit).IsCanceled, "Kein Stopp vor dem Start");
        Check(session.Begin(first) && session.Current, "Start im laufenden Zyklus");
        BridgeStatus? notice = new("Verbindung beendet", "", "", "", "", "", "", "", true, false);
        var expected = notice;
        Check(session.TakeNotice(ref notice) == expected && notice == null, "Aktuellen Hinweis einmal anzeigen");
        notice = expected;
        Check(!session.PendingBeforeSleep(true, false), "Aktueller Start bleibt beobachtbar");
        var windows = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = session.SubmitStopAsync(first, () => windows.Task);
        session.Interrupt();
        Check(session.TakeNotice(ref notice) == null && notice == null, "Kein altes Aus vor der Diagnose");
        Check(session.PendingBeforeSleep(false, true) && session.PendingBeforeSleep(true, false) &&
              !session.PendingBeforeSleep(false, false), "Offener Start und Stopp bleiben nach Standby unklar");
        Check(!session.Current && !session.Begin(first), "Alter Start nach Standby");
        Check(session.SubmitStopAsync(first, Submit).IsCanceled && submitted == 0, "Kein nachgereichter Stopp");
        windows.SetResult(42);
        Check(late.IsCompletedSuccessfully && late.Result == 42 && !session.Current,
            "Verspätete Windows-Antwort darf den Zustand nicht erneuern");

        int second = session.Generation;
        Check(session.Begin(second) && !session.Begin(first) && session.Current, "Neuer Start bleibt gültig");
        Check(session.SubmitStopAsync(first, Submit).IsCanceled, "Alter Auftrag darf keine neue Sitzung stoppen");
        Check(session.SubmitStopAsync(second, Submit).Result == 1, "Genau ein neuer Stopp");
        session.Interrupt();
        session.Interrupt();
        Check(!session.Current && !session.Begin(second), "Weitere Unterbrechungen");

        // Der erste Messwert nach dem Standby hat keinen gültigen Vergleichswert.
        var bridge = new BridgeController();
        var sender = Guid.NewGuid();
        bridge.RecordTraffic(sender, 0, 0, 0);
        bridge.RecordTraffic(sender, Stopwatch.Frequency, 1000, 2000);
        Check(bridge.ReadTraffic() != null && bridge.ReadHistory() != null, "Messwerte vor dem Standby");
        bridge.InterruptForSleep();
        bridge.RecordTraffic(sender, 2 * Stopwatch.Frequency, 3000, 4000);
        Check(bridge.ReadTraffic() == null && bridge.ReadHistory() == null, "Altdaten nach Standby");
    }

    private static void Check(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException(detail);
    }
}

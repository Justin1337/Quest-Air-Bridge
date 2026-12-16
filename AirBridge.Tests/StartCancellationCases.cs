using AirBridge.Core;
using Windows.Networking.NetworkOperators;

internal static class StartCancellationCases
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    internal static void Run()
    {
        CheckNotices();
        CheckTransitionsAsync().GetAwaiter().GetResult();
        CheckCancellationAsync().GetAwaiter().GetResult();
    }

    private static async Task CheckTransitionsAsync()
    {
        var states = Enum.GetValues<TetheringOperationalState>();
        foreach (var first in states)
        foreach (var next in states)
        {
            var reads = 0;
            var result = await StartOwnership.ConfirmTransitionAsync(first, () =>
            {
                if (++reads > 1) throw new InvalidOperationException("Mehrfache Nachprüfung des Hotspot-Zustands.");
                return Task.FromResult(next);
            });
            bool transitioning = first == TetheringOperationalState.InTransition;
            if (reads != (transitioning ? 1 : 0) || result != (transitioning ? next : first))
                throw new InvalidOperationException($"Unerwartete Startbestätigung für {first} → {next}.");
        }
    }

    private static void CheckNotices()
    {
        var denied = new BridgeStatus("Start abgelehnt", "Windows-Fehler", "", "", "", "", "", "", false, false);
        foreach (var result in new[] { denied, denied with { State = "Stopfehler", CanStop = true },
                     denied with { State = "Verbindung beendet", Detail = "Sender entfernt", CanStart = true } })
        {
            if (BridgeController.PendingNotice(result, false) != result ||
                BridgeController.PendingNotice(result, true) is not null)
                throw new InvalidOperationException("Verspätete Hinweise fehlen oder überdecken einen laufenden Vorgang.");
        }

        // Die Anzeige muss eine aktive Sitzung frisch prüfen.
        foreach (var result in new[] { denied with { State = "Aus" }, denied with { PendingShutdown = true },
                     denied with { State = "Air Bridge aktiv", WifiActive = true, MonitorActive = true } })
            if (BridgeController.PendingNotice(result, false) is not null)
                throw new InvalidOperationException("Ein veralteter Hotspot-Zustand bleibt als Hinweis stehen.");
    }

    private static async Task CheckCancellationAsync()
    {
        var calls = 0;
        var skipped = BridgeController.SubmitStartAsync(() => Task.FromResult(++calls), new CancellationToken(true));
        var skippedType = await CancellationTypeAsync(skipped);
        if (calls != 0)
            throw new InvalidOperationException("Trotz Abbruch vor dem Start wurde Windows aufgerufen.");

        // Ein Abbruch durch Windows nach dem Aufruf ist kein Beweis, dass nie gesendet wurde.
        var canceled = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent = await SubmitThenCancelAsync(canceled.Task);
        canceled.SetCanceled();
        if (await CancellationTypeAsync(sent) == skippedType)
            throw new InvalidOperationException("Windows-Abbruch und übersprungener Start sind nicht unterscheidbar.");

        var failed = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failedStart = await SubmitThenCancelAsync(failed.Task);
        var error = new InvalidOperationException("Windows meldet verspäteten Fehler");
        failed.SetException(error);
        try
        {
            await failedStart.WaitAsync(Limit);
            throw new InvalidOperationException("Der Abbruch hat den tatsächlichen Startfehler verdeckt.");
        }
        catch (InvalidOperationException ex) when (ReferenceEquals(ex, error)) { }

        await CheckLateResultAsync(TetheringOperationStatus.Success, TetheringOperationalState.On, true);
        // Der Stopp ist vorgemerkt. Ein fremdes On nach Off darf ihn nicht auslösen.
        await CheckLateResultAsync(TetheringOperationStatus.Success, TetheringOperationalState.Off, false);
        await CheckLateResultAsync(TetheringOperationStatus.AlreadyOn, TetheringOperationalState.On, false);
    }

    private static async Task<Type> CancellationTypeAsync(Task task)
    {
        try { await task.WaitAsync(Limit); }
        catch (OperationCanceledException ex) { return ex.GetType(); }
        throw new InvalidOperationException("Abbruch wurde als Erfolg gemeldet.");
    }

    // Erst nach Eintritt in den simulierten Windows-Aufruf abbrechen, ohne Zeitannahmen.
    private static async Task<Task<T>> SubmitThenCancelAsync<T>(Task<T> reply)
    {
        using var cancel = new CancellationTokenSource();
        var submitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = BridgeController.SubmitStartAsync(() =>
        {
            submitted.SetResult();
            return reply;
        }, cancel.Token);
        await submitted.Task.WaitAsync(Limit);
        cancel.Cancel();
        if (start.IsCompleted)
            throw new InvalidOperationException("Ein bereits gestarteter Windows-Aufruf wurde vorzeitig abgeschlossen.");
        return start;
    }

    private static async Task CheckLateResultAsync(TetheringOperationStatus status,
        TetheringOperationalState state, bool mayStop)
    {
        var reply = new TaskCompletionSource<TetheringOperationStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = await SubmitThenCancelAsync(reply.Task);
        using var gate = new SemaphoreSlim(1, 1);
        Task? current = start;
        var handled = 0;
        async Task Finish()
        {
            current = null;
            handled++;
            var actual = await start;
            var confirmed = await StartOwnership.ConfirmTransitionAsync(state,
                () => Task.FromResult(TetheringOperationalState.On));
            if (actual != status || StartOwnership.MayOwn(actual, confirmed) != mayStop)
                throw new InvalidOperationException("Falsche Stoppentscheidung nach verspäteter Windows-Antwort.");
        }

        var observer = BridgeController.ObserveAfterTimeoutAsync(start, gate, () => current, Finish);
        reply.SetResult(status);
        await observer.WaitAsync(Limit);
        await BridgeController.ObserveAfterTimeoutAsync(start, gate, () => current, Finish).WaitAsync(Limit);
        if (handled != 1 || current is not null || gate.CurrentCount != 1)
            throw new InvalidOperationException("Die verspätete Windows-Antwort wurde nicht genau einmal verarbeitet.");
    }
}

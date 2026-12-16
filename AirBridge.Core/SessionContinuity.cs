namespace AirBridge.Core;

// Ein Start kann die Sitzung nur innerhalb derselben Wachphase begründen.
// Nur die Systemmeldung ändert den Zähler außerhalb der Sitzungssperre.
internal sealed class SessionContinuity
{
    private int _generation;
    private int _started = -1;

    internal int Generation => Volatile.Read(ref _generation);
    internal bool Current => Volatile.Read(ref _started) == Generation;
    internal void Interrupt() => Interlocked.Increment(ref _generation);

    internal bool PendingBeforeSleep(bool starting, bool stopping) => (starting || stopping) && !Current;

    // Ein veralteter Hinweis darf die Diagnose nach dem Aufwachen nicht ersetzen.
    internal BridgeStatus? TakeNotice(ref BridgeStatus? notice)
    {
        var result = notice;
        notice = null;
        return Current ? result : null;
    }

    internal bool Begin(int generation)
    {
        if (generation != Generation) return false;
        Volatile.Write(ref _started, generation);
        return Current;
    }

    // Direkt vor der Übergabe an Windows erneut prüfen. Bereits übergebene
    // Aufrufe werden weiter bis zum tatsächlichen Ergebnis beobachtet.
    internal Task<T> SubmitStopAsync<T>(int generation, Func<Task<T>> submit) =>
        generation == Generation && Current ? submit() : Task.FromCanceled<T>(new CancellationToken(true));
}

using Tuning = AirBridge.Core.PerformanceTuning;
using Fake = PerformanceCases.FakeSystem;
using Priority = System.Diagnostics.ProcessPriorityClass;

// Jede simulierte Unterbrechung verwendet nur das zuletzt gesicherte Journal.
internal static class PerformanceResumeCases
{
    internal static void Run()
    {
        const int size = 64;
        var start = new Fake();
        start.Running.Clear();
        var original = start.Active;
        for (int id = 1; id <= size; id++)
            start.Running[id] = new(id, 1000 + id, Priority.Normal,
                id % 2 == 0 ? Priority.BelowNormal : Priority.AboveNormal);
        new Tuning(start).Refresh();
        if (start.Log is not { Processes.Length: size, Power: not null })
            throw new InvalidOperationException("Vollständiges Ausgangsjournal fehlt.");

        Fake Snapshot(Fake source)
        {
            var copy = new Fake { Log = source.Log, Active = source.Active };
            copy.Running.Clear();
            foreach (var item in source.Running) copy.Running.Add(item.Key, item.Value);
            return copy;
        }

        for (int next = 1; next <= size; next++)
        {
            var system = Snapshot(start);
            Fake? stopped = null;
            system.BeforeRead = id =>
            {
                if (id == next) stopped ??= Snapshot(system);
            };
            using (var first = new Tuning(system)) first.RestoreStale();
            if (stopped is null) throw new InvalidOperationException("Unterbrechung nicht erreicht.");

            // Für die schon freigegebenen Programme wählt der Benutzer
            // anschließend selbst denselben Wert wie zuvor der Wächter.
            for (int id = 1; id < next; id++)
            {
                var previous = stopped.Running[id];
                if (previous.Priority != Priority.Normal) throw new InvalidOperationException("Rücknahme fehlt.");
                stopped.Running[id] = previous with { Priority = previous.Target };
            }
            using var retry = new Tuning(stopped);
            retry.RestoreStale();
            if (retry.HadErrors || retry.RestorePending || stopped.Log != null || stopped.Active != original ||
                stopped.Edits != size - next + 2 ||
                stopped.Running.Values.Any(c => c.Priority != (c.Pid < next ? c.Target : Priority.Normal)))
                throw new InvalidOperationException($"Wiederanlauf vor Prozess {next} hat die falschen Werte geändert.");
        }
    }
}

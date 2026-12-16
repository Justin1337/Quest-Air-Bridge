using AirBridge.Core;
using System.ComponentModel;
using System.Diagnostics;

// Der Vergleich liest nur. Keine Namen, Kennungen, Pfade oder Prioritäten
// ins Testprotokoll schreiben und keine Einstellungen verändern.
internal static class ProcessBenchmark
{
    internal static void Check()
    {
        // Eine PID kann trotz Prozessende noch geöffnet werden. Unlesbare
        // Exitcodes und STILL_ACTIVE dürfen den Journaleintrag nicht verwerfen.
        if (!PerformanceProcesses.ExitConfirmed(true, 0) || !PerformanceProcesses.ExitConfirmed(true, 1) ||
            PerformanceProcesses.ExitConfirmed(true, 259) || PerformanceProcesses.ExitConfirmed(false, 0))
            throw new InvalidOperationException("Prozessende nicht eindeutig erkannt");
        if (!PerformanceTuning.IsListed("VRServer") ||
            !PerformanceTuning.IsListed("VirtualDesktop.Streamer") ||
            PerformanceTuning.IsListed("steamwebhelper_copy"))
            throw new InvalidOperationException("Namensvergleich");
        var buffer = new List<int> { -1 };
        var selected = PerformanceProcesses.Candidates(Environment.ProcessId, buffer);
        if (!ReferenceEquals(buffer, selected) || selected.Contains(-1) || !selected.Contains(Environment.ProcessId))
            throw new InvalidOperationException("Prozessliste wurde nicht vollständig aktualisiert");
        using var owner = Process.GetCurrentProcess();
        if (!string.Equals(PerformanceProcesses.ImagePath(owner.SafeHandle),
                           Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Prozesspfad stimmt nicht überein");
    }

    private static HashSet<int> Legacy(int front)
    {
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id == front || PerformanceTuning.IsListed(process.ProcessName)) ids.Add(process.Id);
            }
        }
        return ids;
    }

    internal static int Run()
    {
        Check();
        var front = PerformanceProcesses.Foreground();
        // Nur den gemeinsamen Kandidatenbestand vergleichen. Während der
        // Messung neu gestartete oder beendete Programme getrennt behandeln.
        var before = Legacy(front);
        var selected = PerformanceProcesses.Candidates(front, new(16));
        var after = Legacy(front);
        before.IntersectWith(after);
        if (!before.IsSubsetOf(selected)) return 2;
        using var owner = Process.GetCurrentProcess();
        int session = owner.SessionId;
        void Previous()
        {
            foreach (var pid in Legacy(front))
            {
                try
                {
                    using var p = Process.GetProcessById(pid);
                    if (p.SessionId != session) continue;
                    var name = p.ProcessName;
                    bool active = p.Id == PerformanceProcesses.Foreground();
                    var path = PerformanceTuning.IsListed(name) ? null : p.MainModule?.FileName;
                    if (PerformanceTuning.Classify(name, active, path, true) != null)
                    {
                        _ = p.StartTime;
                        _ = p.PriorityClass;
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException) { }
            }
        }
        void Current()
        {
            foreach (var pid in PerformanceProcesses.Candidates(front, selected))
            {
                try { _ = PerformanceProcesses.Read(pid, true); }
                catch (Win32Exception) { }
            }
        }

        for (var i = 0; i < 4; i++) { Previous(); Current(); }
        var previous = new long[31];
        var current = new long[31];
        long oldBytes = 0, newBytes = 0;
        for (var i = 0; i < previous.Length; i++)
        {
            if (i % 2 == 0) oldBytes += Measure(Previous, out previous[i]);
            newBytes += Measure(Current, out current[i]);
            if (i % 2 == 1) oldBytes += Measure(Previous, out previous[i]);
        }
        Print("Prozessobjekte", previous, oldBytes);
        Print("Vorauswahl", current, newBytes);
        return 0;
    }

    private static long Measure(Action read, out long elapsed)
    {
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var started = Stopwatch.GetTimestamp();
        read();
        elapsed = Stopwatch.GetTimestamp() - started;
        return GC.GetAllocatedBytesForCurrentThread() - bytes;
    }

    private static void Print(string label, long[] samples, long bytes)
    {
        Array.Sort(samples);
        double ms = 1000d / Stopwatch.Frequency;
        Console.WriteLine($"{label} | n={samples.Length} | Median {ms * samples[15]:F3} ms | " +
                          $"P95 {ms * samples[29]:F3} ms | .NET {bytes / samples.Length} Byte/Aufruf");
    }
}

using AirBridge.Core;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AirBridge.App;

// Dieser Prozess besitzt die Änderungen. Stirbt die GUI, schließt Windows die
// Eingabepipe und der Wächter kann unabhängig vom WPF-Dispatcher zurücksetzen.
internal static class PerformanceGuard
{
    internal enum Result { Restored, Unavailable, RestorePending }
    internal sealed record Snapshot(int Boosted, int Lowered, bool Ultimate, bool Limited,
        PowerPlanReason Reason = PowerPlanReason.Unknown);
    private static readonly Encoding PipeEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    internal static async Task<Result> RunAsync(bool restoreOnly, IProgress<Snapshot> progress,
        CancellationToken stop, bool desktop = false)
    {
        if (stop.IsCancellationRequested) return Result.Restored;
        using var owner = Process.GetCurrentProcess();
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = PipeEncoding, StandardOutputEncoding = PipeEncoding
        };
        info.ArgumentList.Add("--session-guard");
        info.ArgumentList.Add(owner.Id.ToString());
        info.ArgumentList.Add(owner.StartTime.ToUniversalTime().ToFileTimeUtc().ToString());
        using var child = Process.Start(info) ?? throw new IOException();
        var input = child.StandardInput;
        using var output = child.StandardOutput;
        int closed = 0;
        void CloseInput()
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            try { input.Dispose(); }
            catch (IOException) { /* Der Wächter hat sich bereits beendet. */ }
        }
        try
        {
            bool restore = restoreOnly || stop.IsCancellationRequested;
            await input.WriteLineAsync(restore ? "restore" : desktop ? "desktop" : "session").ConfigureAwait(false);
            await input.FlushAsync().ConfigureAwait(false);
            // Nur eine laufende Sitzung hält die Pipe offen. EOF löst die Rücknahme aus.
            if (restore) CloseInput();
            using var registration = stop.Register(CloseInput);
            while (await output.ReadLineAsync().ConfigureAwait(false) is { } line)
                if (JsonSerializer.Deserialize<Snapshot>(line) is { } status) progress.Report(status);
        }
        catch (IOException) { /* Auch bei einem Pipe-Abbruch entscheidet der Exitcode. */ }
        finally { CloseInput(); }
        await child.WaitForExitAsync().ConfigureAwait(false);
        return child.ExitCode switch
        {
            0 => Result.Restored,
            3 => Result.RestorePending,
            _ => Result.Unavailable
        };
    }

    private static void WaitForStop(StreamReader input)
    {
        // Windows kann ein geschlossenes Pipe-Ende als EOF oder als Lesefehler melden.
        try { input.ReadLine(); }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    internal static int Watch(int ownerId, long started, Func<bool, PerformanceTuning>? createTuning = null)
    {
        try
        {
            if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return 1;
            using var owner = Process.GetProcessById(ownerId);
            if (owner.Id == Environment.ProcessId || owner.StartTime.ToUniversalTime().ToFileTimeUtc() != started ||
                !string.Equals(owner.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                return 1;

            // Ein Testwächter mit simuliertem System soll keine echte Sitzung sperren.
            using var mutex = new Mutex(false, createTuning is null ? @"Local\QuestAirBridge.Performance" : null);
            try { if (!mutex.WaitOne(TimeSpan.FromSeconds(4))) return 2; }
            catch (AbandonedMutexException) { /* Voriger Wächter wurde abgebrochen. */ }
            try
            {
                // WinExe und Konsole verwenden dasselbe Protokoll, unabhängig von der Codepage.
                using var input = new StreamReader(Console.OpenStandardInput(), PipeEncoding,
                    detectEncodingFromByteOrderMarks: true);
                var command = input.ReadLine();
                if (command is not ("restore" or "session" or "desktop") || owner.HasExited) return 1;
                bool desktop = command == "desktop";
                var tuning = createTuning is null ? new PerformanceTuning(desktop) : createTuning(desktop);
                try
                {
                    tuning.RestoreStale();
                    if (command != "restore" && !tuning.Finished)
                    {
                        using var output = Console.OpenStandardOutput();
                        var closed = Task.Run(() => WaitForStop(input));
                        // Nur WaitForStop liest die Pipe. Auch während einer Sicherung
                        // kann der Benutzer ausschalten oder die App beendet werden.
                        Func<bool> stopRequested = () => closed.IsCompleted || owner.HasExited;
                        Snapshot? reported = null;
                        while (!closed.Wait(20))
                        {
                            tuning.Refresh(stopRequested);
                            if (tuning.Finished || closed.IsCompleted) break;
                            // Unveränderte Werte erfordern weder IPC noch eine neue WPF-Anzeige.
                            var current = new Snapshot(tuning.BoostedCount, tuning.LoweredCount,
                                tuning.UltimateActive, tuning.HadErrors, tuning.PlanReason);
                            if (current != reported)
                            {
                                try
                                {
                                    output.Write(JsonSerializer.SerializeToUtf8Bytes(current));
                                    output.WriteByte((byte)'\n');
                                    output.Flush();
                                }
                                catch (IOException) { break; } // Elternprozess beendet, sofort zurücknehmen.
                                reported = current;
                            }
                            if (closed.Wait(TimeSpan.FromSeconds(8))) break;
                        }
                    }
                }
                finally
                {
                    // Altjournal und Schreibfehler lösen bereits einen ersten
                    // Rückbau aus. Höchstens einmal vor dem Exitcode nachholen.
                    if (!tuning.Finished) tuning.Dispose();
                    if (tuning.RestorePending)
                    {
                        Thread.Sleep(250);
                        tuning.Dispose();
                    }
                }
                return tuning.RestorePending ? 3 : 0;
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch (Exception) { return 1; }
    }
}

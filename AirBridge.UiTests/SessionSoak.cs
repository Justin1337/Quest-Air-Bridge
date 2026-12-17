using AirBridge.App;
using System.Diagnostics;
using System.Windows.Threading;

// Derselbe Dispatcher und dieselben Zeitgeber wie in der App. Kein sichtbares
// Fenster, kein echter Sender, keine Energie-, Autostart- oder Treiberänderung.
internal static partial class SessionUiCases
{
    internal static void Soak(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var run = Dispatcher.CurrentDispatcher.InvokeAsync(() => SoakAsync(duration)).Task.Unwrap();
        using var limit = new CancellationTokenSource(duration + TimeSpan.FromMinutes(2));
        using var guard = limit.Token.Register(() => frame.Continue = false);
        _ = run.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        if (!run.IsCompleted) throw new TimeoutException("WPF-Dauerlauf ohne Abschluss.");
        run.GetAwaiter().GetResult();
    }

    private static async Task SoakAsync(TimeSpan duration)
    {
        using var process = Process.GetCurrentProcess();
        var session = new FakeSession { Sender = Task.FromResult<bool?>(true) };
        session.Stopping.SetResult(Ready);
        var window = new MainWindow(false, false, session)
        {
            HasPerformanceJournal = () => false,
            SaveLanguage = _ => { }
        };
        var started = Stopwatch.StartNew();
        window.SsidBox.Text = "Quest-Test";
        window.PasswordBox.Password = new string('x', 20);
        await window.InitializeSessionAsync();
        var closed = false;
        window.Closed += (_, _) => closed = true;
        int cycles = 0;
        void Report(string stage)
        {
            process.Refresh();
            Console.WriteLine($"{stage} elapsed_s={(int)started.Elapsed.TotalSeconds} " +
                $"cycles={cycles} starts={session.Starts} stops={session.Stops} " +
                $"local={session.SenderChecks} full={session.FullChecks} " +
                $"working_kib={process.WorkingSet64 / 1024} handles={process.HandleCount} " +
                $"cpu_ms={(long)process.TotalProcessorTime.TotalMilliseconds}");
        }

        void Start()
        {
            Click(window.StartButton);
            Check(session.Starts == session.Stops + 1 && window.StopButton.IsEnabled &&
                window.WifiWaves.Stroke.ToString() == "#FF59E6C6", "Start im Dauerlauf");
        }

        async Task Stop()
        {
            Click(window.StopButton);
            await Dispatcher.Yield(DispatcherPriority.Background);
            Check(session.Starts == session.Stops && window.StartButton.IsEnabled &&
                window.QrImage.Source is null && window.WifiWaves.Stroke.ToString() == "#FFFF737D",
                "Stopp im Dauerlauf");
        }

        Start();
        Report("BEGIN");
        while (started.Elapsed < duration)
        {
            int before = session.SenderChecks + session.FullChecks;
            Click(window.MenuButton);
            Click(window.QrButton);
            Check(window.QrImage.Source != null, "QR-Code fehlt im Dauerlauf");
            Click(window.MenuCloseButton);
            Check(window.QrImage.Source == null, "Verdeckter QR-Code blieb erhalten");
            window.SetLanguage(cycles % 2 == 0);
            // Einmal pro Minute kontrollieren, dass die echte WPF-Überwachung
            // weiterhin tickt. Bei langen Läufen alle fünf Minuten neu starten.
            var left = duration - started.Elapsed;
            if (left <= TimeSpan.Zero) break;
            await Task.Delay(left > TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : left);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (left >= TimeSpan.FromSeconds(5))
                Check(session.SenderChecks + session.FullChecks > before, "Zeitgeber steht");
            Check(!closed && session.Stops + 1 == session.Starts && window.StopButton.IsEnabled,
                "Unerwarteter Sitzungswechsel");
            cycles++;
            if (cycles % 5 == 0 && started.Elapsed < duration)
            {
                await Stop();
                Start();
            }
            Report("TICK");
        }
        await Stop();
        window.Close();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(closed && session.Starts == session.Stops, "Sitzung nicht geschlossen");
        Report("PASS");
    }
}

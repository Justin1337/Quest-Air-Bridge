using AirBridge.App;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class TrayCases
{
    // Optionaler Windows-Test. Kein Hauptfenster, kein Autostart und kein Hotspot.
    internal static void CheckShell()
    {
        var host = new Window { ShowInTaskbar = false };
        var handle = new WindowInteropHelper(host).EnsureHandle();
        try
        {
            DisplayCases.VerifyDpi(handle);
            for (int i = 0; i < 2; i++)
            {
                using var icon = new TrayIcon(handle, (_, _) => { }, () => { }, () => { });
                Check(icon.Available, "Windows hat das Symbol nicht angenommen");
                icon.Update("Quest Air Bridge · Test");
                Check(icon.Available && !host.IsVisible, "Statusänderung");
                icon.Dispose();
                Check(!icon.Available, "Symbol freigegeben");
            }
        }
        finally { host.Close(); }
        Console.WriteLine("Windows-Symbol zweimal hinzugefügt, aktualisiert und entfernt");
        CheckMenuLifetime();

        // Wirkliche Fensterlebensdauer ohne Fokuswechsel, sichtbare Oberfläche oder Funkzugriff.
        var fake = new SessionUiCases.FakeSession { Sender = Task.FromResult<bool?>(true) };
        var window = new MainWindow(false, false, fake)
        {
            Opacity = 0, ShowActivated = false, ShowInTaskbar = false, HasPerformanceJournal = () => false
        };
        try
        {
            var ready = window.StartDesktopAsync(true);
            Check(ready.IsCompletedSuccessfully && !window.IsVisible && window.CanShowQuickMenu &&
                  fake.Diagnoses == 1, "Start im Infobereich");
            DisplayCases.CheckRestoration(window);
            // Ein endgültiger Ausfall darf den Fokus nicht vom Spiel holen.
            window.ShowActivated = true;
            window.ShowIfNoTray();
            window.ShowIfNoTray();
            Check(window.IsVisible && !window.CanShowQuickMenu && !window.IsActive && window.ShowActivated &&
                  fake.Diagnoses == 1 && fake.Starts == 0, "Erreichbar ohne Aktivierung oder zweite Diagnose");
            window.ShowActivated = false;
            window.MinimizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!window.IsVisible && window.CanShowQuickMenu, "Nach Rückkehr der Taskleiste wieder minimierbar");
            for (int i = 0; i < 2; i++)
            {
                window.Show();
                Check(window.IsVisible && !window.CanShowQuickMenu, "Fenster aus dem Infobereich zurückgeholt");
                window.MinimizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!window.IsVisible && window.CanShowQuickMenu && fake.Diagnoses == 1 && fake.Starts == 0,
                    "Ohne erneuten Start minimiert");
            }
            fake.Stopping.SetResult(fake.Diagnosis.Result);
            window.RunQuickAction(TrayMenu.Action.Start);
            for (int i = 0; i < 8; i++)
            {
                fake.Traffic = $"↑ {i}.5 Mbit/s";
                Check(window.PollAsync().IsCompletedSuccessfully, "Senderprüfung im Hintergrund");
            }
            Check(fake.SenderChecks == 8 && fake.TrafficReads == 0 && fake.HistoryReads == 0,
                  "Sender läuft, Darstellung wartet");
            window.Show();
            Check(fake.TrafficReads == 1 && window.TrafficText.Text == "↑ 7,5 Mbit/s" &&
                  window.TrafficPanel.Visibility == Visibility.Visible, "Neuester Wert bei Rückkehr");
            window.MinimizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            fake.TrafficExpired = true;
            fake.Sender = Task.FromResult<bool?>(null);
            Check(window.PollAsync().IsCompletedSuccessfully && fake.TrafficReads == 1 &&
                  fake.HistoryReads == 0, "Kein verdeckter Abruf während der Messpause");
            window.Show();
            Check(!window.IsActive && fake.TrafficReads == 2 && fake.SenderChecks == 9 &&
                  window.TrafficText.Text == (string)window.FindResource("UiTrafficPending") &&
                  window.QrButton.IsEnabled, "Veraltete Rate bei Rückkehr ohne erfolgreiche Zwischenprüfung");
            window.MinimizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.RunQuickAction(TrayMenu.Action.Stop);
            window.Show();
            Check(fake.Stops == 1 && fake.TrafficReads == 2 && window.TrafficPanel.Visibility == Visibility.Collapsed,
                  "Keine alten Daten nach Stopp im Infobereich");
        }
        finally { window.Close(); }
        Console.WriteLine("Minimierter Start, zweimaliger Fensterwechsel und Schließen OK");
    }

    private static void CheckMenuLifetime()
    {
        var store = new StartupCases.MemoryStore();
        var menu = new TrayMenu(new StartupSettings(store, () => @"C:\Test\AirBridge.Quest3.exe"))
        {
            Opacity = 0, ShowActivated = false, IsHitTestVisible = false, Topmost = false,
            Left = -30000, Top = -30000
        };
        // Die Schaltflächen melden nur Befehle. Es läuft keine echte Sitzung.
        var actions = new List<TrayMenu.Action>();
        menu.Requested += actions.Add;
        int hidden = 0;
        menu.IsVisibleChanged += (_, e) => { if (e.NewValue is false) hidden++; };
        void CheckOpen(string step) => Check(menu.IsVisible && !menu.IsActive && hidden == 0, step);
        void Render(bool active) => menu.Refresh(false, active ? "Aktiv" : "Bereit", active,
            !active, active, false, true, "", false, active);
        try
        {
            Render(false);
            menu.ReadStartup();
            menu.Show();
            menu.Start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render(true);
            CheckOpen("Kurzmenü bleibt beim Start offen");
            Click(menu.Performance, true);
            Click(menu.Performance, false);
            CheckOpen("Leistungsmodus zweimal im selben Kurzmenü geschaltet");
            menu.Stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render(false);
            CheckOpen("Kurzmenü bleibt beim Stopp offen");
            Check(actions.SequenceEqual([TrayMenu.Action.Start, TrayMenu.Action.Performance,
                TrayMenu.Action.Performance, TrayMenu.Action.Stop]), "Jeder Befehl genau einmal");

            Click(menu.LaunchAtLogin, true);
            Click(menu.Minimized, true);
            Check(store.Command?.EndsWith("--autostart-minimized") == true, "Minimierter Start gespeichert");
            Click(menu.Normal, true);
            Check(store.Command?.EndsWith("--autostart") == true, "Normaler Start gespeichert");
            CheckOpen("Autostart und Fensterwahl im selben Kurzmenü");

            // Ein anderer Vorgang entfernt den Eintrag zwischen Anzeige und Klick.
            store.Command = null;
            int before = store.Writes;
            Click(menu.Minimized, true);
            Check(store.Command is null && store.Writes == before && menu.LaunchAtLogin.IsChecked == false &&
                  menu.Normal.IsChecked == true && (string)menu.LaunchAtLogin.Content == "Autostart nicht gespeichert",
                "Änderungskonflikt im Menü sichtbar, ursprüngliche Fensterwahl erhalten");
            CheckOpen("Kein Schließen bei einem Speicherfehler");
            Click(menu.LaunchAtLogin, true);
            Check(store.Command?.EndsWith("--autostart") == true &&
                  (string)menu.LaunchAtLogin.Content == "Mit Windows starten", "Erneuter Versuch entfernt Hinweis");
            Click(menu.LaunchAtLogin, false);
            Check(store.Command is null && !menu.LaunchOptions.IsEnabled, "Autostart wieder aus");
            CheckOpen("Erneute Änderungen ohne erneutes Öffnen");

            var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu)!,
                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            menu.RaiseEvent(escape);
            Check(escape.Handled && !menu.IsVisible && hidden == 1, "Esc schließt das Kurzmenü");
            menu.Show();
            // Deaktivierung durch einen Außenklick simulieren, ohne den Fokus zu verschieben.
            typeof(Window).GetMethod("OnDeactivated", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!.Invoke(menu, [EventArgs.Empty]);
            Check(!menu.IsVisible && hidden == 2 && actions.Count == 4, "Fokuswechsel schließt ohne Befehl");
            menu.Show();
            menu.RestoreButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!menu.IsVisible && hidden == 3 && actions.Count == 5 && actions[^1] == TrayMenu.Action.Restore,
                "Wiederherstellen schließt das Kurzmenü");
            menu.Show();
            menu.ExitApp.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!menu.IsVisible && hidden == 4 && actions.Count == 6 && actions[^1] == TrayMenu.Action.Exit,
                "Beenden schließt das Kurzmenü");
        }
        finally { menu.Finish(); }
        Console.WriteLine("Kurzmenü bleibt bei Änderungen offen, vier Schließwege geprüft");
    }

    internal static void Run(string? target)
    {
        DisplayCases.Run();
        CheckRegistration();
        CheckAutomation();
        CheckWakeDuringRecovery();
        foreach (var phase in Enum.GetValues<ExitPhase>()) CheckSleepDuringExit(phase);
        foreach (var (message, kind) in new (int, TrayIcon.Input)[] {
            (0x0202, TrayIcon.Input.Left), (0x0400, TrayIcon.Input.Left), (0x0203, TrayIcon.Input.Restore),
            (0x0205, TrayIcon.Input.Context), (0x007b, TrayIcon.Input.Context), (0x0401, TrayIcon.Input.Keyboard) })
        {
            nint point = (-91 << 16) | unchecked((ushort)-1730);
            Check(TrayIcon.Decode(point, (TrayIcon.IconId << 16) | message) == (kind, -1730, -91), "Eingabe");
            Check(TrayIcon.Decode(point, message).Kind == TrayIcon.Input.None, "Fremdes Symbol");
        }
        foreach (double scale in new[] { 1, 1.25, 1.5, 2, 3 })
        foreach (int left in new[] { -1920, 0, 1920 })
        foreach (var (width, height) in new[] { (1920, 1040), (600, 350) })
        foreach (var (x, y) in new[] { (left, -100), (left + width, height - 60) })
        {
            var b = MainWindow.FitMenu(x, y, left, -100, left + width, height - 100, scale);
            Check(b.X >= left && b.X + b.Width <= left + width && b.Y >= -100 && b.Y + b.Height <= height - 100,
                "Menü innerhalb der Arbeitsfläche");
        }

        var memory = new StartupCases.MemoryStore();
        var menu = new TrayMenu(new StartupSettings(memory, () => @"C:\Test\AirBridge.Quest3.exe"));
        foreach (var en in new[] { false, true })
        {
            menu.Refresh(en, en ? "Ready to start" : "Bereit zum Start", false,
                true, false, false, true, "", false, false);
            menu.ReadStartup();
            Check(menu.Start.IsEnabled && !menu.Stop.IsEnabled && menu.RadioIndicator.Fill == Brushes.LightCoral &&
                (string)menu.RestoreButton.Content == (en ? "Restore window" : "Fenster wiederherstellen"), "Leerlauf");
            Check(!menu.LaunchOptions.IsEnabled && menu.LaunchAtLogin.IsChecked == false, "Autostart aus");
            Click(menu.LaunchAtLogin, true);
            Click(menu.Minimized, true);
            Check(menu.LaunchOptions.IsEnabled && memory.Command!.EndsWith("--autostart-minimized"), "Minimiert");
            Click(menu.LaunchAtLogin, false);
            Check(memory.Command == null && menu.Minimized.IsChecked == true, "Präferenz bleibt erhalten");
            Click(menu.LaunchAtLogin, true);
            Check(memory.Command!.EndsWith("--autostart-minimized"), "Letzte Wahl");
            CheckDeviceCount(menu, en, target);
            Click(menu.Normal, true);
            Check(memory.Command!.EndsWith("--autostart"), "Normal");
            Click(menu.LaunchAtLogin, false);
        }
        menu.Finish();
        Console.WriteLine("Kurzmenü DE/EN, Position, Shell-Eingaben und Autostart im Speicher OK");
    }

    // Die Rücknahme beim Programmstart kann eine Standby-Phase überdauern.
    private static void CheckWakeDuringRecovery()
    {
        var fake = new SessionUiCases.FakeSession();
        var recovery = new TaskCompletionSource<PerformanceGuard.Result>();
        var calls = new List<bool>();
        CancellationToken first = default;
        var window = new MainWindow(false, false, fake)
        {
            HasPerformanceJournal = () => calls.Count < 2,
            RunPerformance = (restore, _, token, _) =>
            {
                calls.Add(restore);
                if (calls.Count > 1) return Task.FromResult(PerformanceGuard.Result.Restored);
                first = token;
                return recovery.Task;
            }
        };
        var memory = new StartupCases.MemoryStore();
        var menu = new TrayMenu(new StartupSettings(memory, () => @"C:\Test\AirBridge.Quest3.exe"));
        menu.Requested += window.RunQuickAction;
        try
        {
            var initializing = window.InitializeSessionAsync();
            Check(!initializing.IsCompleted && fake.Diagnoses == 0, "Rücknahme vor der ersten Diagnose");
            window.SuspendSession();
            window.PopulateQuickMenu(menu);
            Check(menu.Status.Text == "Standby" && !menu.Start.IsEnabled && !menu.Stop.IsEnabled &&
                  !menu.Performance.IsEnabled && menu.Performance.IsChecked == false,
                "Im Standby sind die Sitzungsaktionen im Kurzmenü gesperrt");
            window.RunQuickAction(TrayMenu.Action.Performance);
            Check(window.ResumeSessionAsync().IsCompletedSuccessfully && !first.IsCancellationRequested &&
                  calls.SequenceEqual([true]), "Aufwachen unterbricht oder verdoppelt die Rücknahme nicht");

            recovery.SetResult(PerformanceGuard.Result.RestorePending);
            DrainDispatcher();
            window.PopulateQuickMenu(menu);
            Check(initializing.IsCompletedSuccessfully && fake.Diagnoses == 1 && fake.Interruptions == 1 &&
                  menu.Start.IsEnabled && !menu.Stop.IsEnabled && menu.Performance.IsEnabled &&
                  (string)menu.Performance.Content == "Rücknahme erneut versuchen",
                "Genau eine Diagnose und erneute Rücknahme nach dem Aufwachen möglich");

            window.SetLanguage(true);
            window.PopulateQuickMenu(menu);
            Check((string)menu.Performance.Content == "Retry restoration", "Rücknahme im englischen Kurzmenü");
            Click(menu.Performance, true);
            window.PopulateQuickMenu(menu);
            Check(calls.SequenceEqual([true, true]) && menu.Performance.IsChecked == false &&
                  menu.Performance.IsEnabled && (string)menu.Performance.Content == "Performance mode" &&
                  window.RecoveryWarning.Visibility == Visibility.Collapsed &&
                  fake.Starts == 0 && fake.Stops == 0 && fake.Diagnoses == 1 && memory.Writes == 0,
                "Erneuter Klick stellt nur die Einstellungen wieder her und gibt den Schalter frei");
        }
        finally
        {
            recovery.TrySetResult(PerformanceGuard.Result.Restored);
            menu.Finish();
            window.Close();
        }
    }

    private static void DrainDispatcher() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private enum ExitPhase { BeforeStop, Stopping, Restoring, WakeDuringRestore }

    private static void CheckSleepDuringExit(ExitPhase phase)
    {
        var fake = new SessionUiCases.FakeSession();
        var ready = fake.Diagnosis.Result;
        var afterWake = new TaskCompletionSource<AirBridge.Core.BridgeStatus>();
        var guard = new TaskCompletionSource<PerformanceGuard.Result>();
        bool restoring = phase is ExitPhase.Restoring or ExitPhase.WakeDuringRestore;
        CancellationToken stop = default;
        var window = new MainWindow(false, false, fake)
        {
            HasPerformanceJournal = () => false,
            RunPerformance = (_, _, token, _) => { stop = token; return guard.Task; }
        };
        int closed = 0;
        window.Closed += (_, _) => closed++;
        try
        {
            Check(window.InitializeSessionAsync().IsCompletedSuccessfully, "Sitzung vor dem Beenden initialisiert");
            window.RunQuickAction(TrayMenu.Action.Start);
            if (restoring)
            {
                window.RunQuickAction(TrayMenu.Action.Performance);
                fake.Stopping.SetResult(ready);
            }
            window.RunQuickAction(TrayMenu.Action.Exit);
            if (phase != ExitPhase.BeforeStop) DrainDispatcher();
            int stops = phase == ExitPhase.BeforeStop ? 0 : 1;
            Check(closed == 0 && fake.Stops == stops && (!restoring || stop.IsCancellationRequested),
                $"Beenden erreicht {phase}");

            // Ein alter Stopp oder eine fertige Rücknahme bestätigt den Sender nach Standby nicht.
            window.SuspendSession();
            if (phase == ExitPhase.Stopping) fake.Stopping.SetResult(ready);
            fake.Diagnosis = afterWake.Task;
            var resumed = phase == ExitPhase.WakeDuringRestore ? window.ResumeSessionAsync() : null;
            guard.SetResult(PerformanceGuard.Result.Restored);
            DrainDispatcher();
            Check(closed == 0 && fake.Stops == stops && fake.Interruptions == 1 &&
                  fake.Diagnoses == (resumed == null ? 1 : 2), $"Abschluss wartet auf die neue Diagnose ({phase})");
            resumed ??= window.ResumeSessionAsync();
            afterWake.SetResult(ready);
            DrainDispatcher();
            Check(resumed.IsCompletedSuccessfully && closed == 1 && fake.Starts == 1 &&
                  fake.Stops == stops && fake.Diagnoses == 2,
                $"Erst nach der neuen Diagnose einmalig schließen ({phase})");
        }
        finally
        {
            guard.TrySetResult(PerformanceGuard.Result.Restored);
            afterWake.TrySetResult(ready);
            fake.Stopping.TrySetResult(ready);
            if (closed == 0) window.Close();
        }
    }

    private static void CheckRegistration()
    {
        int attempts = 0, unavailable = 0, scheduled = 0;
        Action? pending = null;
        TimeSpan delay = default;

        // Die Uhr läuft nur beim Aufruf von Retry weiter.
        Action Schedule(TimeSpan wait, Action callback)
        {
            Check(pending is null, "Nur ein Timer für die Symbolanmeldung");
            scheduled++;
            delay = wait;
            pending = callback;
            return () => { if (ReferenceEquals(pending, callback)) pending = null; };
        }

        bool succeeds = true;
        bool Register() { attempts++; return succeeds; }
        var icon = new TrayRegistration(Register, () => unavailable++, Schedule);
        void Retry(int milliseconds)
        {
            Check(icon.Waiting && !icon.Available && unavailable == 0 &&
                  delay == TimeSpan.FromMilliseconds(milliseconds), $"Erneuter Versuch nach {milliseconds} ms");
            var callback = pending ?? throw new InvalidOperationException("Timer für die Symbolanmeldung fehlt.");
            int before = attempts, timers = scheduled;
            icon.Start();
            icon.Invalidate();
            icon.Start();
            Check(icon.Waiting && attempts == before && scheduled == timers && ReferenceEquals(callback, pending),
                "Weitere Explorer-Meldungen verschieben den nächsten Versuch nicht");
            pending = null;
            callback();
            Check(attempts == before + 1, "Genau ein Versuch pro Intervall");
        }

        Check(!icon.Available && !icon.Waiting && attempts == 0 && scheduled == 0, "Start nur auf Anforderung");
        icon.Start();
        icon.Start();
        Check(icon.Available && !icon.Waiting && attempts == 1 && scheduled == 0 && unavailable == 0,
            "Sofortiger Erfolg ohne doppelte Anmeldung");

        icon.Invalidate();
        Check(!icon.Available && !icon.Waiting && attempts == 1, "Explorer-Neustart verwirft die Anmeldung");
        succeeds = false;
        icon.Start();
        Retry(250);
        succeeds = true;
        Retry(500);
        Check(icon.Available && !icon.Waiting && pending is null && attempts == 4 && unavailable == 0,
            "Nach zwei Fehlern wieder angemeldet");

        // Nach dem Erfolg stehen wieder alle vier Wiederholungen zur Verfügung.
        succeeds = false;
        icon.Invalidate();
        int beforeFailure = attempts;
        icon.Start();
        foreach (int milliseconds in new[] { 250, 500, 1000, 2000 }) Retry(milliseconds);
        Check(!icon.Available && !icon.Waiting && pending is null && attempts == beforeFailure + 5 && unavailable == 1,
            "Nach fünf Fehlern einmal zum Hauptfenster zurückkehren");
        icon.Dispose();

        var closing = new TrayRegistration(Register, () => unavailable++, Schedule);
        closing.Start();
        var late = pending ?? throw new InvalidOperationException("Kein ausstehender Versuch beim Schließen.");
        int beforeClose = attempts, scheduledBeforeClose = scheduled;
        closing.Dispose();
        Check(pending is null && !closing.Waiting, "Schließen bricht den Timer ab");
        late();
        closing.Start();
        Check(!closing.Available && !closing.Waiting && attempts == beforeClose &&
              scheduled == scheduledBeforeClose && unavailable == 1, "Kein Wiederanlauf nach dem Schließen");
    }

    private static void CheckDeviceCount(TrayMenu menu, bool en, string? target)
    {
        var fake = new SessionUiCases.FakeSession();
        var window = new MainWindow(false, en, fake) { HasPerformanceJournal = () => false };
        var active = fake.StartResult.Result;
        // Auch eine alte Zahl im letzten Ergebnis darf nach dem Stopp nicht mehr erscheinen.
        fake.Stopping.SetResult(fake.Diagnosis.Result with { ClientCount = 1 });
        void CheckStatus(string expected)
        {
            window.PopulateQuickMenu(menu);
            Check(window.TrayStatusText() == expected && menu.Status.Text == expected &&
                  menu.Status.ToolTip as string == expected, $"Symbol und Kurzmenü erwarten „{expected}“");
        }

        try
        {
            Check(window.InitializeSessionAsync().IsCompletedSuccessfully, "Startbereitschaft im Speicher");
            window.RunQuickAction(TrayMenu.Action.Start);
            Check(fake.Starts == 1, "Start aus dem Kurzmenü");
            foreach (var (count, de, english) in new (uint?, string, string)[]
            {
                (0, "0 Geräte", "0 devices"), (2, "2 Geräte", "2 devices"),
                (null, "Geräte –", "Devices –"), (1, "1 Gerät", "1 device")
            })
            {
                window.Render(active with { ClientCount = count });
                CheckStatus(en ? $"Air Bridge active · {english}" : $"Air Bridge aktiv · {de}");
                Check(menu.RadioIndicator.Fill == Brushes.Turquoise && menu.Performance.IsChecked == false,
                    "Bestätigte Sitzung ohne Leistungsmodus");
            }
            window.SetLanguage(!en);
            CheckStatus(en ? "Air Bridge aktiv · 1 Gerät" : "Air Bridge active · 1 device");
            window.SetLanguage(en);
            CheckStatus(en ? "Air Bridge active · 1 device" : "Air Bridge aktiv · 1 Gerät");
            Check(menu.Stop.IsEnabled && !menu.Start.IsEnabled &&
                (string)menu.RestoreButton.Content == (en ? "Restore window" : "Fenster wiederherstellen"), "Aktiv");
            var content = (Viewbox)menu.Content;
            Program.Arrange(content, 328, 392);
            Check(menu.ExitApp.TranslatePoint(new Point(0, menu.ExitApp.ActualHeight), content).Y <= 392,
                "Beenden sichtbar");
            if (target != null) Program.RenderSample(content, Path.Combine(target, en ? "tray-en.png" : "tray.png"));

            window.RunQuickAction(TrayMenu.Action.Stop);
            CheckStatus(en ? "Ready to start" : "Bereit zum Start");
            Check(fake.Stops == 1 && menu.RadioIndicator.Fill == Brushes.LightCoral &&
                  menu.Start.IsEnabled && !menu.Stop.IsEnabled, "Nach Stopp wieder startbereit");
            Check(fake.Diagnoses == 1 && fake.SenderChecks == 0 && fake.FullChecks == 0,
                "Geräteanzeige ohne zusätzliche Abfragen");
        }
        finally { window.Close(); }
    }

    private static void CheckAutomation()
    {
        var store = new StartupCases.MemoryStore();
        var menu = new TrayMenu(new StartupSettings(store, () => @"C:\Test\AirBridge.Quest3.exe"));
        int switches = 0;
        menu.Requested += action => { if (action == TrayMenu.Action.Performance) switches++; };
        void Render(bool en, bool performance)
        {
            menu.Refresh(en, en ? "Ready to start" : "Bereit zum Start", false,
                true, false, performance, true, "Test", false, false);
            menu.ReadStartup();
        }
        try
        {
            Render(false, false);
            AssistiveInput.Toggle(menu.LaunchAtLogin);
            Check(store.Command?.EndsWith("--autostart") == true && menu.LaunchOptions.IsEnabled,
                "Bedienhilfe aktiviert Autostart");
            AssistiveInput.Select(menu.Minimized);
            Check(store.Command!.EndsWith("--autostart-minimized"), "Bedienhilfe wählt minimierten Start");
            AssistiveInput.Toggle(menu.Performance);
            Check(switches == 1, "Bedienhilfe schaltet Leistung genau einmal");
            int before = store.Writes;
            Render(true, false);
            Render(false, true);
            Check(switches == 1 && before == store.Writes && menu.Minimized.IsChecked == true,
                "Erneute Anzeige ändert weder Autostart noch Leistungsmodus");
            Click(menu.Performance, false);
            Check(switches == 2, "Regulärer Klick schaltet Leistung genau einmal");
            AssistiveInput.Toggle(menu.LaunchAtLogin);
            Check(store.Command == null && menu.Minimized.IsChecked == true && !menu.LaunchOptions.IsEnabled,
                "Bedienhilfe deaktiviert Autostart und erhält die Fensterwahl");
            before = store.Writes;
            store.Command = "Fremder Eintrag";
            foreach (bool en in new[] { true, false })
            {
                Render(en, false);
                var view = (Viewbox)menu.Content;
                Program.Arrange(view, 328, 392);
                Check(!menu.LaunchAtLogin.IsEnabled && menu.Normal.IsChecked == false &&
                    menu.Minimized.IsChecked == false && menu.LaunchOptions.Visibility == Visibility.Collapsed &&
                    menu.StartupWarning.Visibility == Visibility.Visible &&
                    menu.StartupWarning.ActualHeight is > 0 and <= 30 &&
                    menu.StartupWarning.Text == AutomationProperties.GetHelpText(menu.LaunchAtLogin),
                    "Unbekannter Autostart ersetzt die alte Wahl durch einen sichtbaren Hinweis");
                Check(menu.Language.GetSpecificCulture().Name == (en ? "en-US" : "de-DE") &&
                    AutomationProperties.GetName(menu.Minimized) == (en ? "Start minimized" : "Autostart minimiert") &&
                    menu.StartupWarning.Text.StartsWith(en ? "Startup" : "Autostart"), "Sprache der Bedienhilfen");
                Check(menu.Start.FocusVisualStyle == menu.Performance.FocusVisualStyle &&
                    menu.Normal.FocusVisualStyle == menu.FindResource("TrayFocus"), "Tastaturfokus im Kurzmenü");
            }
            Check(store.Command == "Fremder Eintrag" && before == store.Writes, "Fremde Startoption bleibt unverändert");
            store.Command = null;
            Render(false, false);
            Check(menu.LaunchAtLogin.IsEnabled && menu.Minimized.IsChecked == true &&
                menu.StartupWarning.Visibility == Visibility.Collapsed && store.Writes == before,
                "Vorherige Fensterwahl nach erneutem Einlesen");
        }
        finally { menu.Finish(); }
    }

    private static void Click(ToggleButton button, bool value)
    {
        button.IsChecked = value;
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("Kurzmenü: " + step);
    }
}

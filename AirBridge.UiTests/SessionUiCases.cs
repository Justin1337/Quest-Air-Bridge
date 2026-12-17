using AirBridge.App;
using AirBridge.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

// Echte WPF-Klicks im Speicher. Die Test-Sitzung ersetzt sämtliche Netzwerkaufrufe.
internal static partial class SessionUiCases
{
    private static readonly BridgeStatus Ready = new("Bereit zum Start", "", "DWA-F18", "Test",
        "Test", "Test", "Windows", "OK", true, false);
    private static readonly BridgeStatus Active = Ready with
    {
        State = "Air Bridge aktiv", CanStart = false, CanStop = true, WifiActive = true, MonitorActive = true
    };

    internal static void Run(string? target)
    {
        // Die asynchronen Click-Handler brauchen den WPF-Dispatcher, aber kein sichtbares Fenster.
        var frame = new DispatcherFrame();
        var test = Dispatcher.CurrentDispatcher.InvokeAsync(() => ExerciseAsync(target)).Task.Unwrap();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var timer = timeout.Token.Register(() => frame.Continue = false);
        _ = test.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        if (!test.IsCompleted) throw new TimeoutException("WPF-Sitzungstest hängt.");
        test.GetAwaiter().GetResult();
    }

    private static async Task ExerciseAsync(string? target)
    {
        await CheckTrayActionsAsync();
        var session = new FakeSession();
        var window = new MainWindow(false, false, session);
        window.SsidBox.Text = "Quest-Test";
        window.PasswordBox.Password = new string('x', 20);
        Click(window.DiagnoseButton);
        Check(session.Diagnoses == 1 && window.StartButton.IsEnabled, "Startbereitschaft");

        var preparing = Pending();
        session.StartResult = preparing.Task;
        Click(window.StartButton);
        Check(!window.StartButton.IsEnabled && window.StopButton.IsEnabled, "Vorbereitung abbrechbar");
        Click(window.StartButton);
        Click(window.StopButton);
        Click(window.StartButton);
        Check(session.StartToken.IsCancellationRequested && session.Starts == 1 && !window.StopButton.IsEnabled,
            "Abbruch statt zweitem Start");
        preparing.SetResult(Ready);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(window.StartButton.IsEnabled && session.Starts == 1 && session.Stops == 0,
            "Kein Stopp ohne gestartete Sitzung");

        session.StartResult = Task.FromResult(Active);
        Click(window.StartButton);
        Click(window.MenuButton);
        Click(window.QrButton);
        var image = window.QrImage.Source;
        Check(session.Starts == 2 && image != null && window.WifiWaves.Stroke.ToString() == "#FF59E6C6",
            "Aktive Sitzung mit QR-Code");
        await window.PollAsync();
        Check(session.SenderChecks == 1 && session.FullChecks == 0 &&
              window.WifiWaves.Stroke.ToString() == "#FF59E6C6" && window.QrButton.IsEnabled &&
              window.QrPanel.Visibility == Visibility.Visible && ReferenceEquals(image, window.QrImage.Source),
            "Belegte Senderprüfung erhält Funkstatus und QR-Code");
        Click(window.MenuCloseButton);

        var checking = Pending();
        session.Diagnosis = checking.Task;
        int cancellations = session.Cancellations;
        Click(window.DiagnoseButton);
        Check(session.Diagnoses == 2 && window.StopButton.IsEnabled, "Manuelle Prüfung stoppbar");
        await window.PollAsync();
        Check(session.SenderChecks == 1 && session.FullChecks == 0, "Keine parallele Hintergrundprüfung");
        Click(window.StopButton);
        Click(window.StopButton);
        Check(session.Cancellations == cancellations + 1 && session.Stops == 0 && !window.StopButton.IsEnabled &&
              window.WifiWaves.Stroke.ToString() == "#FFFF737D" && window.QrImage.Source == null,
            "Ein Stopp vorgemerkt, Prüfung zuerst abbrechen");
        window.SetLanguage(true);
        Check(window.StateText.Text == "Stop requested" && window.StatusDot.Fill.ToString() == "#FFE5BD79",
            "Sprachwechsel hält den vorgemerkten Stopp sichtbar");
        window.SetLanguage(false);
        Check(window.StateText.Text == "Stopp vorgemerkt", "Stopp bleibt auch auf Deutsch sichtbar");
        checking.SetResult(Active);
        // Die manuelle Diagnose kann über mehrere Dispatcher-Aufrufe zurückkehren.
        // Auf den tatsächlichen Stoppaufruf warten, nicht auf einen einzelnen Takt.
        await session.StopCalled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Check(session.Stops == 1 && !window.StopButton.IsEnabled && !window.QrButton.IsEnabled,
            "Genau ein Stopp nach verspäteter Bestätigung");
        Click(window.StopButton);
        session.Stopping.SetResult(Ready with { State = "Aus" });
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(session.Stops == 1 && window.StartButton.IsEnabled && !window.StopButton.IsEnabled &&
              window.WifiWaves.Stroke.ToString() == "#FFFF737D", "Stopp abgeschlossen");

        await CloseDuringStartAsync(lateSuccess: false);
        await CloseDuringStartAsync(lateSuccess: true);
        await RecheckAfterSignalLossAsync();
        await CheckResolvedSignalLossAsync();
        await ManualSenderRecheckAsync();
        await CheckLatestRateAsync();
        await CheckTrafficAgeAsync();
        foreach (var outcome in Enum.GetValues<RecheckOutcome>())
        {
            await RecheckWithGuardAsync(outcome, scheduled: false);
            await RecheckWithGuardAsync(outcome, scheduled: true);
        }
        await SleepDuringSenderCheckAsync();
        await IgnoreOldSenderAfterWakeAsync();
        await SleepDuringOperationAsync(starting: false);
        await SleepDuringOperationAsync(starting: true);
        await PowerBroadcastAsync();
        await PrivacyUiCases.RunAsync();
        await ViewTimeoutAsync();
        await PerformanceUiCases.RunAsync();
        await ReportUiCases.ExerciseAsync(target);
    }

    private static async Task ViewTimeoutAsync()
    {
        // Der normale Dispatcher-Timer läuft für diese Prüfung mit einem kurzen
        // Intervall. Das Fenster wird weder angezeigt noch aktiviert.
        var session = new FakeSession();
        var window = new MainWindow(false, false, session, TimeSpan.FromMilliseconds(50));
        // Deactivated wird von WPF über die geschützte OnDeactivated-Methode ausgelöst.
        var deactivate = typeof(Window).GetMethod("OnDeactivated",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("WPF-Fensterwechsel nicht verfügbar.");
        window.PasswordBox.Password = " Testwert ";
        Click(window.DiagnoseButton);
        window.SsidBox.Clear();
        Click(window.StartButton);
        window.SetLanguage(true);
        Check(window.StateText.Text == "Check your input" &&
              window.DetailText.Text == (string)window.FindResource("UiInvalidName"), "Eingabefehler auf Englisch");
        window.SsidBox.Text = string.Concat(Enumerable.Repeat("🥽", 8)) + "x";
        Click(window.StartButton);
        Check(session.Starts == 0 && window.DetailText.Text == (string)window.FindResource("UiInvalidName"),
            "WLAN-Name mit 33 UTF-8-Bytes abgewiesen");
        window.SsidBox.Text = "Quest-Test";
        Check(window.StateText.Text == "Ready to start", "Korrigierter WLAN-Name");
        window.PasswordBox.Password = "kurz";
        Click(window.StartButton);
        window.SetLanguage(false);
        Check(window.StateText.Text == "Eingabe prüfen" &&
              window.DetailText.Text == (string)window.FindResource("UiInvalidPassword") && session.Starts == 0,
            "Ungültiges Passwort bleibt beim Sprachwechsel erkennbar");
        window.PasswordBox.Password = " Testwert ";

        void Reveal()
        {
            window.RevealBox.IsChecked = true;
            window.RevealBox.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(window.VisiblePasswordBox.Visibility == Visibility.Visible, "Klartext vor Unterbrechung sichtbar");
        }
        bool Hidden() => window.VisiblePasswordBox.Visibility == Visibility.Collapsed &&
            window.VisiblePasswordBox.Text == "" && window.RevealBox.IsChecked == false;
        bool NoImage() => window.QrImage.Source == null && window.QrPanel.Visibility == Visibility.Collapsed;
        void Navigation(KeyboardNavigationMode mode)
        {
            foreach (var panel in new FrameworkElement[] { window.MainContent, window.ActionFooter })
                Check(KeyboardNavigation.GetTabNavigation(panel) == mode &&
                      KeyboardNavigation.GetControlTabNavigation(panel) == mode &&
                      KeyboardNavigation.GetDirectionalNavigation(panel) == mode, "Tastaturführung unter dem Menü");
        }
        Reveal();
        deactivate.Invoke(window, [EventArgs.Empty]);
        Check(Hidden(), "Passwort bei Fensterwechsel verdeckt");
        Reveal();
        window.VisiblePasswordBox.Text = "  Neuer Wert ";
        await Task.Delay(150);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(Hidden() && window.PasswordBox.Password == "  Neuer Wert ", "Zeitlimit verdeckt die aktuelle Eingabe");

        Click(window.StartButton);
        Check(window.SsidBox.IsEnabled && window.SsidBox.IsReadOnly &&
              window.VisiblePasswordBox.IsEnabled && window.VisiblePasswordBox.IsReadOnly,
            "Aktive WLAN-Daten bleiben lesbar und schreibgeschützt");
        Click(window.MenuButton);
        Navigation(KeyboardNavigationMode.None);
        Click(window.QrButton);
        var image = window.QrImage.Source;
        Click(window.QrButton);
        window.SetLanguage(true);
        Check(image != null && ReferenceEquals(image, window.QrImage.Source), "Kein QR-Neuaufbau bei Doppelklick oder Übersetzung");
        await Task.Delay(150);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(NoImage() && window.MenuDetails.Visibility == Visibility.Visible, "Ausblenden nach Zeitlimit");
        Click(window.QrButton);
        deactivate.Invoke(window, [EventArgs.Empty]);
        Check(NoImage(), "QR bei Fensterwechsel entfernt");
        for (int i = 0; i < 10; i++)
        {
            Click(window.QrButton);
            Check(window.QrImage.Source != null && !ReferenceEquals(image, window.QrImage.Source),
                "Erneutes Öffnen zeigt einen frisch erzeugten QR-Code");
            image = window.QrImage.Source;
            if (i % 2 == 0) Click(window.QrBackButton);
            else deactivate.Invoke(window, [EventArgs.Empty]);
            Check(NoImage() && window.MenuDetails.Visibility == Visibility.Visible,
                "Rascher Wechsel entfernt das Bild und gibt das Menü frei");
        }
        Click(window.QrButton);
        Check(window.DismissOverlayOrPassword() && NoImage() &&
              window.MenuOverlay.Visibility == Visibility.Visible, "Escape schließt zuerst den QR-Code");
        Check(window.DismissOverlayOrPassword() && window.MenuOverlay.Visibility == Visibility.Collapsed,
            "Zweites Escape schließt das Menü");
        Navigation(KeyboardNavigationMode.Continue);
        Click(window.MenuButton);
        Check(!window.DismissBackdrop(window.PerformanceSwitch) && !window.DismissBackdrop(window.MenuDetails) &&
              window.MenuOverlay.Visibility == Visibility.Visible, "Klick in der Karte hält das Menü offen");
        Click(window.QrButton);
        var outside = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent
        };
        window.MenuOverlay.RaiseEvent(outside);
        Check(outside.Handled && NoImage() && window.MenuOverlay.Visibility == Visibility.Collapsed,
            "Hintergrundklick schließt Menü und QR-Code und wird abgefangen");
        Navigation(KeyboardNavigationMode.Continue);
        Check(session.Starts == 1 && session.Stops == 0 && session.Diagnoses == 1, "Keine ungewollte Netzwerkaktion");
        session.Stopping.SetResult(Ready);
        Click(window.StopButton);
        Check(!window.SsidBox.IsReadOnly && !window.VisiblePasswordBox.IsReadOnly, "Neue Eingabe nach Stopp");
        window.Close();
    }

    private static MainWindow OpenActiveQr(FakeSession session)
    {
        var window = new MainWindow(false, false, session);
        window.SsidBox.Text = "Quest-Test";
        window.PasswordBox.Password = new string('x', 20);
        session.StartResult = Task.FromResult(Active with { TrafficText = "↑ 42 Mbit/s", ClientCount = 1 });
        Click(window.DiagnoseButton);
        Click(window.StartButton);
        Click(window.MenuButton);
        Click(window.QrButton);
        Check(session.Starts == 1 && session.Diagnoses == 1 &&
              window.WifiWaves.Stroke.ToString() == "#FF59E6C6" &&
              window.QrPanel.Visibility == Visibility.Visible && window.QrImage.Source != null &&
              window.TrafficPanel.Visibility == Visibility.Visible && window.TrafficText.Text.Contains("42 Mbit/s"),
            "Aktiver Sender mit Datenrate und geöffnetem QR-Code");
        return window;
    }

    private static void CheckUnconfirmed(MainWindow window, string step) =>
        Check(window.WifiWaves.Stroke.ToString() == "#FFFF737D" && !window.QrButton.IsEnabled &&
              window.QrPanel.Visibility == Visibility.Collapsed && window.QrImage.Source == null &&
              window.TrafficPanel.Visibility == Visibility.Collapsed && !window.HistoryButton.IsEnabled, step);

    private static async Task RecheckAfterSignalLossAsync()
    {
        var fullCheck = Pending();
        var session = new FakeSession { Sender = Task.FromResult<bool?>(false), FullCheck = fullCheck.Task };
        var window = OpenActiveQr(session);
        Check(window.TrayStatusText() == "Air Bridge aktiv · 1 Gerät", "Erste bestätigte Gerätezahl");
        var poll = window.PollAsync();
        Check(!poll.IsCompleted && session.SenderChecks == 1 && session.FullChecks == 1,
            "Negativer Schnelltest löst Vollprüfung aus");
        CheckUnconfirmed(window, "Funk, QR-Code und Datenrate sofort zurückgesetzt");
        foreach (bool english in new[] { false, true, false })
        {
            // SetLanguage übersetzt die Anzeige, ohne die Benutzereinstellung zu speichern.
            window.SetLanguage(english);
            CheckUnconfirmed(window, "Sprachwechsel zeigt keine veralteten Sitzungsdaten");
            Check(window.TrayStatusText() == (english ? "Checking transmitter …" : "Sender wird geprüft …"),
                "Während der Prüfung verschwindet die letzte Gerätezahl auch aus dem Infobereich");
            Click(window.QrButton);
            CheckUnconfirmed(window, "QR-Code bleibt während der Vollprüfung gesperrt");
        }
        fullCheck.SetResult(Active with { TrafficText = "↑ 17 Mbit/s", ClientCount = 2 });
        await poll;
        Check(window.TrayStatusText() == "Air Bridge aktiv · 2 Geräte", "Neue Zahl erst nach erneuter Bestätigung");
        Check(session.FullChecks == 1 && session.Diagnoses == 1 && session.Starts == 1 && session.Stops == 0 &&
              window.WifiWaves.Stroke.ToString() == "#FF59E6C6" && window.QrButton.IsEnabled &&
              window.QrImage.Source == null && window.TrafficPanel.Visibility == Visibility.Visible &&
              window.TrafficText.Text.Contains("17 Mbit/s"), "Erst die Vollprüfung bestätigt den Sender erneut");
        session.Stopping.SetResult(Ready);
        Click(window.StopButton);
        window.Close();
    }

    private static async Task CheckLatestRateAsync()
    {
        var session = new FakeSession { Sender = Task.FromResult<bool?>(true), Traffic = "↑ 9,5 Mbit/s" };
        var window = OpenActiveQr(session);
        await window.PollAsync();
        window.SetLanguage(true);
        Check(window.TrafficText.Text == "↑ 9.5 Mbit/s" && session.TrafficReads == 1,
            "Übersetzung behält den jüngsten Messwert ohne weiteren Abruf");
        session.Traffic = null;
        await window.PollAsync();
        window.SetLanguage(false);
        Check(window.TrafficText.Text == (string)window.FindResource("UiTrafficPending") && session.TrafficReads == 2,
            "Keine ältere Datenrate nach einer fehlenden Messung");
        session.Stopping.SetResult(Ready);
        Click(window.StopButton);
        window.Close();
    }

    private static async Task CheckTrafficAgeAsync()
    {
        var session = new FakeSession { History = new([new(42, 0)], 42, 0, 2) };
        var window = OpenActiveQr(session);
        bool Waiting() => window.TrafficText.Text == (string)window.FindResource("UiTrafficPending");
        var qr = window.QrImage.Source;
        await window.PollAsync();
        Check(!Waiting() && session.TrafficReads == 0, "Kurze Pause behält die letzte Rate");
        session.TrafficExpired = true;
        await window.PollAsync();
        Check(Waiting() && ReferenceEquals(qr, window.QrImage.Source) && window.QrButton.IsEnabled &&
              window.WifiWaves.Stroke.ToString() == "#FF59E6C6", "Messpause lässt Funk und QR-Code aktiv");

        session.TrafficExpired = false;
        session.Traffic = "↑ 42 Mbit/s";
        session.Sender = Task.FromResult<bool?>(true);
        await window.PollAsync();
        Click(window.HistoryButton);
        Check(!Waiting() && window.UpCurve.Data != null, "Neue Messung mit Verlauf");
        var slow = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Sender = slow.Task;
        var poll = window.PollAsync();
        session.TrafficExpired = true;
        await window.PollAsync();
        Check(!poll.IsCompleted && session.SenderChecks == 4 && Waiting() && window.UpCurve.Data == null &&
              window.HistoryWaiting.Visibility == Visibility.Visible, "Laufende Prüfung lässt alte Werte verfallen");
        int reads = session.HistoryReads;
        await window.PollAsync();
        slow.SetResult(null);
        await poll;
        Check(session.HistoryReads == reads, "Leerer Verlauf wird beim Warten nicht erneut angefordert");

        session.TrafficExpired = false;
        session.Sender = Task.FromResult<bool?>(true);
        await window.PollAsync();
        session.TrafficExpired = true;
        window.SetLanguage(true);
        Check(Waiting() && window.UpCurve.Data == null, "Sprachwechsel prüft das Alter ohne neuen Timer");
        var pending = Pending();
        session.Diagnosis = pending.Task;
        Click(window.DiagnoseButton);
        pending.SetResult(Active with { TrafficText = "↑ 42 Mbit/s" });
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(Waiting() && session.Diagnoses == 2 && session.FullChecks == 0 &&
              session.Starts == 1 && session.Stops == 0 && window.HistoryButton.IsEnabled,
            "Verspätete Statusantwort bringt die alte Rate nicht zurück");
        session.Stopping.SetResult(Ready);
        Click(window.StopButton);
        window.Close();
    }

    private enum RecheckOutcome { Recovered, Lost, Failed, Stop, Sleep, SwitchOff, Close }

    private static async Task CheckResolvedSignalLossAsync()
    {
        foreach (var (state, english, owned) in new[]
                 {
                     ("Aus", "Off", false), ("Verbindung beendet", "Disconnected", false),
                     ("Internet prüfen", "Check internet connection", true)
                 })
        {
            var session = new FakeSession
            {
                FullCheck = Task.FromResult(Active with { State = "Sender geändert", WifiActive = false }),
                LocalCheck = () => Task.FromResult<BridgeStatus?>(Ready with
                {
                    State = state, Internet = "–", CanStart = !owned, CanStop = owned, MonitorActive = owned
                })
            };
            var window = OpenActiveQr(session);
            await window.PollAsync(long.MaxValue);
            CheckUnconfirmed(window, "Ohne bestätigten Sender bleibt der QR-Code verborgen");
            Check(window.StopButton.IsEnabled == owned && window.StateText.Text == state &&
                  (!owned || window.StatusDot.Fill.ToString() == "#FFE5BD79") &&
                  window.InternetText.Text == "–" && window.TrayStatusText() == state,
                "Der aktuelle Befund ersetzt Senderwarnung und alten Internetstatus");
            window.SetLanguage(true);
            Check(window.TrayStatusText() == english && session.LocalChecks == 1 && session.LocalMonitor == true &&
                  session.FullChecks == 1 && session.Stops == 0 && session.Starts == 1,
                "Kein doppelter Stopp nach lokaler Gegenprüfung");
            if (owned)
            {
                session.Stopping.SetResult(Ready);
                Click(window.StopButton);
            }
            window.Close();
        }
    }

    private static async Task ManualSenderRecheckAsync()
    {
        foreach (var outcome in new[] { RecheckOutcome.Recovered, RecheckOutcome.Lost, RecheckOutcome.Stop })
        {
            var local = new TaskCompletionSource<BridgeStatus?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var session = new FakeSession { LocalCheck = () => local.Task };
            var window = OpenActiveQr(session);
            Click(window.MenuCloseButton);
            var done = new TaskCompletionSource<PerformanceGuard.Result>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken guard = default;
            window.HasPerformanceJournal = () => false;
            window.RunPerformance = (_, _, token, _) => { guard = token; return done.Task; };
            window.RunQuickAction(TrayMenu.Action.Performance);
            session.Diagnosis = Task.FromResult(Active);
            Click(window.DiagnoseButton);
            Check(session.LocalChecks == 0 && window.PerformanceSwitch.IsChecked == true,
                "Bestätigte manuelle Prüfung ohne zusätzliche Senderabfrage");

            session.Diagnosis = Task.FromResult(Active with { State = "Sender geändert", WifiActive = false });
            Click(window.DiagnoseButton);
            CheckUnconfirmed(window, "Manuelle Gegenprüfung blendet alte Sitzungsdaten aus");
            Check(session.LocalChecks == 1 && session.LocalMonitor == false && window.StopButton.IsEnabled &&
                  guard.CanBeCanceled && !guard.IsCancellationRequested, "Manuelle Gegenprüfung bleibt lesend und stoppbar");
            await window.PollAsync(long.MaxValue);
            session.Stopping.SetResult(Ready);
            bool stop = outcome == RecheckOutcome.Stop;
            if (stop)
            {
                Click(window.StopButton);
                Check(guard.IsCancellationRequested && session.Stops == 0, "Stopp wartet nur auf die Gegenprüfung");
            }
            local.SetResult(outcome == RecheckOutcome.Lost ? null : Active);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            bool recovered = outcome == RecheckOutcome.Recovered;
            Check(guard.IsCancellationRequested == !recovered && window.PerformanceSwitch.IsChecked == recovered &&
                  window.QrButton.IsEnabled == recovered && window.StopButton.IsEnabled == !stop,
                $"Leistungsmodus und Funkstatus nach manueller Gegenprüfung {outcome}");
            if (outcome == RecheckOutcome.Lost)
            {
                Click(window.DiagnoseButton);
                Check(window.StateText.Text == "Sender geändert", "Bestätigter Senderausfall bleibt sichtbar");
            }
            Check(session.LocalChecks == 1 && session.FullChecks == 0 && session.Stops == (stop ? 1 : 0) &&
                  session.Starts == 1, "Keine Prüfschleife, kein automatischer Stopp nach manueller Diagnose");
            if (!stop) Click(window.StopButton);
            done.SetResult(PerformanceGuard.Result.Restored);
            await Dispatcher.Yield(DispatcherPriority.Background);
            window.Close();
        }
    }

    private static async Task RecheckWithGuardAsync(RecheckOutcome outcome, bool scheduled)
    {
        var fullCheck = Pending();
        var session = new FakeSession { Sender = Task.FromResult<bool?>(false), FullCheck = fullCheck.Task };
        if (scheduled)
        {
            session.FullCheck = Task.FromResult(Active with { State = "Sender geändert", WifiActive = false });
            session.LocalCheck = async () =>
            {
                var result = await fullCheck.Task;
                return result.WifiActive ? result : null;
            };
        }
        var window = OpenActiveQr(session);
        var done = new TaskCompletionSource<PerformanceGuard.Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken guard = default;
        int calls = 0;
        window.HasPerformanceJournal = () => false;
        window.RunPerformance = (restore, _, token, _) =>
        {
            calls++;
            guard = token;
            return done.Task;
        };
        window.RunQuickAction(TrayMenu.Action.Performance);
        var poll = scheduled ? window.PollAsync(long.MaxValue) : window.PollAsync();
        window.SetLanguage(true);
        CheckUnconfirmed(window, "Während der Gegenprüfung bleiben die Sitzungsdaten verborgen");
        Check(!poll.IsCompleted && calls == 1 && !guard.IsCancellationRequested &&
              window.PerformanceSwitch.IsChecked == true, "Einzelner Lesefehler beendet den Wächter nicht");
        var menu = new TrayMenu(new StartupSettings(new StartupCases.MemoryStore(), () => @"C:\Test\AirBridge.Quest3.exe"));
        window.PopulateQuickMenu(menu);
        Check(menu.Status.Text == "Checking transmitter …" && menu.RadioIndicator.Fill == System.Windows.Media.Brushes.LightCoral &&
              menu.Performance.IsChecked == true && menu.Stop.IsEnabled, "Kurzmenü während der Gegenprüfung");
        await window.PollAsync();
        if (outcome != RecheckOutcome.Close) session.Stopping.SetResult(Ready);
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        if (outcome == RecheckOutcome.Close) window.RunQuickAction(TrayMenu.Action.Exit);
        if (outcome == RecheckOutcome.Sleep)
        {
            window.SuspendSession();
            await window.ResumeSessionAsync();
        }
        if (outcome == RecheckOutcome.Stop) window.RunQuickAction(TrayMenu.Action.Stop);
        if (outcome == RecheckOutcome.Stop)
            Check(window.TrayStatusText() == "Stop requested", "Vorgemerkter Stopp vor Senderprüfung");
        if (outcome == RecheckOutcome.SwitchOff) window.RunQuickAction(TrayMenu.Action.Performance);
        if (outcome is RecheckOutcome.Stop or RecheckOutcome.Sleep or RecheckOutcome.SwitchOff or RecheckOutcome.Close)
            Check(guard.IsCancellationRequested, "Manueller Abbruch und Standby haben Vorrang");
        if (outcome == RecheckOutcome.Failed) fullCheck.SetException(new InvalidOperationException("Test"));
        else fullCheck.SetResult(outcome == RecheckOutcome.Lost ? Ready : Active with { ClientCount = 2 });
        if (outcome == RecheckOutcome.Close)
        {
            done.SetResult(PerformanceGuard.Result.Restored);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.PopulateQuickMenu(menu);
            Check(!closed && session.Stops == 1 && menu.Status.Text == "Exiting …" &&
                  menu.RadioIndicator.Fill == System.Windows.Media.Brushes.LightCoral,
                "Verzögerte Bestätigung beim Beenden zeigt keine aktive Sitzung mehr");
            session.Stopping.SetResult(Ready);
        }
        await poll;
        bool recovered = outcome == RecheckOutcome.Recovered;
        Check(session.FullChecks == 1 && session.Starts == 1 && calls == 1 &&
              session.SenderChecks == (scheduled ? 0 : 1) && session.LocalChecks == (scheduled ? 1 : 0) &&
              guard.IsCancellationRequested == !recovered && window.PerformanceSwitch.IsChecked == recovered,
            $"Wächter nach Gegenprüfung {outcome}, reguläre Vollprüfung {scheduled}");
        if (outcome is RecheckOutcome.Recovered or RecheckOutcome.SwitchOff)
            Check(window.WifiWaves.Stroke.ToString() == "#FF59E6C6" && window.QrButton.IsEnabled &&
                  window.QrImage.Source == null, "Bestätigung ohne erneutes Öffnen des QR-Codes");
        else CheckUnconfirmed(window, "Keine veraltete Bestätigung nach Abbruch oder Fehler");
        window.PopulateQuickMenu(menu);
        string expected = outcome switch
        {
            RecheckOutcome.Recovered or RecheckOutcome.SwitchOff => "Air Bridge active · 2 devices",
            RecheckOutcome.Close => "Exiting …",
            RecheckOutcome.Failed => "Operation failed",
            RecheckOutcome.Lost when scheduled => "Transmitter changed",
            _ => "Ready to start"
        };
        Check(menu.Status.Text == expected && menu.Performance.IsChecked == recovered &&
              (menu.RadioIndicator.Fill == System.Windows.Media.Brushes.Turquoise) == window.QrButton.IsEnabled,
            "Kurzmenü und Hauptfenster stimmen nach der Gegenprüfung überein");
        menu.Finish();
        if (scheduled && outcome == RecheckOutcome.Lost)
        {
            await window.PollAsync(long.MaxValue);
            Check(session.FullChecks == 2 && session.LocalChecks == 1 && guard.IsCancellationRequested,
                "Keine Kette lokaler Wiederholungen nach bestätigtem Ausfall");
        }
        Check(session.Stops == (outcome is RecheckOutcome.Stop or RecheckOutcome.Close ? 1 : 0),
            "Nur der angeforderte Stopp läuft");
        if (outcome == RecheckOutcome.Close)
        {
            Check(closed, "Schließen nach bestätigter Rücknahme und Stopp");
            return;
        }
        if (window.StopButton.IsEnabled) window.RunQuickAction(TrayMenu.Action.Stop);
        done.SetResult(PerformanceGuard.Result.Restored);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(window.PerformanceSwitch.IsEnabled && window.PerformanceSwitch.IsChecked == false &&
              window.RecoveryWarning.Visibility == Visibility.Collapsed, "Wächter sauber beendet");
        window.Close();
    }

    private static async Task SleepDuringSenderCheckAsync()
    {
        var sender = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeSession { Sender = sender.Task };
        var window = OpenActiveQr(session);
        var oldPoll = window.PollAsync();
        Check(!oldPoll.IsCompleted && session.SenderChecks == 1, "Senderprüfung läuft vor dem Ruhezustand");

        window.SuspendSession();
        CheckUnconfirmed(window, "Ruhezustand entfernt QR-Code und Datenrate");
        Check(window.TrayStatusText() == "Standby", "Keine alte Gerätezahl im Ruhezustand");
        Check(session.Interruptions == 1 && session.Diagnoses == 1 && session.Starts == 1 && session.Stops == 0 &&
              !window.StartButton.IsEnabled && !window.StopButton.IsEnabled && window.PerformanceSwitch.IsChecked == false,
            "Ruhezustand unterbricht die Sitzung ohne automatischen Start oder Stopp");
        await window.ResumeSessionAsync();
        Check(session.Diagnoses == 2 && window.StartButton.IsEnabled && !window.StopButton.IsEnabled,
            "Aufwachen prüft die Startbereitschaft neu");
        CheckUnconfirmed(window, "Bereitschaft nach dem Aufwachen ist keine aktive Sitzung");

        // Die verspätete Antwort zur alten Sitzung darf keine Vollprüfung mehr anstoßen.
        sender.SetResult(false);
        await oldPoll;
        CheckUnconfirmed(window, "Alte Senderantwort nach dem Aufwachen ignoriert");
        Check(session.Interruptions == 1 && session.Diagnoses == 2 && session.SenderChecks == 1 &&
              session.FullChecks == 0 && session.Starts == 1 && session.Stops == 0 &&
              window.StartButton.IsEnabled && !window.StopButton.IsEnabled && window.PerformanceSwitch.IsChecked == false,
            "Nur eine frische Diagnose beim Aufwachen");
        window.Close();
    }

    private static async Task IgnoreOldSenderAfterWakeAsync()
    {
        var sender = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeSession { Sender = sender.Task };
        var window = OpenActiveQr(session);
        var oldPoll = window.PollAsync();
        window.SuspendSession();
        // Auch mit demselben Statusobjekt zählt nur das Ergebnis des neuen Aufwachzyklus.
        session.Diagnosis = session.StartResult;
        await window.ResumeSessionAsync();
        sender.SetResult(false);
        await oldPoll;
        Check(session.FullChecks == 0 && session.Diagnoses == 2 && session.Starts == 1 &&
              window.QrButton.IsEnabled && window.QrImage.Source == null, "Alte Senderantwort unabhängig von Objektidentität verworfen");
        session.Stopping.SetResult(Ready);
        Click(window.StopButton);
        window.Close();
    }

    private static async Task SleepDuringOperationAsync(bool starting)
    {
        var delayed = Pending();
        var session = new FakeSession();
        var window = new MainWindow(false, false, session);
        window.SsidBox.Text = "Quest-Test";
        window.PasswordBox.Password = new string('x', 20);
        Click(window.DiagnoseButton);
        if (starting) session.StartResult = delayed.Task;
        else session.Diagnosis = delayed.Task;
        Click(starting ? window.StartButton : window.DiagnoseButton);
        int before = starting ? 1 : 2;
        window.SuspendSession();
        window.SuspendSession();
        Click(window.StartButton);
        Click(window.DiagnoseButton);
        Check(session.Interruptions == 1 && session.Starts == (starting ? 1 : 0) &&
              (!starting || session.StartToken.IsCancellationRequested), "Unterbrechung während eines Vorgangs");
        var afterWake = Pending();
        session.Diagnosis = afterWake.Task;
        await window.ResumeSessionAsync();
        await window.ResumeSessionAsync();
        Check(session.Diagnoses == before && !window.StartButton.IsEnabled && !window.StopButton.IsEnabled &&
              window.TrayStatusText() == "Verbindung nach Standby prüfen …",
            "Keine parallele Diagnose beim Aufwachen");
        delayed.SetResult(Active with { ClientCount = 1 });
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(session.Diagnoses == before + 1 && window.TrayStatusText() == "Verbindung nach Standby prüfen …",
            "Überholtes Ergebnis ändert den Status beim Aufwachen nicht");
        afterWake.SetResult(Ready);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        CheckUnconfirmed(window, "Altes Ergebnis trotz verspätetem Erfolg verworfen");
        Check(window.TrayStatusText() == "Bereit zum Start", "Nach dem Aufwachen zählt nur die neue Diagnose");
        Check(session.Diagnoses == before + 1 && session.Stops == 0 &&
              window.StartButton.IsEnabled && !window.StopButton.IsEnabled, "Genau eine nachgeholte Prüfung");
        window.Close();
    }

    private static async Task PowerBroadcastAsync()
    {
        var session = new FakeSession();
        var window = OpenActiveQr(session);
        bool handled = false;
        // Nur den eigenen Handler aufrufen. Keine Nachricht an Windows senden.
        void Notify(int message, int kind) => window.PowerMessage(0, message, kind, 0, ref handled);
        Notify(0x219, 4);
        Notify(0x218, 10);
        Check(session.Interruptions == 0 && window.QrImage.Source != null, "Fremde Nachricht ignoriert");
        Notify(0x218, 4);
        CheckUnconfirmed(window, "Standby-Nachricht entfernt QR-Code und Datenrate");
        session.Diagnosis = Task.FromResult(Ready with
        {
            State = "Hotspot unklar", CanStart = false, PendingShutdown = true
        });
        Notify(0x218, 18);
        Notify(0x218, 7);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(!handled && session.Interruptions == 1 && session.Diagnoses == 2 && session.Stops == 0 &&
              !window.StartButton.IsEnabled && !window.StopButton.IsEnabled,
            "Einmalige Prüfung nach Standby, alter Auftrag noch offen");
        CheckUnconfirmed(window, "Offener Windows-Auftrag ist keine aktive Sitzung");
        session.Diagnosis = Task.FromResult(Ready);
        await window.PollAsync();
        Check(session.Diagnoses == 3 && session.Starts == 1 && session.Stops == 0 &&
              window.StartButton.IsEnabled && !window.StopButton.IsEnabled, "Neuer Start nur nach Bestätigung");
        window.Close();
    }

    private static async Task CloseDuringStartAsync(bool lateSuccess)
    {
        var preparing = Pending();
        var session = new FakeSession { StartResult = preparing.Task };
        var window = new MainWindow(false, false, session);
        int closed = 0;
        var closedSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => { closed++; closedSignal.TrySetResult(); };
        window.SsidBox.Text = "Quest-Test";
        window.PasswordBox.Password = new string('x', 20);
        Click(window.DiagnoseButton);
        Click(window.StartButton);
        window.Close();
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(session.StartToken.IsCancellationRequested && closed == 0 &&
              !window.StartButton.IsEnabled && !window.StopButton.IsEnabled && session.Stops == 0,
            "Schließen bricht die Vorbereitung ab und wartet auf ihr Ergebnis");
        Click(window.StartButton);

        // Windows kann den eigenen Hotspot trotz Abbruch noch bestätigen.
        preparing.SetResult(lateSuccess ? Active : Ready);
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (lateSuccess)
        {
            Check(closed == 0 && session.Stops == 1, "Schließen wartet auf den verspäteten Stopp");
            window.Close();
            await Dispatcher.Yield(DispatcherPriority.Background);
            Check(closed == 0 && session.Stops == 1, "Erneutes Schließen sendet keinen zweiten Stopp");
            session.Stopping.SetResult(Ready with { State = "Aus" });
            await Dispatcher.Yield(DispatcherPriority.Background);
        }
        await closedSignal.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(closed == 1 && session.Starts == 1 && session.Stops == (lateSuccess ? 1 : 0),
            $"Start {session.Starts}, Stopp {session.Stops}, Schließen {closed}, später Erfolg {lateSuccess}");
    }

    private static async Task CheckTrayActionsAsync()
    {
        var fake = new FakeSession();
        var window = new MainWindow(false, false, fake) { HasPerformanceJournal = () => false };
        await window.InitializeSessionAsync();
        await window.InitializeSessionAsync();
        Check(fake.Previews == 1 && fake.Diagnoses == 1 && fake.Starts == 0,
            "Autostart nutzt einmal die lokale Vorschau und startet keinen Hotspot");
        Click(window.DiagnoseButton);
        Check(fake.Previews == 1 && fake.Diagnoses == 2, "Erneut prüfen fordert die vollständige Diagnose an");
        window.RunQuickAction(TrayMenu.Action.Start);
        window.RunQuickAction(TrayMenu.Action.Start);
        Check(fake.Starts == 1 && window.StopButton.IsEnabled, "Kurzmenü teilt die Startsperre");
        window.RunQuickAction(TrayMenu.Action.Stop);
        window.RunQuickAction(TrayMenu.Action.Stop);
        Check(fake.Stops == 1 && !window.StopButton.IsEnabled, "Genau ein Stopp aus dem Kurzmenü");
        fake.Stopping.SetResult(Ready);
        await Dispatcher.Yield(DispatcherPriority.Background);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.RunQuickAction(TrayMenu.Action.Exit);
        Check(closed && fake.Stops == 1, "Beenden nach Stopp");
    }

    private static TaskCompletionSource<BridgeStatus> Pending() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("WPF-Sitzung: " + step);
    }

    internal sealed class FakeSession : IBridgeSession
    {
        internal int Starts, Stops, Diagnoses, Previews, Cancellations, SenderChecks, FullChecks, Interruptions;
        internal int TrafficReads, HistoryReads;
        internal string? Traffic;
        internal TrafficHistory? History;
        public bool TrafficExpired { get; set; }
        internal CancellationToken StartToken;
        internal Task<BridgeStatus> StartResult = Task.FromResult(Active);
        internal Task<BridgeStatus> Diagnosis = Task.FromResult(Ready);
        internal Task<bool?> Sender = Task.FromResult<bool?>(null);
        internal Task<BridgeStatus> FullCheck = Task.FromResult(Active);
        internal Func<Task<BridgeStatus?>>? LocalCheck;
        internal int LocalChecks;
        internal bool? LocalMonitor;
        internal readonly TaskCompletionSource StopCalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<BridgeStatus> Stopping = Pending();

        public Task<BridgeStatus> StartAsync(string ssid, string passphrase, CancellationToken cancel)
        {
            Starts++;
            StartToken = cancel;
            return StartResult;
        }

        public Task<BridgeStatus> PreviewAsync() { Previews++; Diagnoses++; return Diagnosis; }
        public Task<BridgeStatus> DiagnoseAsync() { Diagnoses++; return Diagnosis; }
        public Task<BridgeStatus> StopAsync() { Stops++; StopCalled.TrySetResult(); return Stopping.Task; }
        public void CancelActiveCheck() => Cancellations++;
        public void InterruptForSleep() => Interruptions++;
        public Task<bool?> HasActiveSenderAsync() { SenderChecks++; return Sender; }
        public Task<BridgeStatus> CheckActiveSessionAsync() { FullChecks++; return FullCheck; }
        public Task<BridgeStatus?> RecheckSenderAsync(bool monitor)
        {
            LocalChecks++;
            LocalMonitor = monitor;
            return LocalCheck?.Invoke() ?? Task.FromResult<BridgeStatus?>(null);
        }
        public string? ReadTraffic() { TrafficReads++; return TrafficExpired ? null : Traffic; }
        public TrafficHistory? ReadHistory() { HistoryReads++; return TrafficExpired ? null : History; }
        public Task<IReadOnlyList<DiagnosticRow>> TroubleshootAsync(bool english, CancellationToken token) =>
            throw new NotSupportedException();
    }
}

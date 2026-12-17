using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AirBridge.App;
using AirBridge.Core;
using ZXing;
using ZXing.Client.Result;

// Standardlauf im Speicher. Nur --tray-shell registriert kurz ein eigenes Windows-Symbol.
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (args is ["--soak", var duration])
        {
            if (!int.TryParse(duration, out var seconds) || seconds is < 10 or > 86400)
                throw new ArgumentException("--soak <10..86400 seconds>");
            SessionUiCases.Soak(TimeSpan.FromSeconds(seconds));
            return;
        }
        if (args is ["--tray-shell"]) { TrayCases.CheckShell(); return; }
        if (args is ["--driver-path", var root])
        {
            var store = Path.Combine(Environment.SystemDirectory, "DriverStore", "FileRepository");
            var result = MainWindow.FindLocalDriverAsync(root, store, CancellationToken.None).GetAwaiter().GetResult();
            if (result == null) throw new InvalidDataException("Treiber nicht gefunden");
            Console.WriteLine(result == Path.Combine(root, "drivers", DriverSource.PackageFolder)
                ? "Lokale Projektkopie gewählt" : "Windows-Treiberspeicher gewählt");
            return;
        }
        CheckCloseWait();
        StartupCases.Run();
        var target = args is ["--images", var path] ? path : null;
        if (target is not null) Directory.CreateDirectory(target);
        TrayCases.Run(target);
        SessionUiCases.Run(target);
        foreach (bool legacy in new[] { false, true })
        {
            var window = new MainWindow(legacy, false);
            Check(window.FindName("TrayButton") is null, "Kein Kurzmenü in der Titelleiste");
            var view = (Grid)window.Content;
            var ready = new BridgeStatus("Bereit zum Start",
                BridgeController.PreviewDetail,
                "D-Link DWA-F18 VR Air Bridge", @"USB\VID_2001&PID_3323", "Wi-Fi 2",
                "Realtek · 1.27.831.2023", legacy ? "Windows 10" : "Windows 11 · 25H2",
                "Route über Wi-Fi · Test beim Start", true, false);
            var active = ready with { State = "Air Bridge aktiv", WifiActive = true, MonitorActive = true,
                Detail = "DWA-F18 als Sender bestätigt. 5 GHz mit zweitem WLAN-Adapter bestätigt (5180 MHz). Verbundene Geräte: 1. Wähle das WLAN auf der Quest und prüfe die IP-Adresse.",
                Internet = "Route zu 1.1.1.1 über Wi-Fi; DNS und HTTPS OK",
                CanStart = false, CanStop = true, TrafficText = "↑ 83.1 Mbit/s    ↓ 2.4 Mbit/s" };
            window.SsidBox.Text = "Quest-AirBridge";
            // Synthetischer Platzhalter. Die Vorschau zeigt nur die Maskierung.
            window.PasswordBox.Password = new string('x', 20);
            window.StartButton.IsEnabled = true;
            foreach (bool en in new[] { false, true, false })
            {
                window.SetLanguage(en);
                window.Render(ready);
                Arrange(view, 1000, 660);
                Check(window.Icon is BitmapFrame { Decoder.Frames.Count: >= 6 } &&
                      window.HeadsetIcon.Source == window.Icon, "VR-Symbol in Titelzeile und Fenster");
                Check((window.StartButton.Content as string)?.Contains(en ? "Start" : "Starten") == true, "Schaltfläche");
                Check(window.StateText.Text == (en ? "Ready to start" : ready.State), "Status");
                Check(window.InternetText.Text == (en ? "Route via Wi-Fi · Checked on start" : ready.Internet) &&
                      window.DetailText.Text.Contains(en ? "DWA-F18 detected" : "DWA-F18 erkannt"),
                      "Lokale Vorschau meldet keinen ungeprüften Interneterfolg");
                Check(window.LegacyPanel.Visibility == (legacy ? Visibility.Visible : Visibility.Collapsed), "Windows-Profil");
                Check(window.CredentialsPanel.Visibility == (legacy ? Visibility.Collapsed : Visibility.Visible), "Passwortfeld");
                Check(window.SsidBox.Text == "Quest-AirBridge", "WLAN-Name");
                Check(window.WifiWaves.Stroke.ToString() == "#FFFF737D", "Rot im Leerlauf");
                Check(window.InternetText.TextWrapping == TextWrapping.Wrap &&
                      window.InternetText.TextTrimming == TextTrimming.None, "Internettext wird umbrochen");
                Check(window.MenuButton.FocusVisualStyle is not null &&
                      !window.MenuButton.Template.Triggers.OfType<Trigger>()
                          .Any(trigger => trigger.Property == UIElement.IsKeyboardFocusedProperty),
                      "Menüfokus nur als Tastatur-Fokusvisual");
                if (!legacy && target is not null)
                    RenderSample(view, Path.Combine(target, en ? "quest-air-bridge-en.png" : "quest-air-bridge.png"));
                Check(window.MenuOverlay.Visibility == Visibility.Collapsed, "Menü initial geschlossen");
                window.MenuButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(window.MenuOverlay.Visibility == Visibility.Visible, "Menü öffnen");
                Arrange(view, 1000, 660);
                Check(window.TroubleshootButton.FocusVisualStyle == window.MenuButton.FocusVisualStyle &&
                      !window.TroubleshootButton.Template.Triggers.OfType<Trigger>()
                          .Any(trigger => trigger.Property == UIElement.IsKeyboardFocusedProperty),
                      "Diagnoseknopf behält nach Mausklick keinen Fokusrahmen");
                Check((window.TroubleshootButton.Content as string) == (en ? "Troubleshoot" : "Probleme erkennen"), "Probleme erkennen");
                Check((window.DriverSourceButton.Content as string) == (en ? "Check folder …" : "Ordner prüfen …"), "Treiberordner");
                Check((window.DriverInstallButton.Content as string) == (en ? "Install driver …" : "Treiber installieren …") &&
                    (window.DriverRollbackButton.Content as string) == (en ? "Roll back …" : "Zurücksetzen …"),
                    "Treiber installieren und zurücksetzen");
                Check(window.DriverInstallButton.IsEnabled && window.DriverRollbackButton.IsEnabled, "Treiberhilfe bereit");
                Check(window.MenuCloseNote.TranslatePoint(new Point(0, window.MenuCloseNote.ActualHeight),
                    window.MenuDetails).Y <= window.MenuDetails.ActualHeight + .5, "Letzte Menüzeile vollständig sichtbar");
                var previous = new Version(1, 25, 209, 2023);
                var question = window.DriverQuestion(new DriverPlan(new(DriverState.Ready, previous), false, null));
                Check(question.Contains($"{previous} → {DriverSource.Version}") &&
                    question.Contains(en ? "Back up" : "sichern"), "Bestätigung vor Treiberupdate mit beiden Versionen");
                var undo = window.DriverQuestion(new DriverPlan(new(DriverState.Ready, DriverSource.Version), true, null));
                Check(undo.Contains(en ? "reset device settings" : "Geräteeinstellungen zurücksetzen"),
                    "Rücknahme einer Erstinstallation erklärt");
                var interrupted = window.DriverQuestion(new DriverPlan(new(DriverState.Missing, null), true, previous));
                Check(interrupted.Contains("Code 28") && interrupted.Contains(previous.ToString()) &&
                    interrupted.Contains(en ? "Restore version" : "wiederherstellen?"),
                    "Nach Updateabbruch mit Code 28 die gesicherte Version ausdrücklich bestätigen");
                if (!legacy && target is not null)
                    RenderSample(view, Path.Combine(target, en ? "menu-en.png" : "menu.png"));
                window.MenuCloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(window.MenuOverlay.Visibility == Visibility.Collapsed, "Menü schließen");
                window.Render(ready with { State = "Treiber fehlt", CanStart = false });
                Check(window.MissingDriverButton.Visibility == Visibility.Visible && window.MissingDriverButton.IsEnabled &&
                    (window.MissingDriverButton.Content as string) == (en ? "Check driver …" : "Treiber prüfen …") &&
                    window.StateText.Text == (en ? "Driver missing" : "Treiber fehlt"), "Installation bei fehlendem Treiber");
                Check(window.MenuCloseButton.FocusVisualStyle is not null, "Menüschließen per Tastatur fokussierbar");
                Arrange(view, 1000, 660);
                window.Render(active);
                Check(!window.DriverInstallButton.IsEnabled && !window.DriverRollbackButton.IsEnabled &&
                    window.MissingDriverButton.Visibility == Visibility.Collapsed,
                    "Treiberwechsel während der Sitzung gesperrt");
                Check(window.WifiWaves.Stroke.ToString() == "#FF59E6C6", "Grün im Betrieb");
                Check(window.TrafficPanel.Visibility == Visibility.Visible &&
                      window.TrafficText.Text.Contains(en ? "83.1 Mbit/s" : "83,1 Mbit/s"), "Datenrate sichtbar");
                CheckHistory(window, view, active, en, legacy ? null : target);
                window.Render(active with { TrafficText = null });
                Check(window.TrafficText.Text == (string)window.FindResource("UiTrafficPending"),
                      "Veraltete Datenrate nach Zählerreset ausgeblendet");
                window.Render(ready with { State = "Berechtigung fehlt" });
                Check(window.LocationHelpText.Visibility == Visibility.Visible, "Standorthilfe");
                Check(window.TrafficPanel.Visibility == Visibility.Collapsed, "Datenrate im Leerlauf ausgeblendet");
                Check(!window.HistoryButton.IsEnabled && window.HistoryPanel.Visibility == Visibility.Collapsed,
                    "Verlauf bei Ende entfernt");
                Arrange(view, 700, 460);
                Check(window.ActionFooter.ActualHeight > 0 && window.ActionFooter.ActualHeight < 150, "Fußleiste");
            }
            // Erst nach allen Vorschaubildern mit synthetischen Zugangsdaten testen.
            CheckWifiQr(window, ready, active, legacy);
            Console.WriteLine(legacy ? "Windows-Profil DE/EN/DE OK" : "Temporärer Modus DE/EN/DE OK");
        }
    }

    private static void CheckCloseWait()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Ein Zeitlimit darf den Wächter nicht abbrechen. Auf einem
        // Hintergrundthread warten, damit der WPF-Dispatcher frei bleibt.
        Task.Run(async () =>
        {
            Check(!await MainWindow.WaitForRecoveryAsync(completion.Task, TimeSpan.FromMilliseconds(20))
                  && !completion.Task.IsCompleted, "Rücknahme läuft nach Zeitlimit weiter");
            var pending = MainWindow.WaitForRecoveryAsync(completion.Task, TimeSpan.FromSeconds(1));
            Check(!pending.IsCompleted, "Schließen wartet");
            completion.SetResult();
            Check(await pending, "Wächter bestätigt Rücknahme");
        }).GetAwaiter().GetResult();
    }

    private static void CheckHistory(MainWindow window, Grid view, BridgeStatus active, bool en, string? target)
    {
        window.MenuButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(window.HistoryButton.IsEnabled && (string)window.HistoryButton.Content ==
            (en ? "Traffic history" : "Datenverlauf"), "Schaltfläche Datenverlauf");
        window.HistoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(window.HistoryPanel.Visibility == Visibility.Visible &&
            window.HistoryWaiting.Visibility == Visibility.Visible && window.DeviceCountText.Text.EndsWith('–'),
            "Unbekannte Geräteanzahl und ausstehende Messung");
        window.RenderHistory(null, 0);
        Check(window.DeviceCountText.Text.EndsWith('0') &&
              window.HistoryNote.Text == (string)window.FindResource("UiHistoryNoDevice"), "Keine Geräte");
        var silent = new TrafficHistory([new(0, 0, 2), new(0, 0, 4)], 0, 0, 6);
        window.RenderHistory(silent, 1);
        Check(window.HistoryNote.Text == (string)window.FindResource("UiHistoryQuiet"),
            "Hinweis bei mehreren Nullmessungen");
        Check(MainWindow.HistoryHint(silent, null) == "UiHistoryNote" &&
              MainWindow.HistoryHint(silent, 0) == "UiHistoryNoDevice" &&
              MainWindow.HistoryHint(null, 1) == "UiHistoryNote" &&
              MainWindow.HistoryHint(new([new(0, 0, 7)], 0, 0, 7), 1) == "UiHistoryNote" &&
              MainWindow.HistoryHint(new([new(0, 0, 3), new(0, 0, 2.9)], 0, 0, 5.9), 1) == "UiHistoryNote" &&
              MainWindow.HistoryHint(new([new(0, 0, 4), new(0, 0.0001, 2)], 0, 0, 6), 1) == "UiHistoryNote",
            "Keine Warnung aus Rundung, Zeitlücke oder unbekannter Gerätezahl");
        var points = new[] { 40, 58, 65, 72, 81, 76, 80, 66, 54, 72, 77, 80, 75, 79, 83.1 }
            .Select((up, i) => new TrafficRate(up, 2.4 + (i % 7) * .65)).ToArray();
        var normal = new TrafficHistory(points, points.Average(p => p.Up), points.Average(p => p.Down), 30)
            { Errors = 0, Discards = 0 };
        window.RenderHistory(normal with { Errors = 3, Discards = 1 }, 1);
        Check(window.PacketCounters.Text.Contains(en ? "Packet errors  3" : "Paketfehler  3") &&
              window.PacketCounters.Text.EndsWith("1") && window.PacketCounters.Foreground.ToString() == "#FFFFB887",
              "Fehler und verworfene Pakete werden getrennt angezeigt");
        window.RenderHistory(normal, 1);
        Check(window.PacketCounters.Text.EndsWith("0") && window.PacketCounters.Foreground == window.Foreground,
              "Echte Nullwerte heben den Hinweis auf");
        Arrange(view, 1000, 660);
        Check(window.UpCurve.Data.Bounds.Width == 450 && window.DownCurve.Data.Bounds.Width == 450 &&
            window.MissingBands.Data is null &&
            window.HistoryNote.Text == (string)window.FindResource("UiHistoryNote") &&
            window.HistoryWaiting.Visibility == Visibility.Collapsed &&
            window.HistoryUp.Text == (en ? "83.1 Mbit/s" : "83,1 Mbit/s"), "Verlauf mit Achsen und Zahlenformat");
        points[5] = points[6] = new(0, 0, 2, Missing: true);
        var known = points.Where(p => !p.Missing).ToArray();
        window.RenderHistory(new(points, known.Average(p => p.Up), known.Average(p => p.Down), 30), 1);
        Arrange(view, 1000, 660);
        Check(window.PacketCounters.Text.Count(c => c == '–') == 2 &&
              window.HistoryBackButton.TranslatePoint(new Point(0, window.HistoryBackButton.ActualHeight),
                  window.HistoryPanel).Y <= window.HistoryPanel.ActualHeight + .5,
              "Keine erfundenen Nullwerte und vollständiger Zurück-Knopf");
        foreach (var curve in new[] { window.UpCurve.Data, window.DownCurve.Data })
        {
            var parts = PathGeometry.CreateFromGeometry(curve).Figures;
            Check(parts.Count == 2 && parts[0].StartPoint.X == 0 && parts[1].StartPoint.X == 210 &&
                  new PathGeometry([parts[0]]).Bounds.Right == 150, "Keine Linie durch eine Messlücke");
        }
        Check(window.MissingBands.Data?.Bounds == new Rect(150, 0, 60, 110) &&
              window.HistoryNote.Text == (string)window.FindResource("UiHistoryGap") &&
              window.HistoryScale.Text.Contains(en ? "missing data" : "Messlücke"), "Messlücke mit Legende");
        if (target is not null)
            RenderSample(view, Path.Combine(target, en ? "traffic-en.png" : "traffic.png"));
        var gap = new TrafficRate(0, 0, 4, Missing: true);
        window.RenderHistory(new([new(5, 6), gap], 5, 6, 6), 1);
        Check(window.HistoryUp.Text == "–" && window.HistoryDown.Text == "–" &&
              window.AverageUp.Text == (en ? "Ø  5.0 Mbit/s" : "Ø  5,0 Mbit/s") &&
              window.HistoryNote.Text == (string)window.FindResource("UiHistoryGap"), "Letzter Messwert fehlt");
        window.RenderHistory(new([gap, gap], 0, 0, 8), null);
        Check(window.UpCurve.Data.IsEmpty() && window.DownCurve.Data.IsEmpty() &&
              window.HistoryUp.Text == "–" && window.AverageUp.Text == "" && window.AverageDown.Text == "" &&
              window.HistoryNote.Text == (string)window.FindResource("UiHistoryGap"), "Messlücke ohne gültige Werte");
        Check(MainWindow.HistoryHint(new([new(0, 0), gap, new(0, 0)], 0, 0, 8), 1) == "UiHistoryGap" &&
              MainWindow.HistoryHint(new([gap, new(0, 0, 4), new(0, 0)], 0, 0, 10), 1) == "UiHistoryQuiet" &&
              MainWindow.HistoryHint(new([gap], 0, 0, 4), 0) == "UiHistoryNoDevice",
            "Pause erfordert zusammenhängende gültige Nullmessungen");
        window.RenderHistory(new([new(0, 0, 1), new(4, 8, 3)], 3, 6, 4), 2);
        var step = PathGeometry.CreateFromGeometry(window.UpCurve.Data).Figures.Single();
        Check(step.Segments[0] is PolyLineSegment line && line.Points[0].X == 112.5 &&
              line.Points[^1].X == 450 && window.MissingBands.Data is null,
            "Ungleiche Zeitintervalle maßstabsgetreu");
        window.HistoryBackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(window.MenuDetails.Visibility == Visibility.Visible, "Zurück aus Datenverlauf");
        window.HistoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Render(active with { WifiActive = false });
        Check(window.HistoryPanel.Visibility == Visibility.Collapsed && !window.HistoryButton.IsEnabled &&
              window.UpCurve.Data is null && window.DownCurve.Data is null &&
              window.MissingBands.Data is null, "Keine Altdaten nach Senderverlust");
        window.MenuCloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void CheckWifiQr(MainWindow window, BridgeStatus ready, BridgeStatus active, bool legacy)
    {
        bool Cleared() => window.QrPanel.Visibility == Visibility.Collapsed && window.QrImage.Source is null;
        window.Render(ready);
        window.MenuButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Cleared() && !window.QrButton.IsEnabled, "Kein QR-Code im Leerlauf");
        if (legacy)
        {
            window.Render(active);
            Check(window.QrButton.Visibility == Visibility.Collapsed && Cleared(), "Kein QR im Windows-Profil");
            return;
        }

        window.SsidBox.Text = """Köln 東京\;,:" VR""";
        window.PasswordBox.Password = """Test\;,:"1234""";
        foreach (var incomplete in new[] { active with { WifiActive = false },
                     active with { MonitorActive = false }, active with { CanStop = false } })
        {
            window.Render(incomplete);
            Check(!window.QrButton.IsEnabled && Cleared(), "QR nur bei bestätigter eigener Sitzung");
        }
        window.Render(active);
        Check(window.QrButton.Visibility == Visibility.Visible && window.QrButton.IsEnabled, "QR verfügbar");
        window.QrButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(window.QrPanel.Visibility == Visibility.Visible, "QR geöffnet");
        if (window.QrImage.Source is not BitmapSource image)
            throw new InvalidOperationException("QR-Bild fehlt");
        CheckQrPixels(image);
        CheckQrLayout(window, """WIFI:T:WPA;S:Köln 東京\\\;\,\:\" VR;P:Test\\\;\,\:\"1234;;""");
        window.QrBackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Cleared(), "Zurück entfernt das QR-Bild");
        window.QrButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(window.QrImage.Source is BitmapSource, "QR erneut geöffnet");
        window.Render(ready);
        Check(Cleared() && !window.QrButton.IsEnabled, "Sitzungsende entfernt das QR-Bild");
        // Maximale Länge mit einem Escape-Zeichen pro Zeichen.
        window.SsidBox.Text = new string(';', 32);
        window.PasswordBox.Password = new string(',', 63);
        window.Render(active);
        window.QrButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckQrLayout(window, "WIFI:T:WPA;S:" + string.Concat(Enumerable.Repeat(@"\;", 32)) +
            ";P:" + string.Concat(Enumerable.Repeat(@"\,", 63)) + ";;");
        window.Render(ready);
        var emoji = string.Concat(Enumerable.Repeat("🥽", 8));
        foreach (var (name, password, expected) in new[]
        {
            (emoji, "Demo1234", $"WIFI:T:WPA;S:{emoji};P:Demo1234;;"),
            ("Café", "Demo1234", "WIFI:T:WPA;S:Café;P:Demo1234;;"),
            ("VR.Test", ".Test.42.", "WIFI:T:WPA;S:VR.Test;P:.Test.42.;;"),
            ("VR>Test", ">Test>42>", "WIFI:T:WPA;S:VR>Test;P:>Test>42>;;"),
            ("VR{Test", "{Test{42{", "WIFI:T:WPA;S:VR{Test;P:{Test{42{;;"),
            ("Cafe\u0301", "Demo1234", "WIFI:T:WPA;S:Cafe\u0301;P:Demo1234;;"),
            ("WLAN-ÜÄÖ", "  Probe  ", "WIFI:T:WPA;S:WLAN-ÜÄÖ;P:  Probe  ;;"),
            (new string('ä', 16), "Demo1234", $"WIFI:T:WPA;S:{new string('ä', 16)};P:Demo1234;;"),
            (@"VR\", @"Test123\", @"WIFI:T:WPA;S:VR\\;P:Test123\\;;"),
            ("VR;S:Test;P:Test", "Test;T:WPA;H:true", @"WIFI:T:WPA;S:VR\;S\:Test\;P\:Test;P:Test\;T\:WPA\;H\:true;;")
        })
        {
            window.SsidBox.Text = name;
            window.PasswordBox.Password = password;
            window.Render(active);
            window.QrButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckQrLayout(window, expected);
            window.Render(ready);
        }
    }

    private static void CheckQrLayout(MainWindow window, string expected)
    {
        var view = (Grid)window.Content;
        var reader = new BarcodeReaderGeneric();
        reader.Options.PossibleFormats = [BarcodeFormat.QR_CODE];
        // 853 × 571 bei 132 dpi reproduziert ungleich breite QR-Zellen.
        foreach (var (w, h) in new[] { (700, 460), (1000, 660), (853, 571) })
        foreach (var dpi in w == 853 ? new[] { 132 } : new[] { 96, 120, 144, 168, 192 })
        {
            Arrange(view, w, h);
            double scale = dpi / 96d;
            // Ein RenderTargetBitmap löst selbst keinen Monitorwechsel aus.
            if (dpi != 96 || VisualTreeHelper.GetDpi(window).DpiScaleX != 1) window.FitQr(scale);
            view.UpdateLayout();
            var back = window.QrBackButton.TransformToAncestor(view).TransformBounds(new Rect(window.QrBackButton.RenderSize));
            Check(back.Bottom <= h && back.Top > 0 && back.Height > 0, "Code ausblenden bleibt erreichbar");
            var bitmap = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
            // Nur den tatsächlich gezeichneten QR-Ausschnitt im Speicher dekodieren.
            var bounds = window.QrImage.TransformToAncestor(view).TransformBounds(new Rect(window.QrImage.RenderSize));
            if (window.QrImage.Source is not BitmapSource image) throw new InvalidOperationException("QR-Bild fehlt.");
            int modules = image.PixelWidth / 3;
            double step = bounds.Width * scale / modules;
            Check(Math.Abs(step - Math.Round(step)) < 0.001 && step >= 2.999 &&
                  Math.Abs(bounds.Width - bounds.Height) < 0.001,
                  $"Quadratische QR-Zellen auf ganzen Pixeln bei {w} × {h}, {dpi} dpi");
            int x = (int)(bounds.X * scale), y = (int)(bounds.Y * scale);
            int width = (int)Math.Ceiling(bounds.Width * scale), height = (int)Math.Ceiling(bounds.Height * scale);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(new Int32Rect(x, y, width, height), pixels, width * 4, 0);
            var decoded = reader.Decode(pixels, width, height, RGBLuminanceSource.BitmapFormat.BGRA32);
            Check(decoded?.Text == expected, $"QR im Fenster {w} × {h}, {dpi} dpi");
            // Auch die WLAN-Felder prüfen, ohne ihren Inhalt in der Ausgabe zu zeigen.
            Check(decoded is not null && ResultParser.parseResult(decoded) is WifiParsedResult wifi &&
                wifi.Ssid == window.SsidBox.Text && wifi.Password == window.PasswordBox.Password &&
                wifi.NetworkEncryption == "WPA" && !wifi.Hidden, $"WLAN-Felder bei {w} × {h}, {dpi} dpi");
        }
    }

    private static void CheckQrPixels(BitmapSource image)
    {
        int size = image.PixelWidth;
        Check(image.PixelHeight == size && image.Format == PixelFormats.Gray8, "Quadratisches Graustufenbild");
        var pixels = new byte[size * size];
        image.CopyPixels(pixels, size, 0);

        // Die erste schwarze Zeile der linken Suchmarke ist sieben Module breit.
        int start = Array.IndexOf(pixels, (byte)0);
        Check(start >= 0, "QR-Suchmarke fehlt");
        int margin = start % size;
        int run = Array.IndexOf(pixels, (byte)255, start) - start;
        Check(margin == 12 && start / size == margin && margin * 7 == run * 4, "Vier Module zu je drei Pixeln Ruhezone");
        for (int y = 0; y < size; y++)
        {
            var row = pixels.AsSpan(y * size, size);
            Check(y < margin || y >= size - margin
                ? !row.ContainsAnyExcept((byte)255)
                : !row[..margin].ContainsAnyExcept((byte)255) && !row[^margin..].ContainsAnyExcept((byte)255),
                "Weiße Ruhezone an allen vier Seiten");
        }

        // Unabhängig vom Generator die angezeigten Pixel lesen. Keine Ausgabe des Inhalts.
        var reader = new BarcodeReaderGeneric();
        reader.Options.PossibleFormats = [BarcodeFormat.QR_CODE];
        reader.Options.PureBarcode = true;
        var decoded = reader.Decode(pixels, size, size, RGBLuminanceSource.BitmapFormat.Gray8);
        Check(decoded?.Text == """WIFI:T:WPA;S:Köln 東京\\\;\,\:\" VR;P:Test\\\;\,\:\"1234;;""",
              "WLAN-QR mit Unicode und maskierten Sonderzeichen");
    }

    internal static void Arrange(FrameworkElement view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    private static void Check(bool success, string test)
    {
        if (!success) throw new InvalidOperationException(test);
    }

    internal static void RenderSample(FrameworkElement view, string path)
    {
        var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var context = background.RenderOpen())
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(11, 18, 32)), null, new Rect(view.RenderSize));
        image.Render(background);
        image.Render(view);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(path);
        png.Save(output);
    }
}

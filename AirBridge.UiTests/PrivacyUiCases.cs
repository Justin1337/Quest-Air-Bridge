using AirBridge.App;
using AirBridge.Core;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;

internal static class PrivacyUiCases
{
    internal static async Task RunAsync()
    {
        var session = new OfflineSession();
        var window = new MainWindow(false, false, session);
        var copies = new List<string>();
        bool fail = false;
        window.CopyPassword = text =>
        {
            copies.Add(text);
            if (fail) throw new COMException("Testfehler " + text);
        };

        void Reveal(string expected)
        {
            // WPF setzt den Haken vor dem Click-Ereignis.
            window.RevealBox.IsChecked = true;
            Click(window.RevealBox);
            Check(window.RevealBox.IsChecked == true && window.PasswordBox.Visibility == Visibility.Collapsed &&
                  window.VisiblePasswordBox.Visibility == Visibility.Visible &&
                  window.VisiblePasswordBox.Text == expected, "Passwort unverändert eingeblendet");
        }

        void Masked(string expected, string step) =>
            Check(window.RevealBox.IsChecked == false && window.PasswordBox.Visibility == Visibility.Visible &&
                  window.PasswordBox.Password == expected && window.VisiblePasswordBox.Visibility == Visibility.Collapsed &&
                  window.VisiblePasswordBox.Text.Length == 0 && !window.VisiblePasswordBox.CanUndo, step);

        const string initial = " Test 01 ";
        const string edited = "  Test  02! ";
        const string final = " Test 03!  ";
        window.PasswordBox.Password = initial;
        Masked(initial, "Passwort anfangs verdeckt");
        var saved = new List<bool>();
        window.SaveLanguage = saved.Add;
        AssistiveInput.Toggle(window.RevealBox);
        Check(window.VisiblePasswordBox.Text == initial, "Bedienhilfe zeigt Testpasswort");
        AssistiveInput.Select(window.EnglishOption);
        Masked(initial, "Sprachauswahl per Bedienhilfe verdeckt Passwort");
        AssistiveInput.Select(window.GermanOption);
        Check(saved.SequenceEqual([true, false]) && window.Language.GetSpecificCulture().Name == "de-DE",
            "Bedienhilfe speichert jede Sprachwahl einmal");
        AssistiveInput.Toggle(window.RevealBox);
        AssistiveInput.Toggle(window.RevealBox);
        Masked(initial, "Bedienhilfe verdeckt Testpasswort");
        Reveal(initial);
        window.VisiblePasswordBox.Text = edited;
        window.RevealBox.IsChecked = false;
        Click(window.RevealBox);
        Masked(edited, "Abwählen erhält Änderungen einschließlich Leerzeichen");

        Reveal(edited);
        window.VisiblePasswordBox.Text = final;
        Click(window.MenuButton);
        Check(window.MenuOverlay.Visibility == Visibility.Visible, "Menü geöffnet");
        Masked(final, "Menü verdeckt geänderte Eingabe");
        Click(window.MenuCloseButton);
        Masked(final, "Menü schließen holt keinen Klartext zurück");
        Reveal(final);
        Check(window.DismissOverlayOrPassword(), "Escape verarbeitet");
        Masked(final, "Escape verdeckt das Passwort");
        Check(!window.DismissOverlayOrPassword(), "Kein offenes Element nach Escape");

        Reveal(final);
        window.VisiblePasswordBox.Text = initial;
        window.HideSensitiveViews();
        window.HideSensitiveViews();
        Masked(initial, "Mehrfacher Fokusverlust erhält die letzte Eingabe");
        Reveal(initial);
        window.VisiblePasswordBox.Text = edited;
        window.SuspendSession();
        Masked(edited, "Standby entfernt Klartext");
        await window.ResumeSessionAsync();
        Masked(edited, "Aufwachen zeigt keinen Klartext");
        Check(session.Interruptions == 1 && session.Diagnoses == 1 && copies.Count == 0,
            "Keine automatische Kopie während des Bedienens");

        foreach (bool english in new[] { true, false })
        {
            Reveal(edited);
            window.VisiblePasswordBox.Text = final;
            window.SetLanguage(english);
            Masked(final, "Sprachwechsel verdeckt die aktuelle Eingabe");
            var status = (window.StateText.Text, window.DetailText.Text);

            void Copy(string expected, bool error)
            {
                fail = error;
                int before = copies.Count;
                Click(window.CopyPasswordButton);
                Check(copies.Count == before + 1 && copies[^1] == expected, "Genau eine Kopie der aktuellen Eingabe");
                Masked(expected, "Kopierversuch entfernt Klartext");
                string label = error ? (english ? "Failed" : "Fehler") : (english ? "Copied" : "Kopiert");
                Check(window.CopyPasswordButton.Content as string == label &&
                      status == (window.StateText.Text, window.DetailText.Text),
                    "Kopierrückmeldung nur auf der Schaltfläche");
            }

            // Mehrere Versuche direkt nacheinander, auch während die vorige Rückmeldung steht.
            Reveal(final);
            window.VisiblePasswordBox.Text = initial;
            Copy(initial, true);
            Copy(initial, false);
            Reveal(initial);
            window.VisiblePasswordBox.Text = edited;
            Copy(edited, false);
            Copy(edited, true);
            window.SetLanguage(!english);
            Check(window.CopyPasswordButton.Content as string == (english ? "Fehler" : "Failed"),
                "Kopierrückmeldung wechselt die Sprache");
        }
        Reveal(edited);
        window.VisiblePasswordBox.Clear();
        window.HideSensitiveViews();
        Masked("", "Gelöschte Eingabe bleibt leer");
        Check(window.CopyPasswordButton.Content as string == "Copy" && window.CopyPasswordButton.ToolTip is null,
            "Neue Eingabe entfernt die vorherige Kopierrückmeldung");
        window.Close();
        Check(copies.Count == 8, "Nur ausdrückliche Klicks kopieren");
        Check(saved.Count == 2, "Die Anzeige der Sprache speichert ohne Auswahl keinen Wert");
    }

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("WPF-Passwort: " + step);
    }

    private sealed class OfflineSession : IBridgeSession
    {
        internal int Interruptions, Diagnoses;

        public void InterruptForSleep() => Interruptions++;
        public Task<BridgeStatus> DiagnoseAsync()
        {
            Diagnoses++;
            return Task.FromResult(new BridgeStatus("Bereit zum Start", "", "DWA-F18", "Test",
                "Test", "Test", "Windows", "OK", true, false));
        }

        public void CancelActiveCheck() { }
        public Task<BridgeStatus> StartAsync(string ssid, string password, CancellationToken cancel) =>
            throw new NotSupportedException();
        public Task<BridgeStatus> StopAsync() => throw new NotSupportedException();
        public Task<bool?> HasActiveSenderAsync() => throw new NotSupportedException();
        public Task<BridgeStatus> CheckActiveSessionAsync() => throw new NotSupportedException();
        public string? ReadTraffic() => null;
        public TrafficHistory? ReadHistory() => null;
        public Task<IReadOnlyList<DiagnosticRow>> TroubleshootAsync(bool english, CancellationToken token) =>
            throw new NotSupportedException();
    }
}

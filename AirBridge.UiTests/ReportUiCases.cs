using AirBridge.App;
using AirBridge.Core;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

internal static class ReportUiCases
{
    internal static async Task ExerciseAsync(string? target)
    {
        foreach (bool english in new[] { false, true })
        {
            // Der Bericht muss auch bei mehrzeiligen Windows-Details ausschließlich
            // aus den bekannten Befunden bestehen. Die echte Zwischenablage bleibt unberührt.
            DiagnosticRow Row(DiagnosticFinding code, int level = 0) =>
                new("RawName", "RawData\nPrivateLine", level, code);
            DiagnosticRow[] sample =
            [
                Row(DiagnosticFinding.UsbOk), Row(DiagnosticFinding.ServicesOk),
                Row(DiagnosticFinding.WifiOk), Row(DiagnosticFinding.PairOk),
                Row(DiagnosticFinding.InternetOk), Row(DiagnosticFinding.HotspotActive),
                Row(DiagnosticFinding.NoClientsAutoOff, 1)
            ];
            int copies = 0, calls = 0;
            string? captured = null;
            var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = new TaskCompletionSource<IReadOnlyList<DiagnosticRow>>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<IReadOnlyList<DiagnosticRow>> Fake(CancellationToken token)
            {
                switch (++calls)
                {
                    case 1: return Task.FromResult<IReadOnlyList<DiagnosticRow>>(sample);
                    case 2: return Task.FromResult<IReadOnlyList<DiagnosticRow>>([]);
                    case 3: throw new InvalidOperationException("RawData");
                    default: started.SetResult(token); return pending.Task;
                }
            }
            var window = new TroubleshootWindow(english, Fake, text =>
            {
                if (++copies == 1) throw new COMException();
                captured = text;
            });
            var view = (Border)window.Content;
            Check(!window.OpenSummary.IsEnabled, "Kurzbericht vor der Prüfung gesperrt");
            await window.CheckAsync();
            Check(window.OpenSummary.IsEnabled && window.Checks.Items.Count == sample.Length &&
                  window.Summary.Text.Contains(english ? "Warnings 1" : "Hinweise 1"), "Anzahl Hinweise");
            Click(window.OpenSummary);
            string ReadPreview() => string.Concat(window.PreviewText.Inlines.Cast<Run>().Select(run => run.Text));
            var preview = ReadPreview();
            var version = typeof(TroubleshootWindow).Assembly.GetName().Version!.ToString(3);
            Check(preview == $"Quest Air Bridge {version}{Environment.NewLine}{Environment.NewLine}{DiagnosticReport.Create(sample, english)}" &&
                  preview.Contains(english ? "five minutes" : "fünf Minuten") &&
                  !preview.Contains("Raw") && !preview.Contains("PrivateLine") &&
                  window.ResultsPane.Visibility == Visibility.Collapsed &&
                  window.ReportPane.Visibility == Visibility.Visible && copies == 0, "Nur feste Texte vor dem Kopieren");
            Program.Arrange(view, 440, 390);
            Check(window.ReportBack.ActualWidth + window.CopyReport.ActualWidth < window.ReportActions.ActualWidth &&
                  window.ReportScroll.ViewportHeight > 70, "Kompakte Vorschau");
            Program.Arrange(view, window.Width, window.Height);
            if (target is not null)
                Program.RenderSample(view, Path.Combine(target, english ? "report-en.png" : "report.png"));
            Click(window.CopyReport);
            Check(captured is null && window.Summary.Text.Contains(english ? "busy" : "belegt"), "Belegte Zwischenablage");
            Click(window.CopyReport);
            Check(copies == 2 && captured == preview, "Kopierter Inhalt entspricht Vorschau");
            await window.CheckAsync();
            Check(calls == 1, "Keine zweite Abfrage in der Vorschau");
            Click(window.ReportBack);
            Click(window.CopyReport);
            Check(ReadPreview() == "" && copies == 2 && window.Checks.Items.Count == sample.Length,
                "Zurück entfernt Vorschau und erhält Detailansicht");
            await window.CheckAsync();
            Check(!window.OpenSummary.IsEnabled && window.Checks.Items.Count == 0, "Keine alten Daten bei leerem Ergebnis");
            await window.CheckAsync();
            Check(!window.OpenSummary.IsEnabled && !window.Summary.Text.Contains("RawData") && window.CheckAgain.IsEnabled,
                "Fehler bricht die Vorschau ab");
            var finalCheck = window.CheckAsync();
            var token = await started.Task;
            await window.CheckAsync();
            Check(calls == 4 && !window.CheckAgain.IsEnabled, "Keine parallele Diagnose");
            window.Close();
            pending.SetResult(sample);
            await finalCheck;
            Check(token.IsCancellationRequested && window.Checks.Items.Count == 0 && !window.OpenSummary.IsEnabled,
                "Späte Antwort nach Schließen verworfen");
            await CheckReconnectAsync(english);
        }
        Console.WriteLine("Kurzbericht, Zwischenablage und Abbruch DE/EN OK");
    }

    private static async Task CheckReconnectAsync(bool english)
    {
        // Jedes erneute Prüfen ersetzt den vorherigen Hinweis vollständig.
        DiagnosticRow row = new("Test", "Test", 1, DiagnosticFinding.NoClientsAutoOff);
        string? copied = null;
        var dialog = new TroubleshootWindow(english,
            _ => Task.FromResult<IReadOnlyList<DiagnosticRow>>([row]), text => copied = text);
        foreach (var finding in new[] { DiagnosticFinding.NoClientsAutoOff,
            DiagnosticFinding.NoClientsTimeoutDisabled, DiagnosticFinding.NoClients, DiagnosticFinding.ClientIpOk })
        {
            bool connected = finding == DiagnosticFinding.ClientIpOk;
            row = row with { Finding = finding, Level = connected ? 0 : 1 };
            await dialog.CheckAsync();
            var hints = (english ? "Warnings " : "Hinweise ") + (connected ? "0" : "1");
            Check(dialog.Checks.Items.Count == 1 && dialog.Summary.Text.Contains(hints), "Aktueller Gerätestatus");
            Click(dialog.OpenSummary);
            Click(dialog.CopyReport);
            Check(copied != null && copied.EndsWith(DiagnosticReport.Create([row], english), StringComparison.Ordinal) &&
                copied.Contains(english ? "five minutes" : "fünf Minuten") == (finding == DiagnosticFinding.NoClientsAutoOff),
                "Keine veraltete Abschaltwarnung");
            Click(dialog.ReportBack);
            copied = null;
        }
        dialog.Close();
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("WPF-Kurzbericht: " + step);
    }
}

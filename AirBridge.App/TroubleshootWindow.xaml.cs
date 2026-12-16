using AirBridge.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace AirBridge.App;

public partial class TroubleshootWindow : Window
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<DiagnosticRow>>> _diagnose;
    private readonly Action<string> _copy;
    private readonly bool _english;
    private readonly CancellationTokenSource _closed = new();
    private IReadOnlyList<DiagnosticRow> _rows = [];
    private string? _preview;
    private string T(string de, string en) => _english ? en : de;

    public TroubleshootWindow(IBridgeSession bridge, bool english)
        : this(english, token => bridge.TroubleshootAsync(english, token), Clipboard.SetText) { }

    internal TroubleshootWindow(bool english,
        Func<CancellationToken, Task<IReadOnlyList<DiagnosticRow>>> diagnose, Action<string> copy)
    {
        InitializeComponent();
        _diagnose = diagnose;
        _copy = copy;
        _english = english;
        Title = Heading.Text = T("Probleme erkennen", "Troubleshoot");
        CheckAgain.Content = T("Erneut prüfen", "Check again");
        OpenSummary.Content = T("Kurzbericht", "Summary");
        ReportBack.Content = T("Zurück", "Back");
        PreviewLabel.Text = T("VORSCHAU", "PREVIEW");
        CopyReport.Content = T("Kopieren", "Copy");
        CloseReport.ToolTip = T("Schließen", "Close");
        AutomationProperties.SetName(CloseReport, (string)CloseReport.ToolTip);
        Closed += (_, _) =>
        {
            _closed.Cancel();
            ResetResults();
        };
    }

    private void ResetResults()
    {
        _rows = [];
        _preview = null;
        PreviewText.Inlines.Clear();
        OpenSummary.IsEnabled = false;
        Checks.Items.Clear();
        ResultsPane.ScrollToTop();
    }

    private async void RunChecks(object sender, RoutedEventArgs e) => await CheckAsync();

    internal async Task CheckAsync()
    {
        if (!CheckAgain.IsEnabled || _closed.IsCancellationRequested || _preview is not null) return;
        CheckAgain.IsEnabled = false;
        ResetResults();
        Summary.Text = T("Die Prüfung ändert nichts am PC. Für geschützte Freigaben kann Windows nach Administratorrechten fragen.",
            "These checks make no changes. Windows may request administrator permission to inspect internet sharing.");
        try
        {
            var token = _closed.Token;
            var results = await Task.Run(() => _diagnose(token), token);
            if (token.IsCancellationRequested) return;
            _rows = results.OrderByDescending(r => r.Level).ToArray();
            foreach (var row in _rows)
                Checks.Items.Add(new { row.Name, row.Detail, Mark = row.Level switch { 2 => "!", 1 => "i", _ => "✓" },
                    Color = row.Level switch { 2 => "#FF8189", 1 => "#F2C577", _ => "#56E3C0" } });
            OpenSummary.IsEnabled = _rows.Count > 0;
            ShowCounts();
        }
        catch (Exception) when (_closed.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ResetResults();
            Summary.Text = T("Prüfung unvollständig", "Check incomplete") + $" (0x{ex.HResult:X8})";
        }
        finally { CheckAgain.IsEnabled = !_closed.IsCancellationRequested; }
    }

    private void ShowCounts()
    {
        var errors = _rows.Count(r => r.Level == 2);
        var ok = _rows.Count(r => r.Level == 0);
        var hints = _rows.Count - errors - ok;
        Summary.Text = _rows.Count == 0
            ? T("Keine Ergebnisse verfügbar. Bitte erneut prüfen.", "No results available. Check again.")
            : T($"Fehler {errors}   ·   Hinweise {hints}   ·   OK {ok}",
                $"Errors {errors}   ·   Warnings {hints}   ·   OK {ok}");
    }

    private void OpenSummary_Click(object sender, RoutedEventArgs e)
    {
        if (!OpenSummary.IsEnabled || _preview is not null) return;
        var body = DiagnosticReport.Create(_rows, _english);
        if (body.Length == 0) return;
        var version = typeof(TroubleshootWindow).Assembly.GetName().Version!.ToString(3);
        // Die Vorschau und der Kopiervorgang nutzen exakt denselben Text.
        var title = $"Quest Air Bridge {version}";
        _preview = title + Environment.NewLine + Environment.NewLine + body;
        FormatPreview(title, body);
        Summary.Text = T("Ohne WLAN-Namen, Adressen und Gerätekennungen. „Kopieren“ legt den Text in die Zwischenablage. Die App sendet ihn nicht.",
            "Wi-Fi names, addresses and device IDs are omitted. Copy puts the text on your clipboard. The app does not send it.");
        Heading.Text = (string)OpenSummary.Content;
        ResultsPane.Visibility = ResultActions.Visibility = Visibility.Collapsed;
        ReportPane.Visibility = ReportActions.Visibility = Visibility.Visible;
        ReportScroll.ScrollToTop();
        CopyReport.Content = T("Kopieren", "Copy");
        ReportBack.Focus();
    }

    // Farbe ergänzt die ausgeschriebenen Kategorien nur in der Vorschau.
    private void FormatPreview(string title, string body)
    {
        var runs = PreviewText.Inlines;
        runs.Clear();
        runs.Add(new Run(title + Environment.NewLine) { FontWeight = FontWeights.SemiBold });
        foreach (var line in body.Split(Environment.NewLine))
        {
            runs.Add(new Run(Environment.NewLine));
            int cut = line.IndexOf(']') + 1;
            var category = line[..cut];
            var color = category switch
            {
                "[OK]" => Color.FromRgb(89, 230, 198),
                "[Fehler]" or "[Error]" => Color.FromRgb(255, 129, 137),
                _ => Color.FromRgb(242, 197, 119)
            };
            runs.Add(new Run(category) { Foreground = new SolidColorBrush(color), FontWeight = FontWeights.SemiBold });
            runs.Add(new Run(line[cut..]));
        }
    }

    private void CopyReport_Click(object sender, RoutedEventArgs e)
    {
        if (_preview is null || _closed.IsCancellationRequested) return;
        try
        {
            _copy(_preview);
            CopyReport.Content = T("Kopiert", "Copied");
            Summary.Text = T("Der Kurzbericht liegt in der Zwischenablage.", "Summary copied to the clipboard.");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            CopyReport.Content = T("Kopieren", "Copy");
            Summary.Text = T("Die Zwischenablage ist belegt. Bitte erneut kopieren.", "Clipboard busy. Try copying again.");
        }
    }

    private void ReportBack_Click(object sender, RoutedEventArgs e) => ShowDetails();

    private void ShowDetails()
    {
        if (_preview is null) return;
        _preview = null;
        PreviewText.Inlines.Clear();
        Heading.Text = Title;
        ShowCounts();
        ReportPane.Visibility = ReportActions.Visibility = Visibility.Collapsed;
        ResultsPane.Visibility = ResultActions.Visibility = Visibility.Visible;
        OpenSummary.Focus();
    }

    private void OnPreviewKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _preview is null) return;
        e.Handled = true;
        ShowDetails();
    }
}

using AirBridge.Core;
using System.Windows;

namespace AirBridge.App;

public partial class TroubleshootWindow : Window
{
    private readonly BridgeController _bridge;
    private readonly bool _english;
    private readonly CancellationTokenSource _closed = new();
    private string T(string de, string en) => _english ? en : de;

    public TroubleshootWindow(BridgeController bridge, bool english)
    {
        InitializeComponent();
        _bridge = bridge;
        _english = english;
        Title = Heading.Text = T("Probleme erkennen", "Troubleshoot");
        CheckAgain.Content = T("Erneut prüfen", "Check again");
        CloseReport.ToolTip = T("Schließen", "Close");
        Closed += (_, _) => _closed.Cancel();
    }

    private async void RunChecks(object sender, RoutedEventArgs e)
    {
        if (!CheckAgain.IsEnabled) return;
        CheckAgain.IsEnabled = false;
        Checks.Items.Clear();
        Summary.Text = T("Die Prüfung ändert nichts am PC. Für geschützte Freigaben kann Windows nach Administratorrechten fragen.",
            "These checks make no changes. Windows may request administrator permission to inspect internet sharing.");
        try
        {
            var results = await Task.Run(() => _bridge.TroubleshootAsync(_english, _closed.Token));
            if (_closed.IsCancellationRequested) return;
            foreach (var row in results.OrderByDescending(r => r.Level))
                Checks.Items.Add(new { row.Name, row.Detail, Mark = row.Level switch { 2 => "!", 1 => "i", _ => "✓" },
                    Color = row.Level switch { 2 => "#FF8189", 1 => "#F2C577", _ => "#56E3C0" } });
            Summary.Text = T("Probleme und Hinweise stehen oben. Die Prüfung hat keine Einstellungen geändert.",
                "Issues and tips appear first. No settings were changed.");
        }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested) { }
        catch (Exception ex) { Summary.Text = T("Prüfung unvollständig", "Check incomplete") + $" (0x{ex.HResult:X8})"; }
        finally { CheckAgain.IsEnabled = true; }
    }
}

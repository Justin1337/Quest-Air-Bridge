using AirBridge.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace AirBridge.App;

public partial class MainWindow
{
    private string _historyHint = "UiHistoryNote";

    // Nur vollständige, aufeinanderfolgende Nullmessungen werten. Die
    // gerundete Anzeige kann auch bei laufendem Verkehr 0,0 anzeigen.
    internal static string HistoryHint(TrafficHistory? history, uint? devices)
    {
        if (devices == 0) return "UiHistoryNoDevice";
        if (history is null) return "UiHistoryNote";
        double quiet = 0;
        var samples = history.Samples;
        for (int i = samples.Length - 1; i >= 0 && devices.HasValue; i--)
        {
            var interval = samples[i];
            if (interval.Missing || interval.Up != 0 || interval.Down != 0) break;
            quiet += interval.Seconds;
            if (quiet >= 6 && i < samples.Length - 1) return "UiHistoryQuiet";
        }
        return Array.Exists(samples, p => p.Missing) ? "UiHistoryGap" : "UiHistoryNote";
    }

    private void History_Click(object sender, RoutedEventArgs e)
    {
        if (!ActiveSession || MenuOverlay.Visibility != Visibility.Visible) return;
        HidePassword();
        HideQr();
        MenuDetails.Visibility = Visibility.Collapsed;
        HistoryPanel.Visibility = Visibility.Visible;
        RefreshHistory();
        HistoryBackButton.Focus();
    }

    private void HistoryBack_Click(object sender, RoutedEventArgs e)
    {
        HideHistory();
        HistoryButton.Focus();
    }

    private void HideHistory()
    {
        if (HistoryPanel.Visibility != Visibility.Visible) return;
        HistoryPanel.Visibility = Visibility.Collapsed;
        MenuDetails.Visibility = Visibility.Visible;
        RenderHistory(null, null);
    }

    // Derselbe Takt wie die vorhandene Senderprüfung. Nur bei offenem
    // Verlauf eine Kopie der Messwerte und zwei neue Linien erzeugen.
    private void RefreshHistory()
    {
        if (HistoryPanel.Visibility == Visibility.Visible && ActiveSession)
            RenderHistory(_bridge.ReadHistory(), _lastStatus?.ClientCount);
    }

    internal void RenderHistory(TrafficHistory? history, uint? devices)
    {
        var hint = HistoryHint(history, devices);
        if (_historyHint != hint)
        {
            _historyHint = hint;
            HistoryNote.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, hint);
        }
        DeviceCountText.Text = T("Geräte", "Devices") + "  " + (devices?.ToString() ?? "–");
        // Nur Adapterzähler. Daraus lässt sich keine Verlustquote des Streams ableiten.
        var culture = CultureInfo.GetCultureInfo(_english ? "en-US" : "de-DE");
        var errors = history?.Errors?.ToString("N0", culture) ?? "–";
        var discards = history?.Discards?.ToString("N0", culture) ?? "–";
        PacketCounters.Text = T($"Paketfehler  {errors}     ·     Verworfen  {discards}",
                                $"Packet errors  {errors}     ·     Discarded  {discards}");
        PacketCounters.Foreground = (history?.Errors is > 0 || history?.Discards is > 0)
            ? PacketWarning : Foreground;
        if (history is not { Samples.Length: > 0, Seconds: > 0 })
        {
            HistoryUp.Text = HistoryDown.Text = "–";
            AverageUp.Text = AverageDown.Text = HistoryScale.Text = HistoryDuration.Text = "";
            UpCurve.Data = DownCurve.Data = MissingBands.Data = null;
            HistoryWaiting.Visibility = Visibility.Visible;
            return;
        }

        string Rate(double value) => value.ToString("F1", culture) + " Mbit/s";
        var latest = history.Samples[^1];
        HistoryWaiting.Visibility = Visibility.Collapsed;
        HistoryUp.Text = latest.Missing ? "–" : Rate(latest.Up);
        HistoryDown.Text = latest.Missing ? "–" : Rate(latest.Down);
        bool measured = Array.Exists(history.Samples, p => !p.Missing);
        AverageUp.Text = measured ? "Ø  " + Rate(history.AverageUp) : "";
        AverageDown.Text = measured ? "Ø  " + Rate(history.AverageDown) : "";
        var seconds = history.Seconds.ToString("0.#", culture);
        HistoryDuration.Text = T($"Vor {seconds} s", $"{seconds} s ago");

        var peak = history.Samples.Max(p => p.Missing ? 0 : Math.Max(p.Up, p.Down));
        var ceiling = Math.Max(1, Math.Ceiling(peak / 5) * 5);
        bool gaps = Array.Exists(history.Samples, p => p.Missing);
        HistoryScale.Text = (measured ? $"0 – {ceiling:F0} Mbit/s" : "") +
            (gaps ? (measured ? "    ·    " : "") + T("Gelb = Messlücke", "Yellow = missing data") : "");
        var up = new StreamGeometry();
        var down = new StreamGeometry();
        var bands = gaps ? new StreamGeometry() : null;
        using (var send = up.Open())
        using (var receive = down.Open())
        using (var missing = bands?.Open())
            DrawIntervals(history, ceiling, send, receive, missing);
        up.Freeze();
        down.Freeze();
        bands?.Freeze();
        UpCurve.Data = up;
        DownCurve.Data = down;
        MissingBands.Data = bands;
    }

    private static readonly SolidColorBrush PacketWarning = Brush("#FFB887");

    private static void DrawIntervals(TrafficHistory history, double ceiling,
        StreamGeometryContext send, StreamGeometryContext receive, StreamGeometryContext? missing)
    {
        // Jede Stufe zeigt genau den Mittelwert ihres Intervalls.
        // Unterschiedlich lange Messungen erhalten proportional Platz.
        double elapsed = 0;
        bool start = true;
        foreach (var sample in history.Samples)
        {
            var left = elapsed * 450 / history.Seconds;
            elapsed += sample.Seconds;
            var right = elapsed * 450 / history.Seconds;
            if (sample.Missing)
            {
                // Die nächste Kurve beginnt neu. Auch bei einer einzelnen
                // Lücke führt keine Linie durch den unbekannten Zeitraum.
                missing!.BeginFigure(new(left, 0), true, true);
                missing.LineTo(new(right, 0), false, false);
                missing.LineTo(new(right, 110), false, false);
                missing.LineTo(new(left, 110), false, false);
                start = true;
                continue;
            }
            var yUp = 108 - 106 * sample.Up / ceiling;
            var yDown = 108 - 106 * sample.Down / ceiling;
            if (start)
            {
                send.BeginFigure(new(left, yUp), false, false);
                receive.BeginFigure(new(left, yDown), false, false);
                start = false;
            }
            else
            {
                send.LineTo(new(left, yUp), true, false);
                receive.LineTo(new(left, yDown), true, false);
            }
            send.LineTo(new(right, yUp), true, false);
            receive.LineTo(new(right, yDown), true, false);
        }
    }
}

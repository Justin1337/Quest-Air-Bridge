using AirBridge.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Net.Codecrete.QrCodeGenerator;

namespace AirBridge.App;

public partial class MainWindow
{
    private CancellationTokenSource? _guard;
    private Task _guardTask = Task.CompletedTask;
    private PerformanceGuard.Snapshot? _performance;
    private bool _restoring, _restorePending, _performanceUnavailable, _stopping, _updatingSwitch;
    private bool _hadActiveSession, _confirmingSender;
    // Der Ausgangszustand entspricht dem dynamischen UiPerfHint in XAML.
    private (bool English, bool Resetting, bool Pending, bool Unavailable, bool Running,
        bool Desktop, PerformanceGuard.Snapshot? Snapshot) _shownPerformance;

    // Die Oberfläche kann den Ablauf im Test vollständig ohne Systemänderungen prüfen.
    internal Func<bool, IProgress<PerformanceGuard.Snapshot>, CancellationToken, bool, Task<PerformanceGuard.Result>>
        RunPerformance { get; set; } = static (restore, report, stop, desktop) =>
            Task.Run(() => PerformanceGuard.RunAsync(restore, report, stop, desktop));
    internal Func<bool> HasPerformanceJournal { get; set; } = static () => AirBridge.Core.PerformanceTuning.HasJournal;

    private bool ActiveSession => _lastStatus is { WifiActive: true, CanStop: true, MonitorActive: true } &&
        _shownRadioState == true && !_stopping && !_stopQueued && !_closeRequested &&
        !_suspended && !_checkAfterResume && !_confirmingSender;

    private void UpdateSessionTools()
    {
        if (QrButton is null) return;
        var active = ActiveSession;
        // Die Anzeige sofort sperren. Erst die Vollprüfung entscheidet,
        // ob der laufende Leistungsmodus zurückgenommen werden muss.
        if (active) _hadActiveSession = true;
        else if (_hadActiveSession && !_confirmingSender) EndSessionTools();
        HistoryButton.IsEnabled = active;
        if (!active) HideHistory();
        QrButton.IsEnabled = active && QrButton.Visibility == Visibility.Visible;
        if (!QrButton.IsEnabled) HideQr();
        RenderPerformance();
    }

    private void EndSessionTools()
    {
        DisableSessionViews();
        _hadActiveSession = false;
        DisplayPerformanceSwitch(false);
        if (!_restoring) _guard?.Cancel();
        RenderPerformance();
    }

    // Änderungen der Anzeige dürfen keinen zweiten Wächterauftrag auslösen.
    private void DisplayPerformanceSwitch(bool enabled)
    {
        if (PerformanceSwitch.IsChecked == enabled) return;
        _updatingSwitch = true;
        try { PerformanceSwitch.IsChecked = enabled; }
        finally { _updatingSwitch = false; }
    }

    private bool DesktopSelected => DesktopProfile.IsChecked == true;
    private string ProfileHint => DesktopSelected ? "UiDesktopHint" : "UiPerfHint";

    // Die Auswahl allein startet keinen Wächter und ändert keine Systemeinstellungen.
    private void DesktopProfile_Changed(object sender, RoutedEventArgs e) => RenderPerformance();

    private void Performance_Changed(object sender, RoutedEventArgs e)
    {
        if (_updatingSwitch) return;
        if (!PerformanceSwitch.IsEnabled)
        {
            DisplayPerformanceSwitch(_guard is { IsCancellationRequested: false } && !_restoring);
            return;
        }
        if (PerformanceSwitch.IsChecked != true)
        {
            _guard?.Cancel();
            RenderPerformance();
            return;
        }
        // Nur ein bewusster Klick schaltet ein. Bei offenen Änderungen
        // hat der Rückbau Vorrang vor einer neuen Leistungsanpassung.
        if (_guard is not null) return;
        if (_restorePending) DisplayPerformanceSwitch(false);
        _guardTask = RunGuardAsync(restoreOnly: _restorePending);
    }

    private async Task RunGuardAsync(bool restoreOnly)
    {
        if (_guard is not null) return;
        using var session = new CancellationTokenSource();
        _guard = session;
        _restoring = restoreOnly;
        _performanceUnavailable = false;
        _performance = null;
        RenderPerformance();
        var report = new Progress<PerformanceGuard.Snapshot>(value =>
        {
            if (_guard != session || session.IsCancellationRequested) return;
            _performance = value;
            RenderPerformance();
        });
        var result = PerformanceGuard.Result.Unavailable;
        try { result = await RunPerformance(restoreOnly, report, session.Token, !restoreOnly && DesktopSelected); }
        catch (Exception) { /* Nach dem Ende zählt, ob noch Änderungen offen sind. */ }
        finally
        {
            _restorePending = result == PerformanceGuard.Result.RestorePending ||
                (result != PerformanceGuard.Result.Restored && HasPerformanceJournal());
            _performanceUnavailable = !_restorePending && !session.IsCancellationRequested && !restoreOnly;
            _guard = null;
            _restoring = false;
            _performance = null;
            DisplayPerformanceSwitch(false);
            RenderPerformance();
        }
    }

    private void RenderPerformance()
    {
        bool resetting = _restoring || _guard?.IsCancellationRequested == true;
        PerformanceSwitch.IsEnabled = !resetting && !_suspended && !_checkAfterResume &&
            !_closeRequested && !_stopQueued && !_stopping;
        DesktopProfile.IsEnabled = PerformanceSwitch.IsEnabled && _guard is null && !_restorePending;
        var state = (_english, resetting, _restorePending, _performanceUnavailable, _guard is not null, DesktopSelected, _performance);
        if (_shownPerformance != state)
        {
            RecoveryWarning.Visibility = _restorePending && !resetting ? Visibility.Visible : Visibility.Collapsed;
            // Ein Sprachwechsel aktualisiert die dynamische Ressource von selbst.
            if (_shownPerformance.Pending != _restorePending || _shownPerformance.Desktop != DesktopSelected)
                PerformanceSwitch.SetResourceReference(ToolTipProperty, _restorePending ? "UiPerfRetry" : ProfileHint);
            PerformanceInfo.Text = PerformanceMessage(resetting);
            _shownPerformance = state;
        }
        // Die WLAN-Aktionen im Kurzmenü können sich unabhängig vom Leistungsmodus ändern.
        UpdateTray();
    }

    private string PerformanceMessage(bool resetting) =>
        resetting ? T("Einstellungen werden wiederhergestellt …", "Restoring settings …")
            : _restorePending ? (string)FindResource("UiPerfRetry")
            : _performanceUnavailable ? T("Leistungsmodus nicht aktiv. Du kannst ihn erneut einschalten.",
                                           "Performance mode is off. You can try switching it on again.")
            : _performance is { } p
                ? (DesktopSelected
                    ? T($"Desktop · Priorität erhöht: {p.Boosted} · ", $"Desktop · raised: {p.Boosted} · ")
                    : T($"Priorität erhöht: {p.Boosted} · gesenkt: {p.Lowered} · ", $"Raised: {p.Boosted} · lowered: {p.Lowered} · ")) +
                  (p.Ultimate ? T("Ultimative Leistung", "Ultimate Performance") : PlanMessage(p.Reason)) +
                  (p.Limited ? T(" · teilweise eingeschränkt", " · partially limited") : "")
            : _guard is not null ? T("Leistungsmodus startet …", "Starting performance mode …")
            : (string)FindResource(ProfileHint);

    private string PlanMessage(PowerPlanReason reason) => reason switch
    {
        PowerPlanReason.NoAcConfirmed => T("Netzstrom nicht bestätigt", "AC power not confirmed"),
        PowerPlanReason.NoEligiblePlan => T("Kein passender Energieplan", "No suitable power plan"),
        PowerPlanReason.ChangedExternally => T("Energieplan extern geändert", "Power plan changed externally"),
        PowerPlanReason.Failed => T("Fehler beim Energieplan", "Power plan error"),
        _ => T("Energieplan unverändert", "Power plan unchanged")
    };

    // Beim Schließen hat der unabhängige Wächter kurz Zeit für seine
    // Rückmeldung. Auch nach Ablauf des Zeitlimits darf er weiterarbeiten.
    internal static async Task<bool> WaitForRecoveryAsync(Task guard, TimeSpan budget)
    {
        try { await guard.WaitAsync(budget); return true; }
        catch (TimeoutException) { return false; }
    }

    private void DisableSessionViews()
    {
        HistoryButton.IsEnabled = false;
        HideHistory();
        QrButton.IsEnabled = false;
        HideQr();
    }

    private void HideQr()
    {
        if (QrPanel.Visibility != Visibility.Visible && QrImage.Source is null) return;
        _displayTimeout.Stop();
        bool hadFocus = QrPanel.IsKeyboardFocusWithin;
        QrImage.Source = null;
        QrPanel.Visibility = Visibility.Collapsed;
        if (HistoryPanel.Visibility != Visibility.Visible) MenuDetails.Visibility = Visibility.Visible;
        if (hadFocus && IsActive) (QrButton.IsEnabled ? QrButton : MenuCloseButton).Focus();
    }

    private void QrBack_Click(object sender, RoutedEventArgs e) => CloseQrView();

    private void CloseQrView()
    {
        HideQr();
        if (IsActive && QrButton.IsEnabled) QrButton.Focus();
    }

    private void Qr_Click(object sender, RoutedEventArgs e)
    {
        if (!ActiveSession || !QrButton.IsEnabled || MenuOverlay.Visibility != Visibility.Visible ||
            MenuDetails.Visibility != Visibility.Visible || QrPanel.Visibility == Visibility.Visible) return;
        HidePassword();
        try
        {
            // Der QR-Code bleibt im RAM. Keine Datei, Zwischenablage oder Webanfrage.
            QrImage.Source = WifiBitmap(SsidBox.Text.Trim(), PasswordBox.Password);
            MenuDetails.Visibility = Visibility.Collapsed;
            QrPanel.Visibility = Visibility.Visible;
            FitQr(VisualTreeHelper.GetDpi(QrImage).DpiScaleX);
            QrBackButton.Focus();
            RestartDisplayTimeout();
        }
        catch (Exception)
        {
            HideQr();
            MessageBox.Show(this, T("QR-Code nicht verfügbar. Gib das Passwort manuell ein.",
                "QR code unavailable. Enter the password manually."), "Quest Air Bridge");
        }
    }

    private const int QrSourceScale = 3;

    private void QrLayoutChanged(object sender, SizeChangedEventArgs e) =>
        FitQr(VisualTreeHelper.GetDpi(this).DpiScaleX);

    // Jede QR-Zelle soll gleich viele Bildschirm-Pixel belegen. Die Viewbox
    // verkleinert das Menü auf kleinen Monitoren zusätzlich zur DPI-Skalierung.
    internal void FitQr(double dpiScale)
    {
        if (QrImage.Source is not BitmapSource image || QrPanel.Visibility != Visibility.Visible) return;
        var area = new Rect(0, 0, QrImage.Width, QrImage.Height);
        double pixels = QrFrame.TransformToAncestor((Visual)Content).TransformBounds(area).Width * dpiScale;
        int modules = image.PixelWidth / QrSourceScale;
        if (pixels < modules) return;
        // Nur die Zeichnung skalieren. Kein neues Bild und kein zweiter Layoutdurchlauf.
        QrScale.ScaleX = QrScale.ScaleY = Math.Floor(pixels / modules) * modules / pixels;
    }

    private static BitmapSource WifiBitmap(string ssid, string password)
    {
        static string Escape(string value) => value.Replace(@"\", @"\\").Replace(";", @"\;")
            .Replace(",", @"\,").Replace(":", @"\:").Replace("\"", "\\\"");
        // Sonst wählen manche Scanner für Umlaute die falsche Codepage.
        // Für reine ASCII-Namen ist kein zusätzlicher Zeichensatz nötig.
        var eci = System.Text.Ascii.IsValid(ssid) ? ECI.Automatic : ECI.UTF8;
        var code = QrCode.EncodeTextAdvanced($"WIFI:T:WPA;S:{Escape(ssid)};P:{Escape(password)};;",
            QrCode.Ecc.Medium, eci: eci);
        const int border = 4;
        const int scale = QrSourceScale;
        int size = (code.Size + 2 * border) * scale;
        var pixels = new byte[size * size];
        Array.Fill(pixels, (byte)255);
        try
        {
            for (int y = 0; y < code.Size; y++)
            for (int x = 0; x < code.Size; x++)
            {
                if (!code.GetModule(x, y)) continue;
                int index = ((y + border) * size + x + border) * scale;
                for (int i = 0; i < scale; i++) Array.Clear(pixels, index + i * size, scale);
            }
            var image = BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size);
            image.Freeze();
            return image;
        }
        finally { Array.Clear(pixels); }
    }
}

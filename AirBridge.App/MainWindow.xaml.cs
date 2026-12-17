using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AirBridge.Core;
using Windows.System;

namespace AirBridge.App;

public partial class MainWindow : Window
{
    private const string PasswordAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
    private readonly IBridgeSession _bridge;
    private CancellationTokenSource? _startCancellation;
    private readonly DispatcherTimer _pendingTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private long _nextInternetCheck;
    private string? _trafficText;
    private bool _windowReady, _trafficPending;
    private BridgeStatus? _lastStatus;
    private bool _busy;
    private bool _checkingConnection;
    private bool _stopQueued;
    private bool _checkingSender;
    private bool? _shownRadioState;
    private bool _closing;
    private bool _closeRequested;
    private bool _closeStopIssued;
    private bool _allowClose;
    private string? _lastAnnouncedStatus;

    private const uint MonitorDefaultToNearest = 2;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    public MainWindow() : this(HotspotMode.UsesSavedProfile, null) { }

    internal MainWindow(bool useSavedProfile, bool? english, IBridgeSession? session = null,
        TimeSpan? displayLimit = null)
    {
        _bridge = session ?? new BridgeController();
        InitializeComponent();
        if (Icon is System.Windows.Media.Imaging.BitmapFrame { Decoder: { } decoder })
            Icon = decoder.Frames.MaxBy(frame => frame.PixelWidth);
        InitializeLanguage(english);
        _pendingTimer.Tick += PendingTimer_Tick;
        if (useSavedProfile)
        {
            QrButton.Visibility = Visibility.Collapsed;
            NetworkHeading.SetResourceReference(TextBlock.TextProperty, "UiCompat");
            SsidBox.Clear();
            LegacyPanel.Visibility = Visibility.Visible;
            CredentialsPanel.Visibility = Visibility.Collapsed;
        }
        else PasswordBox.Password = GeneratePassword();
        InitializePrivacy(displayLimit ?? TimeSpan.FromMinutes(1));
        DpiChanged += (_, e) => FitQr(e.NewDpi.DpiScaleX);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) _quick?.Hide();
            RefreshDeferredTraffic();
        };
        UpdateControls();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => MinimizeToTray();

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuButton_Click(object sender, RoutedEventArgs e) =>
        SetMenuOpen(MenuOverlay.Visibility != Visibility.Visible);

    private void MenuClose_Click(object sender, RoutedEventArgs e) => SetMenuOpen(false);

    private void MenuOverlay_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Den Klick abfangen, bevor die verdeckten Schaltflächen erreichbar sind.
        if (DismissBackdrop(e.OriginalSource)) e.Handled = true;
    }

    internal bool DismissBackdrop(object? target)
    {
        if (MenuOverlay.Visibility != Visibility.Visible || !ReferenceEquals(target, MenuOverlay)) return false;
        SetMenuOpen(false);
        return true;
    }

    private void SetMenuOpen(bool open)
    {
        HideHistory();
        HideSensitiveViews();
        // Die Titelleiste bleibt erreichbar. Tab und Pfeiltasten dürfen nicht
        // auf verdeckte Eingaben oder Start und Stopp hinter dem Menü springen.
        var navigation = open ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue;
        foreach (var panel in new FrameworkElement[] { MainContent, ActionFooter })
        {
            KeyboardNavigation.SetTabNavigation(panel, navigation);
            KeyboardNavigation.SetControlTabNavigation(panel, navigation);
            KeyboardNavigation.SetDirectionalNavigation(panel, navigation);
        }
        MenuOverlay.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        (open ? MenuCloseButton : MenuButton).Focus();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) e.Handled = DismissOverlayOrPassword();
    }

    internal bool DismissOverlayOrPassword()
    {
        if (MenuOverlay.Visibility != Visibility.Visible)
        {
            if (VisiblePasswordBox.Visibility != Visibility.Visible) return false;
            HidePassword();
            RevealBox.Focus();
            return true;
        }
        if (HistoryPanel.Visibility == Visibility.Visible)
        {
            HideHistory();
            HistoryButton.Focus();
        }
        else if (QrPanel.Visibility == Visibility.Visible) CloseQrView();
        else SetMenuOpen(false);
        return true;
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        // Das eigene X und Alt+F4 durchlaufen dieselbe Abschlussprüfung.
        if (MaximizeButton is null) return;
        if (WindowState == WindowState.Minimized)
        {
            HideSensitiveViews();
            if (_tray?.Available == true && IsVisible) MinimizeToTray();
        }
        else
        {
            _previousState = WindowState;
            if (IsVisible) _quick?.Hide();
            RefreshDeferredTraffic();
        }
        var maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "❐" : "□";
        AutomationProperties.SetName(MaximizeButton,
            maximized ? T("Fenster wiederherstellen", "Restore window") : T("Fenster maximieren", "Maximize window"));
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        // Die Arbeitsfläche des Monitors unter dem Mauszeiger ermitteln.
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        _windowReady = true;
        WatchPowerMessages(handle);
        var monitor = GetCursorPos(out var cursor)
            ? MonitorFromPoint(cursor, MonitorDefaultToNearest)
            : MonitorFromWindow(handle, MonitorDefaultToNearest);
        CenterWindow(handle, monitor);
    }

    private void CenterWindow(IntPtr handle, IntPtr monitor)
    {
        if (monitor == IntPtr.Zero) return;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return;

        var area = info.WorkArea;
        var availablePixelsWidth = area.Right - area.Left;
        var availablePixelsHeight = area.Bottom - area.Top;
        if (availablePixelsWidth <= 0 || availablePixelsHeight <= 0) return;

        // Die Skalierung erst auf dem Zielmonitor auslesen, bevor das Fenster sichtbar wird.
        if (!SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0,
                SwpNoSize | SwpNoZOrder | SwpNoActivate)) return;
        var dpi = GetDpiForWindow(handle);
        var scale = dpi is >= 96 and <= 768 ? dpi / 96.0 : 1.0;
        var availableWidth = availablePixelsWidth / scale;
        var availableHeight = availablePixelsHeight / scale;
        MinWidth = Math.Min(MinWidth, availableWidth);
        MinHeight = Math.Min(MinHeight, availableHeight);
        Width = Math.Min(Width, availableWidth);
        Height = Math.Min(Height, availableHeight);

        if (availableWidth < 260)
        {
            ActionFooter.Padding = new Thickness(8, 10, 8, 12);
            StartButton.Padding = new Thickness(10, 10, 10, 10);
            StopButton.Padding = new Thickness(10, 10, 10, 10);
        }
        else if (availableWidth < 360)
        {
            ActionFooter.Padding = new Thickness(16, 10, 16, 12);
        }

        var widthPixels = Math.Clamp((int)Math.Round(Width * scale), 1, availablePixelsWidth);
        var heightPixels = Math.Clamp((int)Math.Round(Height * scale), 1, availablePixelsHeight);
        var left = area.Left + (availablePixelsWidth - widthPixels) / 2;
        var top = area.Top + (availablePixelsHeight - heightPixels) / 2;
        _ = SetWindowPos(handle, IntPtr.Zero, left, top, widthPixels, heightPixels,
            SwpNoZOrder | SwpNoActivate);
    }

    private async void LocationSettings_Click(object sender, RoutedEventArgs e) =>
        await OpenSettingsAsync("ms-settings:privacy-location");

    private async void HotspotSettings_Click(object sender, RoutedEventArgs e) =>
        await OpenSettingsAsync("ms-settings:network-mobilehotspot");

    private async void OptionalUpdates_Click(object sender, RoutedEventArgs e) =>
        await OpenSettingsAsync("ms-settings:windowsupdate-optionalupdates");

    private async Task OpenSettingsAsync(string uri)
    {
        // Nur dieser Nutzerklick öffnet die feste Hilfeadresse oder Windows-Seite.
        try
        {
            if (!await Launcher.LaunchUriAsync(new Uri(uri)))
                throw new InvalidOperationException(T("Der Link konnte nicht geöffnet werden.", "Could not open the link."));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, T("Link öffnen", "Open link"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Das Öffnen prüft nur den Zustand. Ein Start erfordert einen Klick.
    private bool _initialized;

    private async void Window_Loaded(object sender, RoutedEventArgs e) => await InitializeSessionAsync();

    internal async Task InitializeSessionAsync()
    {
        // Beim ersten Anzeigen nach einem minimierten Autostart kein zweiter Gerätetest.
        if (_initialized) return;
        _initialized = true;
        if (HasPerformanceJournal())
        {
            int cycle = _wakeCycle;
            _guardTask = RunGuardAsync(restoreOnly: true);
            await _guardTask;
            // Nach Standby übernimmt bereits die Prüfung beim Aufwachen.
            if (cycle != _wakeCycle || _closeRequested || _allowClose) return;
        }
        await RunAsync(_bridge.DiagnoseAsync, T("Geräte werden geprüft …", "Checking devices …"));
    }

    private async void Diagnose_Click(object sender, RoutedEventArgs e)
    {
        if (_closeRequested || _busy) return;
        await RunAsync(() => ActiveSession ? CheckSessionAsync(monitor: false) : _bridge.DiagnoseAsync(),
            T("Geräte werden geprüft …", "Checking devices …"));
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _closeRequested || _startCancellation is not null || !StartButton.IsEnabled) return;
        var ssid = HotspotMode.UsesSavedProfile ? SsidBox.Text : SsidBox.Text.Trim();
        var passphrase = HotspotMode.UsesSavedProfile ? "" : CurrentPassword();

        if (string.IsNullOrWhiteSpace(ssid) || Encoding.UTF8.GetByteCount(ssid) > 32)
        {
            ShowInputError("UiInvalidName");
            return;
        }

        if (!HotspotMode.UsesSavedProfile && (passphrase.Length is < 8 or > 63 || passphrase.Any(character => character is < ' ' or > '~')))
        {
            ShowInputError("UiInvalidPassword");
            return;
        }

        HidePassword();
        if (SsidBox.Text != ssid) SsidBox.Text = ssid;
        using var cancel = new CancellationTokenSource();
        _startCancellation = cancel;
        try
        {
            await RunAsync(() => _bridge.StartAsync(ssid, passphrase, cancel.Token),
                T("Air Bridge wird gestartet …", "Starting Air Bridge …"));
        }
        finally
        {
            _startCancellation = null;
            // Bei einem fehlgeschlagenen oder abgebrochenen Start darf ein
            // vorher aktivierter Leistungsmodus nicht unbegrenzt weiterlaufen.
            if (!ActiveSession) EndSessionTools();
            if (!_allowClose) UpdateControls();
        }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (_stopping || _closeRequested || _stopQueued || !StopButton.IsEnabled) return;
        _stopping = true;
        SetWifiIndicator(false);
        EndSessionTools();
        HidePassword();
        _trafficText = null;
        TrafficPanel.Visibility = Visibility.Collapsed;
        if (_checkingConnection || _startCancellation is not null)
        {
            _stopQueued = true;
            _startCancellation?.Cancel();
            _bridge.CancelActiveCheck();
            StopButton.IsEnabled = false;
            ShowRequestedStop();
            return;
        }
        await StopSessionAsync();
    }

    private void ShowRequestedStop()
    {
        StateText.Text = T("Stopp vorgemerkt", "Stop requested");
        DetailText.Text = T("Der laufende Vorgang wird abgebrochen.", "Cancelling the current operation.");
        StatusDot.Fill = Brush("#E5BD79");
        AnnounceStatus();
    }

    private async Task StopSessionAsync()
    {
        try { await RunAsync(_bridge.StopAsync, T("Air Bridge wird gestoppt …", "Stopping Air Bridge …")); }
        finally { _stopping = false; UpdateControls(); }
    }

    private async Task RunAsync(Func<Task<BridgeStatus>> operation, string progress, bool announceProgress = true)
    {
        if (_busy || _suspended)
        {
            return;
        }

        // Auch beim Start und während einer manuellen Prüfung bleibt Stopp erreichbar.
        int cycle = _wakeCycle;
        _inputError = null;
        _busy = true;
        _checkingConnection = !_stopping && !_closeRequested &&
            _startCancellation is null && _lastStatus?.CanStop == true;
        if (announceProgress)
        {
            if (_lastStatus?.WifiActive != true || _closeRequested || _stopQueued) SetWifiIndicator(false);
            LocationHelpText.Visibility = Visibility.Collapsed;
            MissingDriverButton.Visibility = Visibility.Collapsed;
            StateText.Text = progress;
            DetailText.Text = T("Die App prüft den aktuellen Windows-Status.", "Checking the current Windows status.");
            StatusDot.Fill = Brush("#E5BD79");
            AnnounceStatus();
        }
        UpdateControls();

        try
        {
            var result = await operation();
            if (cycle != _wakeCycle) return;
            if (_lastStatus?.CanStop == true && !result.CanStop) HidePassword();
            Render(result);
        }
        catch (Exception) when (cycle != _wakeCycle) { }
        catch (Exception error)
        {
            // Fehler bleiben sichtbar. Ein fehlgeschlagener Windows-Aufruf wird
            // nicht als erfolgreiche Verbindung oder als Grund für einen Retry gewertet.
            EndSessionTools();
            InvalidateRadio(afterSleep: false);
            StateText.Text = T("Vorgang fehlgeschlagen", "Operation failed");
            DetailText.Text = error.Message;
            StatusDot.Fill = Brush("#FF8589");
            AnnounceStatus();
        }
        finally
        {
            _busy = false;
            _checkingConnection = false;
            bool stopNow = !_suspended && !_checkAfterResume && _stopQueued && _lastStatus?.CanStop == true && !_closeRequested &&
                _lastStatus.State is not ("Stop vorgemerkt" or "Stop läuft" or "Stopfehler" or "Stop prüfen");
            _stopQueued = false;
            if (!stopNow) _stopping = false;
            UpdateControls();
            UpdatePendingTimer();
            if (_checkAfterResume) await CheckAfterResumeAsync();
            else if (stopNow) await StopSessionAsync();
            else if (_closeRequested && !_suspended) await ContinueCloseAsync();
        }
    }

    private static bool IsPendingState(string? state) =>
        state is "Start läuft" or "Start unbestätigt" or "Stop läuft" or "Stop vorgemerkt" or "Stop erforderlich";

    private static bool NeedsManualHotspotCheck(string? state) =>
        state is "Fremde Sitzung" or "Hotspot unklar" or "Start abgelehnt" or "Startzustand unklar" or "Konflikt";

    private void UpdatePendingTimer()
    {
        if (_suspended || _checkAfterResume) { _pendingTimer.Stop(); return; }
        // Ein Windows-Timeout beendet den Start/Stop nicht. Solange ein
        // Ergebnis aussteht, wird nur lesend nach dem echten Zustand gefragt.
        if (_lastStatus?.MonitorActive == true)
        {
            _nextInternetCheck = Environment.TickCount64 + (_lastStatus.WifiActive ? 20_000 : 5_000);
            _pendingTimer.Interval = TimeSpan.FromSeconds(2);
            _pendingTimer.Start();
        }
        else if (IsPendingState(_lastStatus?.State) || _lastStatus?.PendingShutdown == true)
        {
            _pendingTimer.Interval = TimeSpan.FromSeconds(3);
            _pendingTimer.Start();
        }
        else _pendingTimer.Stop();
    }

    private void RefreshDeferredTraffic()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        if (_trafficPending) UpdateTrafficDisplay(readLatest: true);
        else CheckTrafficAge();
    }

    // Der vorhandene Takt läuft auch bei ausstehender Windows-Antwort.
    // Nur die Messanzeige zurücksetzen. Aus einer Pause folgt kein Senderverlust.
    private void CheckTrafficAge()
    {
        if (!ActiveSession || (_windowReady && (!IsVisible || WindowState == WindowState.Minimized))) return;
        bool chart = HistoryPanel.Visibility == Visibility.Visible && HistoryWaiting.Visibility != Visibility.Visible;
        if ((_trafficText is not null || chart) && _bridge.TrafficExpired) UpdateTrafficDisplay(readLatest: true);
    }

    private void UpdateTrafficDisplay(bool readLatest = false)
    {
        // Die Senderprüfung sammelt den Verlauf weiter. Im Infobereich
        // entfallen Formatierung und WPF-Layout bis zum nächsten Anzeigen.
        if (_windowReady && (!IsVisible || WindowState == WindowState.Minimized))
        {
            _trafficPending = true;
            return;
        }
        _trafficPending = false;
        var active = ActiveSession;
        TrafficPanel.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (!active) return;
        if (readLatest) _trafficText = _bridge.ReadTraffic();
        else if (_trafficText is not null && _bridge.TrafficExpired) _trafficText = null;
        RefreshHistory();
        var value = _trafficText;
        TrafficText.Text = string.IsNullOrWhiteSpace(value)
            ? (TryFindResource("UiTrafficPending") as string ?? "–")
            : _english ? value.Replace(',', '.') : value.Replace('.', ',');
    }

    private async void PendingTimer_Tick(object? sender, EventArgs e) => await PollAsync();

    internal Task PollAsync() => PollAsync(Environment.TickCount64);

    internal async Task PollAsync(long now)
    {
        if (_allowClose || _suspended || _checkAfterResume) return;
        if (_busy || _checkingSender)
        {
            CheckTrafficAge();
            return;
        }
        if (_lastStatus is { MonitorActive: true } previous)
        {
            if (_closeRequested || _stopQueued || _stopping) return;
            if (now < _nextInternetCheck)
            {
                if (!previous.WifiActive) return;
                int cycle = _wakeCycle;
                _checkingSender = true;
                bool? transmitting;
                try { transmitting = await _bridge.HasActiveSenderAsync(); }
                finally { _checkingSender = false; }
                // Stopp oder Standby können die laufende Abfrage überholt haben.
                if (cycle != _wakeCycle || _busy || _allowClose || _closeRequested || _stopping || _stopQueued ||
                    !ReferenceEquals(previous, _lastStatus)) return;
                if (transmitting is null)
                {
                    CheckTrafficAge();
                    return;
                }
                if (transmitting.Value)
                {
                    UpdateTrafficDisplay(readLatest: true);
                    return;
                }
                await RunAsync(() => ConfirmSenderAsync(null, monitor: true), string.Empty, announceProgress: false);
                return;
            }
            await RunAsync(() => CheckSessionAsync(monitor: true), string.Empty, announceProgress: false);
            return;
        }
        await RunAsync(_bridge.DiagnoseAsync, string.Empty, announceProgress: false);

        // Einen vor Ablauf des Startvorgangs angeforderten Stopp nachholen.
        if (!_busy && !_allowClose && !_closeRequested && !_stopping && _lastStatus?.State == "Stop erforderlich")
            await RunAsync(_bridge.StopAsync, T("Vorgemerkter Stopp wird ausgeführt …", "Stopping Air Bridge as requested …"));
    }

    private async Task<BridgeStatus> CheckSessionAsync(bool monitor)
    {
        int cycle = _wakeCycle;
        var result = monitor ? await _bridge.CheckActiveSessionAsync() : await _bridge.DiagnoseAsync();
        // Nur beim ersten Aussetzer einer zuvor bestätigten Sitzung. Der
        // Schnelltest hat seine Gegenprüfung bereits in ConfirmSenderAsync.
        if (cycle != _wakeCycle || !ActiveSession ||
            result is not { State: "Sender geändert", CanStop: true, MonitorActive: true, WifiActive: false })
            return result;
        return await ConfirmSenderAsync(result, monitor);
    }

    private async Task<BridgeStatus> ConfirmSenderAsync(BridgeStatus? failedCheck, bool monitor)
    {
        _confirmingSender = true;
        try
        {
            InvalidateRadio(afterSleep: false);
            return failedCheck == null
                ? await _bridge.CheckActiveSessionAsync()
                : await _bridge.RecheckSenderAsync(monitor) ?? failedCheck;
        }
        finally { _confirmingSender = false; }
    }

    private void SetWifiIndicator(bool active)
    {
        if (!active && QrButton is not null) DisableSessionViews();
        if (_shownRadioState == active) return;
        _shownRadioState = active;
        WifiWaves.Stroke = Brush(active ? "#59E6C6" : "#FF737D");
        AutomationProperties.SetName(WifiWaves, active
            ? T("Air-Bridge-WLAN aktiv", "Air Bridge Wi-Fi active")
            : T("Air-Bridge-WLAN nicht bestätigt", "Air Bridge Wi-Fi unconfirmed"));
    }

    internal void Render(BridgeStatus status)
    {
        _lastStatus = status;
        _trafficText = status.MonitorActive && status.WifiActive ? status.TrafficText : null;
        DisplayStatus(status);
    }

    // Beim Übersetzen ist die letzte Schnellmessung oft neuer als der Status.
    private void DisplayStatus(BridgeStatus status, bool translating = false)
    {
        // Die Sitzungswerkzeuge aktualisieren auch das Kurzmenü. Text und
        // Funkanzeige müssen dafür schon zur selben Messung gehören.
        bool showStop = _stopQueued && (translating || status.WifiActive);
        if (!showStop) StateText.Text = Translate(status.State);
        SetWifiIndicator(status.WifiActive && !_stopping && !_stopQueued && !_closeRequested);
        UpdateSessionTools();
        UpdateTrafficDisplay();
        LocationHelpText.Visibility = status.State == "Berechtigung fehlt" ? Visibility.Visible : Visibility.Collapsed;
        MissingDriverButton.Visibility = status.State == "Treiber fehlt" ? Visibility.Visible : Visibility.Collapsed;
        AdapterText.Text = status.Adapter == "Nicht gefunden" ? Translate(status.Adapter) : Display(status.Adapter);
        DeviceText.Text = Display(status.DeviceId);
        InterfaceText.Text = Display(status.InterfaceId);
        DriverText.Text = Translate(status.Driver);
        UpdateDriverControls();
        WindowsText.Text = Display(status.OsBuild);
        InternetText.Text = Translate(status.Internet);
        if (showStop)
        {
            ShowRequestedStop();
            return;
        }
        DetailText.Text = Translate(status.Detail);
        // CanStop=true kann auch einen noch laufenden Start bedeuten. Grün
        // zeigen wir erst bei bestätigtem eigenem Hotspot oder Startbereitschaft.
        var unresolved = IsPendingState(status.State) || NeedsManualHotspotCheck(status.State) ||
            status.State is "Stop prüfen" or "Stopfehler" or "Zustand prüfen" or "Diagnosefehler"
                or "Verbindung beendet" or "Adapter geändert" or "Internet geändert" or "Sender geändert"
                or "Internet prüfen";
        StatusDot.Fill = unresolved ? Brush("#E5BD79")
            : status.CanStop ? Brush("#24D3B0")
            : status.CanStart ? Brush("#8EE2C9") : Brush("#E5BD79");
        AnnounceStatus();
    }

    private void UpdateControls()
    {
        UpdateDriverControls();
        var ownedSession = _lastStatus?.CanStop == true;
        StartButton.IsEnabled = !_suspended && !_checkAfterResume && !_busy && !_closeRequested && _lastStatus?.CanStart == true;
        StopButton.IsEnabled = !_suspended && !_checkAfterResume && !_closeRequested && !_stopping && !_stopQueued &&
            ((_busy && _startCancellation is { IsCancellationRequested: false }) ||
             (ownedSession && (!_busy || _checkingConnection) &&
              _lastStatus?.State is not ("Stop läuft" or "Stop vorgemerkt")));
        GermanOption.IsEnabled = EnglishOption.IsEnabled = !_busy || _checkingConnection;
        HotspotSettings.IsEnabled = !_busy && !ownedSession;
        DiagnoseButton.IsEnabled = !_suspended && !_checkAfterResume && !_busy && !_closeRequested;
        // Während der Sitzung bleiben Name und eingeblendetes Passwort gut
        // lesbar und markierbar. Der sendende Hotspot legt die Werte fest.
        SsidBox.IsReadOnly = _busy || ownedSession;
        PasswordBox.IsEnabled = !_busy && !ownedSession;
        VisiblePasswordBox.IsReadOnly = _busy || ownedSession;
        RevealBox.IsEnabled = !_busy || _checkingConnection;
        RegenerateButton.IsEnabled = !_busy && !ownedSession;
        CopyPasswordButton.IsEnabled = !_busy || _checkingConnection;
        UpdateSessionTools();
    }

    private static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "–" : value;

    private static SolidColorBrush Brush(string color) =>
        new((Color)ColorConverter.ConvertFromString(color)!);

    private void AnnounceStatus()
    {
        UpdateTray();
        var message = $"{StateText.Text}. {DetailText.Text}";
        if (message == _lastAnnouncedStatus) return;
        _lastAnnouncedStatus = message;
        AutomationProperties.SetName(FooterStatusText, message);
        UIElementAutomationPeer.CreatePeerForElement(FooterStatusText)?
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private string? _inputError;

    private void ShowInputError(string key)
    {
        _inputError = key;
        LocationHelpText.Visibility = Visibility.Collapsed;
        StateText.Text = T("Eingabe prüfen", "Check your input");
        DetailText.Text = (string)FindResource(key);
        StatusDot.Fill = Brush("#FF8589");
        AnnounceStatus();
    }

    private static string GeneratePassword()
    {
        var characters = new char[20];
        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = PasswordAlphabet[RandomNumberGenerator.GetInt32(PasswordAlphabet.Length)];
        }

        return new string(characters);
    }

    private string CurrentPassword() =>
        RevealBox.IsChecked == true ? VisiblePasswordBox.Text : PasswordBox.Password;

    private void Regenerate_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _lastStatus?.CanStop == true) return;
        HidePassword();
        PasswordBox.Password = GeneratePassword();
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        HidePassword();
        EndSessionTools();
        if (_allowClose) return;

        // Ein laufender Start kann nach einem Timeout noch erfolgreich werden.
        // Das Fenster bleibt deshalb bis zum bestätigten Stop geöffnet.
        if (!_closeRequested && !_busy && !_suspended && !_checkAfterResume && _guardTask.IsCompleted &&
            (IsVisible || !NeedsManualHotspotCheck(_lastStatus?.State)) &&
            _lastStatus?.CanStop != true && !IsPendingState(_lastStatus?.State))
        {
            if (NeedsManualHotspotCheck(_lastStatus?.State))
                e.Cancel = !ConfirmManualHotspotCheck();
            return;
        }
        e.Cancel = true;
        if (!_closeRequested) _closeStopIssued = false;
        _closeRequested = true;
        _startCancellation?.Cancel();
        _bridge.CancelActiveCheck();
        UpdateControls();
        // Close() erst nach Rückkehr aus dem laufenden Closing-Ereignis.
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (!_busy && !_closing) await ContinueCloseAsync();
    }

    private async Task ContinueCloseAsync()
    {
        if (_allowClose || _closing || _busy || !_closeRequested || _suspended || _checkAfterResume) return;
        int cycle = _wakeCycle;
        _closing = true;
        try
        {
            // Beim Schließen nur einmal stoppen, einen noch laufenden Start weiter beobachten.
            if (_lastStatus?.CanStop == true &&
                (_lastStatus.State == "Stop erforderlich" ||
                 (!_closeStopIssued && _lastStatus.State is not ("Stop läuft" or "Stop vorgemerkt" or "Stop prüfen" or "Stopfehler"))))
            {
                _closeStopIssued = true;
                await RunAsync(_bridge.StopAsync, T("Air Bridge wird vor dem Schließen gestoppt …", "Stopping Air Bridge before closing …"));
                if (cycle != _wakeCycle) return;
            }

            if (_lastStatus?.CanStop == true || IsPendingState(_lastStatus?.State))
            {
                if (!IsPendingState(_lastStatus?.State))
                {
                    _closeRequested = false;
                    if (_tray != null && !IsVisible) RestoreWindow();
                    MessageBox.Show(this,
                        T("Windows hat den Stopp noch nicht bestätigt. Bitte Status prüfen und erneut stoppen.",
                          "Windows has not confirmed the stop. Check the status and try stopping again."),
                        T("Air Bridge läuft noch", "Air Bridge is still running"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            if (NeedsManualHotspotCheck(_lastStatus?.State) && !ConfirmManualHotspotCheck())
            {
                _closeRequested = false;
                return;
            }

            // Der unabhängige Wächter kann nach dem Schließen fertig werden.
            // Das Journal bleibt bei ausstehender Rücknahme für den nächsten Start.
            await WaitForRecoveryAsync(_guardTask, TimeSpan.FromSeconds(6));
            if (cycle != _wakeCycle || _suspended || _checkAfterResume || _busy) return;
            _pendingTimer.Stop();
            _allowClose = true;
            Close();
        }
        finally
        {
            _closing = false;
            if (!_allowClose) UpdateControls();
            // Die neue Diagnose kann schon während der Rücknahme fertig geworden sein.
            if (cycle != _wakeCycle && !_suspended && !_busy && !_checkAfterResume && !_allowClose && _closeRequested)
                await ContinueCloseAsync();
        }
    }

    private bool ConfirmManualHotspotCheck()
    {
        // Ein verborgenes Fenster erst nach dem ursprünglichen Closing-Ereignis wieder anzeigen.
        if (_tray != null && !IsVisible) RestoreWindow();
        return MessageBox.Show(this,
            T("Windows könnte den Hotspot nach dem Schließen noch starten. Prüfe den mobilen Hotspot in Windows jetzt und nach kurzer Wartezeit erneut. Fremde und unbestätigte Sitzungen bleiben unangetastet.\n\nTrotzdem schließen?",
              "Windows may still start the hotspot after you close the app. Check Mobile hotspot in Settings now and again shortly. The app leaves other or unconfirmed sessions alone.\n\nClose anyway?"),
            T("Hotspot manuell prüfen", "Check mobile hotspot"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect MonitorArea;
        public NativeRect WorkArea;
        public uint Flags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode,
        ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);
}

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
    private readonly BridgeController _bridge = new();
    private readonly DispatcherTimer _pendingTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private long _nextInternetCheck;
    private string? _trafficText;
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

    internal MainWindow(bool useSavedProfile, bool? english)
    {
        InitializeComponent();
        InitializeLanguage(english);
        _pendingTimer.Tick += PendingTimer_Tick;
        if (useSavedProfile)
        {
            NetworkHeading.SetResourceReference(TextBlock.TextProperty, "UiCompat");
            SsidBox.Clear();
            LegacyPanel.Visibility = Visibility.Visible;
            CredentialsPanel.Visibility = Visibility.Collapsed;
        }
        else PasswordBox.Password = GeneratePassword();
        UpdateControls();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        MenuOverlay.Visibility = MenuOverlay.Visibility == Visibility.Visible
            ? Visibility.Collapsed : Visibility.Visible;
        if (InputManager.Current.MostRecentInputDevice is KeyboardDevice)
        {
            if (MenuOverlay.Visibility == Visibility.Visible) MenuCloseButton.Focus();
            else MenuButton.Focus();
        }
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e)
    {
        MenuOverlay.Visibility = Visibility.Collapsed;
        if (InputManager.Current.MostRecentInputDevice is KeyboardDevice) MenuButton.Focus();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || MenuOverlay.Visibility != Visibility.Visible) return;
        MenuOverlay.Visibility = Visibility.Collapsed;
        MenuButton.Focus();
        e.Handled = true;
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        // Das eigene X und Alt+F4 durchlaufen dieselbe Abschlussprüfung.
        if (MaximizeButton is null) return;
        if (WindowState == WindowState.Minimized) HidePassword();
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
        var monitor = GetCursorPos(out var cursor)
            ? MonitorFromPoint(cursor, MonitorDefaultToNearest)
            : MonitorFromWindow(handle, MonitorDefaultToNearest);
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

    private async void DriverSource_Click(object sender, RoutedEventArgs e) =>
        await OpenSettingsAsync("https://github.com/AlanBacker/VR-AirBridge-Hotspot/tree/62bb80a814e414c87fa29324850c0d798fc9e0f8/src/VRAirBridge.App/driver");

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
    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await RunAsync(_bridge.DiagnoseAsync, T("Geräte werden geprüft …", "Checking devices …"));
    }

    private async void Diagnose_Click(object sender, RoutedEventArgs e)
    {
        await RunAsync(_bridge.DiagnoseAsync, T("Geräte werden geprüft …", "Checking devices …"));
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        var ssid = HotspotMode.UsesSavedProfile ? SsidBox.Text : SsidBox.Text.Trim();
        var passphrase = HotspotMode.UsesSavedProfile ? "" : CurrentPassword();

        if (string.IsNullOrWhiteSpace(ssid) || Encoding.UTF8.GetByteCount(ssid) > 32)
        {
            ShowInputError(T("Der WLAN-Name muss 1 bis 32 UTF-8-Bytes lang sein.", "The Wi-Fi name must be 1 to 32 UTF-8 bytes long."));
            return;
        }

        if (!HotspotMode.UsesSavedProfile && (passphrase.Length is < 8 or > 63 || passphrase.Any(character => character is < ' ' or > '~')))
        {
            ShowInputError(T("Das WLAN-Passwort braucht 8 bis 63 druckbare ASCII-Zeichen.", "Use 8 to 63 printable ASCII characters for the password."));
            return;
        }

        HidePassword();
        await RunAsync(() => _bridge.StartAsync(ssid, passphrase), T("Air Bridge wird gestartet …", "Starting Air Bridge …"));
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        HidePassword();
        _trafficText = null;
        TrafficPanel.Visibility = Visibility.Collapsed;
        if (_checkingConnection)
        {
            _stopQueued = true;
            StopButton.IsEnabled = false;
            StateText.Text = T("Stopp vorgemerkt", "Stop requested");
            return;
        }
        await RunAsync(_bridge.StopAsync, T("Air Bridge wird gestoppt …", "Stopping Air Bridge …"));
    }

    private async Task RunAsync(Func<Task<BridgeStatus>> operation, string progress, bool announceProgress = true)
    {
        if (_busy)
        {
            return;
        }

        // Nur eine Windows-Operation gleichzeitig. Während der Hintergrundprüfung
        // kann der Benutzer bereits einen Stopp vormerken.
        _busy = true;
        _checkingConnection = !announceProgress && _lastStatus?.MonitorActive == true;
        if (announceProgress)
        {
            if (_lastStatus?.WifiActive != true || _closeRequested || _stopQueued) SetWifiIndicator(false);
            LocationHelpText.Visibility = Visibility.Collapsed;
            StateText.Text = progress;
            DetailText.Text = T("Die App prüft den aktuellen Windows-Status.", "Checking the current Windows status.");
            StatusDot.Fill = Brush("#E5BD79");
            AnnounceStatus();
        }
        UpdateControls();

        try
        {
            var result = await operation();
            if (_lastStatus?.CanStop == true && !result.CanStop) HidePassword();
            _lastStatus = result;
            Render(_lastStatus);
        }
        catch (Exception error)
        {
            // Fehler bleiben sichtbar. Ein fehlgeschlagener Windows-Aufruf wird
            // nicht als erfolgreiche Verbindung oder als Grund für einen Retry gewertet.
            SetWifiIndicator(false);
            StateText.Text = T("Vorgang fehlgeschlagen", "Operation failed");
            DetailText.Text = error.Message;
            StatusDot.Fill = Brush("#FF8589");
            AnnounceStatus();
        }
        finally
        {
            _busy = false;
            _checkingConnection = false;
            UpdateControls();
            UpdatePendingTimer();
            bool stopNow = _stopQueued && _lastStatus?.CanStop == true && !_closeRequested;
            _stopQueued = false;
            if (stopNow) await RunAsync(_bridge.StopAsync, T("Air Bridge wird gestoppt …", "Stopping Air Bridge …"));
            else if (_closeRequested) await ContinueCloseAsync();
        }
    }

    private static bool IsPendingState(string? state) =>
        state is "Start läuft" or "Start unbestätigt" or "Stop läuft" or "Stop vorgemerkt" or "Stop erforderlich";

    private static bool NeedsManualHotspotCheck(string? state) =>
        state is "Fremde Sitzung" or "Hotspot unklar" or "Start abgelehnt" or "Startzustand unklar" or "Konflikt";

    private void UpdatePendingTimer()
    {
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

    private void UpdateTrafficDisplay()
    {
        var active = _lastStatus is { MonitorActive: true, WifiActive: true } && !_stopQueued && !_closeRequested;
        TrafficPanel.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (!active) return;
        var value = _trafficText ?? _lastStatus?.TrafficText;
        TrafficText.Text = string.IsNullOrWhiteSpace(value)
            ? (TryFindResource("UiTrafficPending") as string ?? "–") : value;
    }

    private async void PendingTimer_Tick(object? sender, EventArgs e)
    {
        if (_busy || _checkingSender || _allowClose) return;
        if (_lastStatus is { MonitorActive: true } previous)
        {
            if (Environment.TickCount64 < _nextInternetCheck)
            {
                if (!previous.WifiActive) return;
                _checkingSender = true;
                bool transmitting;
                try { transmitting = await _bridge.HasActiveSenderAsync(); }
                finally { _checkingSender = false; }
                // Ein Klick auf Stopp kann die laufende Abfrage überholt haben.
                if (_busy || _allowClose || !ReferenceEquals(previous, _lastStatus)) return;
                if (transmitting)
                {
                    _trafficText = _bridge.ReadTraffic();
                    UpdateTrafficDisplay();
                    return;
                }
                SetWifiIndicator(false);
            }
            await RunAsync(_bridge.CheckActiveSessionAsync, string.Empty, announceProgress: false);
            return;
        }
        await RunAsync(_bridge.DiagnoseAsync, string.Empty, announceProgress: false);

        // Einen vor Ablauf des Startvorgangs angeforderten Stopp nachholen.
        if (!_busy && _lastStatus?.State == "Stop erforderlich")
            await RunAsync(_bridge.StopAsync, T("Vorgemerkter Stopp wird ausgeführt …", "Stopping Air Bridge as requested …"));
    }

    private void SetWifiIndicator(bool active)
    {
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
        SetWifiIndicator(status.WifiActive);
        if (!status.MonitorActive || !status.WifiActive) _trafficText = null;
        else if (!string.IsNullOrWhiteSpace(status.TrafficText)) _trafficText = status.TrafficText;
        UpdateTrafficDisplay();
        StateText.Text = Translate(status.State);
        DetailText.Text = Translate(status.Detail);
        LocationHelpText.Visibility = status.State == "Berechtigung fehlt" ? Visibility.Visible : Visibility.Collapsed;
        AdapterText.Text = status.Adapter == "Nicht gefunden" ? Translate(status.Adapter) : Display(status.Adapter);
        DeviceText.Text = Display(status.DeviceId);
        InterfaceText.Text = Display(status.InterfaceId);
        DriverText.Text = Translate(status.Driver);
        WindowsText.Text = Display(status.OsBuild);
        InternetText.Text = Translate(status.Internet);
        // CanStop=true kann auch einen noch laufenden Start bedeuten. Grün
        // zeigen wir erst bei bestätigtem eigenem Hotspot oder Startbereitschaft.
        var unresolved = IsPendingState(status.State) || NeedsManualHotspotCheck(status.State) ||
            status.State is "Stop prüfen" or "Stopfehler" or "Zustand prüfen" or "Diagnosefehler"
                or "Verbindung beendet" or "Adapter geändert" or "Internet geändert" or "Sender geändert";
        StatusDot.Fill = unresolved ? Brush("#E5BD79")
            : status.CanStop ? Brush("#24D3B0")
            : status.CanStart ? Brush("#8EE2C9") : Brush("#E5BD79");
        AnnounceStatus();
    }

    private void UpdateControls()
    {
        var ownedSession = _lastStatus?.CanStop == true;
        StartButton.IsEnabled = !_busy && _lastStatus?.CanStart == true;
        StopButton.IsEnabled = (!_busy || _checkingConnection) && ownedSession && !_stopQueued;
        GermanOption.IsEnabled = EnglishOption.IsEnabled = !_busy || _checkingConnection;
        HotspotSettings.IsEnabled = !_busy && !ownedSession;
        DiagnoseButton.IsEnabled = !_busy;
        SsidBox.IsEnabled = !_busy && !ownedSession;
        PasswordBox.IsEnabled = !_busy && !ownedSession;
        VisiblePasswordBox.IsEnabled = !_busy && !ownedSession;
        RevealBox.IsEnabled = !_busy || _checkingConnection;
        RegenerateButton.IsEnabled = !_busy && !ownedSession;
        CopyPasswordButton.IsEnabled = !_busy || _checkingConnection;
    }

    private static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "–" : value;

    private static SolidColorBrush Brush(string color) =>
        new((Color)ColorConverter.ConvertFromString(color)!);

    private void AnnounceStatus()
    {
        var message = $"{StateText.Text}. {DetailText.Text}";
        if (message == _lastAnnouncedStatus) return;
        _lastAnnouncedStatus = message;
        AutomationProperties.SetName(FooterStatusText, message);
        UIElementAutomationPeer.CreatePeerForElement(FooterStatusText)?
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void ShowInputError(string message)
    {
        StateText.Text = T("Eingabe prüfen", "Check your input");
        DetailText.Text = message;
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

    // Klartext existiert im Eingabefeld nur während der gewünschten Anzeige.
    private void HidePassword()
    {
        if (VisiblePasswordBox.Visibility == Visibility.Visible)
            PasswordBox.Password = VisiblePasswordBox.Text;
        RevealBox.IsChecked = false;
        VisiblePasswordBox.Clear();
        VisiblePasswordBox.Visibility = Visibility.Collapsed;
        PasswordBox.Visibility = Visibility.Visible;
    }

    private void RevealBox_Click(object sender, RoutedEventArgs e)
    {
        if (RevealBox.IsChecked != true) { HidePassword(); return; }
        VisiblePasswordBox.Text = PasswordBox.Password;
        VisiblePasswordBox.Visibility = Visibility.Visible;
        PasswordBox.Visibility = Visibility.Collapsed;
    }

    private void Regenerate_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _lastStatus?.CanStop == true) return;
        HidePassword();
        PasswordBox.Password = GeneratePassword();
    }
    private async void CopyPassword_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(CurrentPassword());
            CopyPasswordButton.Content = T("Kopiert", "Copied");
            await Task.Delay(TimeSpan.FromSeconds(2));
            CopyPasswordButton.SetResourceReference(ContentControl.ContentProperty, "UiCopy");
        }
        catch (Exception error)
        {
            ShowInputError(T("Kopieren fehlgeschlagen. ", "Copy failed. ") + error.Message);
        }
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;

        // Ein laufender Start kann nach einem Timeout noch erfolgreich werden.
        // Das Fenster bleibt deshalb bis zum bestätigten Stop geöffnet.
        if (!_busy && _lastStatus?.CanStop != true && !IsPendingState(_lastStatus?.State))
        {
            if (NeedsManualHotspotCheck(_lastStatus?.State))
                e.Cancel = !ConfirmManualHotspotCheck();
            return;
        }
        e.Cancel = true;
        if (!_closeRequested) _closeStopIssued = false;
        _closeRequested = true;
        if (!_busy && !_closing) await ContinueCloseAsync();
    }

    private async Task ContinueCloseAsync()
    {
        if (_closing || _busy || !_closeRequested) return;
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
            }

            if (_lastStatus?.CanStop == true || IsPendingState(_lastStatus?.State))
            {
                if (!IsPendingState(_lastStatus?.State))
                {
                    _closeRequested = false;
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

            _pendingTimer.Stop();
            _allowClose = true;
            Close();
        }
        finally { _closing = false; }
    }

    private bool ConfirmManualHotspotCheck() =>
        MessageBox.Show(this,
            T("Windows könnte den Hotspot nach dem Schließen noch starten. Prüfe den mobilen Hotspot in Windows jetzt und nach kurzer Wartezeit erneut. Fremde und unbestätigte Sitzungen bleiben unangetastet.\n\nTrotzdem schließen?",
              "Windows may still start the hotspot after you close the app. Check Mobile hotspot in Settings now and again shortly. The app leaves other or unconfirmed sessions alone.\n\nClose anyway?"),
            T("Hotspot manuell prüfen", "Check mobile hotspot"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;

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

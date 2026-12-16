using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AirBridge.App;

public partial class MainWindow
{
    private TrayIcon? _tray;
    private TrayMenu? _quick;
    private string? _trayStatus;
    private (string State, bool English, uint? Count) _deviceLabelKey;
    private string? _deviceLabel;
    private WindowState _previousState = WindowState.Normal;
    private bool _desktopClosed;

    internal Task StartDesktopAsync(bool hidden)
    {
        // Nur beim minimierten Autostart kurz auf die Taskleiste warten.
        var handle = new WindowInteropHelper(this).EnsureHandle();
        _tray = new TrayIcon(handle, OpenQuickMenu, RestoreWindow, ShowIfNoTray);
        Closed += (_, _) =>
        {
            _desktopClosed = true;
            _tray.Dispose();
            _quick?.Finish();
        };
        UpdateTray();
        if (hidden)
        {
            if (_tray.Available || _tray.Waiting) return InitializeSessionAsync();
            ShowIfNoTray();
        }
        else Show();
        return Task.CompletedTask;
    }

    internal void ShowIfNoTray()
    {
        // Bei dauerhaftem Ausfall erreichbar bleiben, ohne den Fokus vom Spiel zu holen.
        if (IsVisible || _desktopClosed || _closeRequested || _allowClose || Dispatcher.HasShutdownStarted) return;
        _quick?.Hide();
        if (WindowState == WindowState.Minimized) WindowState = _previousState;
        EnsureTitleReachable();
        bool activate = ShowActivated;
        try { ShowActivated = false; Show(); }
        finally { ShowActivated = activate; }
    }

    private void MinimizeToTray()
    {
        if (_closeRequested || _desktopClosed) return;
        HideSensitiveViews();
        if (_tray?.Available == true)
        {
            if (MenuOverlay.Visibility == Visibility.Visible) SetMenuOpen(false);
            Hide();
        }
        else WindowState = WindowState.Minimized;
    }

    internal void RestoreWindow()
    {
        if (_desktopClosed || _allowClose || Dispatcher.HasShutdownStarted) return;
        _quick?.Hide();
        if (WindowState == WindowState.Minimized) WindowState = _previousState;
        EnsureTitleReachable();
        if (!IsVisible) Show();
        Activate();
    }

    // Nach einem Monitorwechsel das Fenster nur versetzen, wenn seine
    // Titelleiste tatsächlich außerhalb der nutzbaren Arbeitsfläche liegt.
    internal void EnsureTitleReachable()
    {
        if (WindowState != WindowState.Normal) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == 0 || !GetWindowRect(handle, out var rect)) return;
        var dpi = GetDpiForWindow(handle);
        double scale = dpi is >= 96 and <= 768 ? dpi / 96d : 1;
        var title = rect;
        title.Bottom = Math.Min(rect.Bottom, rect.Top + (int)Math.Round(40 * scale));
        var monitor = MonitorFromRect(in title, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info)) return;
        var a = info.WorkArea;
        if (!HasReachableTitle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top,
                a.Left, a.Top, a.Right, a.Bottom, scale))
            CenterWindow(handle, monitor);
    }

    internal static bool HasReachableTitle(int x, int y, int width, int height,
        int left, int top, int right, int bottom, double scale)
    {
        if (width <= 0 || height <= 0 || right <= left || bottom <= top || !double.IsFinite(scale) || scale <= 0)
            return false;
        double visibleWidth = Math.Min(right, (long)x + width) - Math.Max(left, x);
        double visibleHeight = Math.Min(bottom, y + Math.Min(height, Math.Round(40 * scale))) - Math.Max(top, y);
        return visibleWidth >= Math.Min(Math.Min(width, (long)right - left), Math.Ceiling(144 * scale)) &&
               visibleHeight >= Math.Min(Math.Min(height, (long)bottom - top), Math.Ceiling(24 * scale));
    }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint handle, out NativeRect rect);
    [DllImport("user32.dll")] private static extern nint MonitorFromRect(in NativeRect rect, uint flags);

    internal bool CanShowQuickMenu => !IsVisible || WindowState == WindowState.Minimized;

    private void OpenQuickMenu(int x, int y)
    {
        if (_desktopClosed || _closeRequested || _allowClose || !IsEnabled) return;
        if (OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) is { } dialog)
        {
            dialog.Activate();
            return;
        }
        if (!CanShowQuickMenu) { RestoreWindow(); return; }
        if (_quick == null)
        {
            _quick = new TrayMenu(new StartupSettings());
            _quick.Requested += RunQuickAction;
        }
        PopulateQuickMenu(_quick);
        _quick.ReadStartup();
        var monitor = MonitorFromPoint(new NativePoint { X = x, Y = y }, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) { RestoreWindow(); return; }

        // Ein Monitor kann links vom Hauptbildschirm liegen und eine eigene DPI haben.
        var handle = new WindowInteropHelper(_quick).EnsureHandle();
        var area = info.WorkArea;
        const uint flags = SwpNoActivate | SwpNoZOrder;
        if (area.Right <= area.Left || area.Bottom <= area.Top ||
            !SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, flags | SwpNoSize))
        {
            RestoreWindow();
            return;
        }
        double scale = Math.Max(1, GetDpiForWindow(handle) / 96d);
        var bounds = FitMenu(x, y, area.Left, area.Top, area.Right, area.Bottom, scale);
        _quick.Width = bounds.Width / scale;
        _quick.Height = bounds.Height / scale;
        if (!SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, flags))
        {
            RestoreWindow();
            return;
        }
        _quick.Show();
        _quick.Activate();
        _quick.RestoreButton.Focus();
    }

    internal static (int X, int Y, int Width, int Height) FitMenu(
        int x, int y, int left, int top, int right, int bottom, double scale)
    {
        var width = Math.Min((int)Math.Round(328 * scale), right - left);
        var height = Math.Min((int)Math.Round(392 * scale), bottom - top);
        int gap = (int)Math.Round(6 * scale);
        bool fitsAbove = y - gap - height >= top;
        bool fitsBelow = y + gap + height <= bottom;
        int offset = !fitsAbove && fitsBelow ? gap : -gap - height;
        return (Math.Clamp(x - width + gap, left, right - width),
                Math.Clamp(y + offset, top, bottom - height), width, height);
    }

    // Nur die bestehende Sitzungsprüfung liefert die Zahl. Keine zusätzliche
    // Funkabfrage und keine neue Zeichenfolge bei unverändertem Status.
    internal string TrayStatusText()
    {
        if (_suspended) return "Standby";
        if (_closeRequested) return T("Wird beendet …", "Exiting …");
        if (_stopQueued) return T("Stopp vorgemerkt", "Stop requested");
        if (_stopping) return T("Air Bridge wird gestoppt …", "Stopping Air Bridge …");
        if (_checkAfterResume) return T("Verbindung nach Standby prüfen …", "Checking connection after sleep …");
        if (_confirmingSender) return T("Sender wird geprüft …", "Checking transmitter …");
        if (!ActiveSession) return StateText.Text;

        var count = _lastStatus?.ClientCount;
        var key = (StateText.Text, _english, count);
        if (_deviceLabel != null && _deviceLabelKey == key) return _deviceLabel;
        var devices = count switch
        {
            null => T("Geräte –", "Devices –"),
            1 => T("1 Gerät", "1 device"),
            _ => $"{count} {T("Geräte", "devices")}"
        };
        _deviceLabelKey = key;
        return _deviceLabel = $"{StateText.Text} · {devices}";
    }

    private void UpdateTray()
    {
        if (_desktopClosed || _tray is null) return;
        var status = TrayStatusText();
        if (_trayStatus != status)
        {
            _trayStatus = status;
            _tray.Update($"Quest Air Bridge · {_trayStatus}");
        }
        if (_quick?.IsVisible == true) PopulateQuickMenu(_quick);
    }

    internal void PopulateQuickMenu(TrayMenu menu) =>
        menu.Refresh(_english, TrayStatusText(), ActiveSession,
            StartButton.IsEnabled, StopButton.IsEnabled, PerformanceSwitch.IsChecked == true,
            PerformanceSwitch.IsEnabled, PerformanceInfo.Text, _restorePending,
            _lastStatus?.CanStop == true || _startCancellation != null || _stopping);

    // Kurzbefehl und Hauptfenster teilen dieselben Zustandsprüfungen und Abbruchpfade.
    internal void RunQuickAction(TrayMenu.Action action)
    {
        if (_closeRequested || _desktopClosed || _allowClose) return;
        switch (action)
        {
            case TrayMenu.Action.Restore:
                RestoreWindow();
                break;
            case TrayMenu.Action.Start when StartButton.IsEnabled:
                Start_Click(StartButton, new RoutedEventArgs());
                if (_inputError != null) RestoreWindow();
                break;
            case TrayMenu.Action.Stop when StopButton.IsEnabled:
                Stop_Click(StopButton, new RoutedEventArgs());
                break;
            case TrayMenu.Action.Performance when PerformanceSwitch.IsEnabled:
                PerformanceSwitch.IsChecked = PerformanceSwitch.IsChecked != true;
                break;
            case TrayMenu.Action.Exit:
                Close();
                break;
        }
    }
}

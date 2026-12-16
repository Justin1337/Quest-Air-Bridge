using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AirBridge.App;

public partial class MainWindow
{
    private int _wakeCycle;
    private bool _suspended, _checkAfterResume;

    private void WatchPowerMessages(IntPtr handle)
    {
        var source = HwndSource.FromHwnd(handle);
        if (source is null) return;
        source.AddHook(PowerMessage);
        Closed += (_, _) =>
        {
            if (!source.IsDisposed) source.RemoveHook(PowerMessage);
        };
    }

    internal IntPtr PowerMessage(IntPtr hwnd, int message, IntPtr kind, IntPtr data, ref bool handled)
    {
        const int WmPowerBroadcast = 0x218, Suspend = 4, ResumeAutomatic = 18;
        if (message != WmPowerBroadcast || _allowClose) return IntPtr.Zero;
        // Windows sendet beim Aufwachen mit Benutzereingabe noch eine zweite
        // Nachricht. Nur die automatische Meldung löst eine Prüfung aus.
        if (kind == Suspend) SuspendSession();
        if (kind == ResumeAutomatic)
        {
            if (!_suspended) SuspendSession();
            int cycle = _wakeCycle;
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (!_allowClose && cycle == _wakeCycle) await ResumeSessionAsync();
            }, DispatcherPriority.Normal);
        }
        return IntPtr.Zero;
    }

    internal void SuspendSession()
    {
        if (_suspended || _allowClose) return;
        _suspended = true;
        _checkAfterResume = false;
        _wakeCycle++;
        _pendingTimer.Stop();
        _bridge.InterruptForSleep();
        _startCancellation?.Cancel();
        _stopQueued = false;
        HidePassword();
        EndSessionTools();
        InvalidateRadio(afterSleep: true);
        UpdateControls();
    }

    internal async Task ResumeSessionAsync()
    {
        if (!_suspended || _allowClose) return;
        _suspended = false;
        // Ein noch offener Windows-Aufruf behält die Sperre. Nur dessen
        // Abschluss darf die einmalige, rein lesende Prüfung nachholen.
        _checkAfterResume = true;
        if (!_busy) await CheckAfterResumeAsync();
        else UpdateTray();
    }

    private Task CheckAfterResumeAsync()
    {
        _checkAfterResume = false;
        return RunAsync(_bridge.DiagnoseAsync, T("Verbindung nach Standby prüfen …", "Checking connection after sleep …"));
    }

    private void InvalidateRadio(bool afterSleep)
    {
        if (_lastStatus is not { } last)
        {
            SetWifiIndicator(false);
            return;
        }

        // Auch den gespeicherten Zustand entwerten. Sonst kann ein Sprachwechsel
        // während des Wartens die vorige grüne Anzeige und den QR-Code zurückholen.
        Render(last with
        {
            State = "Zustand prüfen", Detail = "Der Sender wird erneut geprüft.",
            WifiActive = false, ClientCount = null, TrafficText = null, CanStart = false,
            CanStop = !afterSleep && last.CanStop,
            MonitorActive = !afterSleep && last.MonitorActive
        });
    }
}

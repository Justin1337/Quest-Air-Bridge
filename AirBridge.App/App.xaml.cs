using System.Security.Principal;
using System.Windows;

namespace AirBridge.App;

public partial class App : Application
{
    // Zwei Fenster dürfen dieselbe Windows-Sitzung nicht parallel steuern.
    private Mutex? _instance;
    private EventWaitHandle? _showRequest;
    private RegisteredWaitHandle? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Bei einem bereits erhöhten Setup kann Windows den ursprünglichen
        // Benutzerkontext nicht wiederherstellen. Dann keine Sitzung öffnen.
        if (e.Args is ["--after-setup"])
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            {
                MessageBox.Show("Bitte öffne Quest Air Bridge über das Startmenü.\n" +
                    "Please open Quest Air Bridge from the Start menu.", "Quest Air Bridge");
                Shutdown();
                return;
            }
        }
        // Der Wächter verwendet dieselbe EXE, aber weder Fenster noch WLAN-API.
        if (e.Args is ["--session-guard", var pid, var birth] &&
            int.TryParse(pid, out var owner) && long.TryParse(birth, out var started))
        {
            Shutdown(PerformanceGuard.Watch(owner, started));
            return;
        }
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\QuestAirBridge.Desktop.Show");
        _instance = new Mutex(false, @"Local\QuestAirBridge.Desktop.Running", out var first);
        if (!first)
        {
            // Ein zweiter Start über die Verknüpfung holt das vorhandene Fenster zurück.
            if (e.Args is not (["--autostart"] or ["--autostart-minimized"])) _showRequest.Set();
            Shutdown();
            return;
        }
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        var window = new MainWindow();
        MainWindow = window;
        _listener = ThreadPool.RegisterWaitForSingleObject(_showRequest, (_, _) =>
            Dispatcher.BeginInvoke(window.RestoreWindow), null, Timeout.Infinite, false);
        _ = window.StartDesktopAsync(StartupSettings.StartHidden(e.Args));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listener?.Unregister(null);
        _showRequest?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}

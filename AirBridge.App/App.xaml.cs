using System.Windows;

namespace AirBridge.App;

public partial class App : Application
{
    // Zwei Fenster dürfen dieselbe Windows-Sitzung nicht parallel steuern.
    private Mutex? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        _instance = new Mutex(false, @"Local\QuestAirBridge.Desktop.Running", out var first);
        if (!first)
        {
            MessageBox.Show("Quest Air Bridge läuft bereits.\nQuest Air Bridge is already running.",
                "Quest Air Bridge", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}

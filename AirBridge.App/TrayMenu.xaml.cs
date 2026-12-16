using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AirBridge.App;

internal partial class TrayMenu : Window
{
    internal enum Action { Start, Stop, Restore, Performance, Exit }
    internal event System.Action<Action>? Requested;
    private readonly StartupSettings _startup;
    private bool _english;
    private bool _closing;
    private bool _saveFailed;
    private bool _updating = true;

    internal TrayMenu(StartupSettings startup)
    {
        InitializeComponent();
        _startup = startup;
        SetLanguage(false);
        _updating = false;
        if (HeaderIcon.Source is BitmapFrame { Decoder: { } decoder })
            HeaderIcon.Source = decoder.Frames.MaxBy(frame => frame.PixelWidth);
    }

    private string T(string de, string en) => _english ? en : de;

    private void SetLanguage(bool english)
    {
        _english = english;
        Language = XmlLanguage.GetLanguage(english ? "en-US" : "de-DE");
        Start.Content = T("Air Bridge starten", "Start Air Bridge");
        Stop.Content = T("Air Bridge stoppen", "Stop Air Bridge");
        RestoreButton.Content = T("Fenster wiederherstellen", "Restore window");
        Minimized.Content = T("Minimiert", "Minimized");
        AutomationProperties.SetName(Normal, T("Autostart im Fenster", "Start in a window"));
        AutomationProperties.SetName(Minimized, T("Autostart minimiert", "Start minimized"));
        StartupWarning.Text = T("Autostart nicht lesbar oder von einer anderen Installation belegt.",
            "Startup entry unavailable or owned by another installation.");
        SetStartupHint();
    }

    private void SetStartupHint()
    {
        bool failed = _saveFailed && LaunchAtLogin.IsEnabled;
        LaunchAtLogin.Content = failed
            ? T("Autostart nicht gespeichert", "Startup change failed")
            : T("Mit Windows starten", "Start with Windows");
        if (failed) LaunchAtLogin.Foreground = Brushes.LightSalmon;
        else LaunchAtLogin.ClearValue(ForegroundProperty);
        var hint = !LaunchAtLogin.IsEnabled ? StartupWarning.Text : failed
            ? T("Prüfe in Windows die Autostart-Apps und versuche es erneut.",
                "Check Startup apps in Windows and try again.")
            : T("Nur die App beim Anmelden starten. Der Hotspot bleibt aus.",
                "Only launch the app at sign-in. The hotspot stays off.");
        LaunchAtLogin.ToolTip = hint;
        AutomationProperties.SetHelpText(LaunchAtLogin, hint);
    }

    internal void Refresh(bool english, string status, bool active, bool canStart, bool canStop,
        bool performance, bool canChangePerformance, string hint, bool pending, bool running)
    {
        if (_english != english) SetLanguage(english);
        if (Status.Text != status)
        {
            Status.Text = status;
            Status.ToolTip = status;
            if (IsVisible && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        RadioIndicator.Fill = active ? Brushes.Turquoise : Brushes.LightCoral;
        Start.IsEnabled = canStart;
        Stop.IsEnabled = canStop;
        Performance.Content = pending ? T("Rücknahme erneut versuchen", "Retry restoration")
                                      : T("Leistungsmodus", "Performance mode");
        Performance.ToolTip = hint;
        AutomationProperties.SetHelpText(Performance, hint);
        _updating = true;
        try { Performance.IsChecked = performance; }
        finally { _updating = false; }
        Performance.IsEnabled = canChangePerformance;
        ExitApp.Content = running ? T("Stoppen und beenden", "Stop and exit") : T("Beenden", "Exit");
    }

    internal void ReadStartup(bool saveFailed = false)
    {
        _saveFailed = saveFailed;
        // Bedienhilfen setzen IsChecked auch ohne Click. Beim Einlesen
        // dürfen dieselben Ereignisse keine Einstellungen zurückschreiben.
        _updating = true;
        try
        {
            var (enabled, minimized) = _startup.Read();
            LaunchAtLogin.IsChecked = enabled;
            Minimized.IsChecked = minimized;
            Normal.IsChecked = !minimized;
            LaunchAtLogin.IsEnabled = true;
            StartupWarning.Visibility = Visibility.Collapsed;
            LaunchOptions.Visibility = Visibility.Visible;
            LaunchOptions.IsEnabled = enabled;
        }
        catch (Exception)
        {
            LaunchAtLogin.IsChecked = false;
            Normal.IsChecked = Minimized.IsChecked = false;
            LaunchAtLogin.IsEnabled = LaunchOptions.IsEnabled = false;
            LaunchOptions.Visibility = Visibility.Collapsed;
            StartupWarning.Visibility = Visibility.Visible;
            System.Windows.Controls.ToolTipService.SetShowOnDisabled(LaunchAtLogin, true);
        }
        finally { _updating = false; }
        SetStartupHint();
        LaunchOptions.Opacity = LaunchOptions.IsEnabled ? 1 : .53;
    }

    private void Startup_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not UIElement { IsEnabled: true }) return;
        try { _startup.Save(LaunchAtLogin.IsChecked == true, Minimized.IsChecked == true); }
        catch (Exception)
        {
            // Den tatsächlichen Zustand anzeigen, ohne den Fokus vom Kurzmenü zu nehmen.
            ReadStartup(saveFailed: true);
            return;
        }
        ReadStartup();
    }

    private void Command_Click(object sender, RoutedEventArgs e)
    {
        var action = sender == Start ? Action.Start : sender == Stop ? Action.Stop :
                     sender == RestoreButton ? Action.Restore : Action.Exit;
        if (action is Action.Restore or Action.Exit) Hide();
        Requested?.Invoke(action);
    }

    private void Performance_Changed(object sender, RoutedEventArgs e)
    {
        if (!_updating && Performance.IsEnabled) Requested?.Invoke(Action.Performance);
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Hide();
    }

    private void LostActivation(object? sender, EventArgs e)
    {
        if (!_closing && IsVisible) Hide();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Alt+F4 im Kurzmenü schließt nur das Menü.
        if (!_closing)
        {
            e.Cancel = true;
            Dispatcher.InvokeAsync(() => { if (!_closing) Hide(); });
        }
        base.OnClosing(e);
    }

    internal void Finish()
    {
        _closing = true;
        Close();
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AirBridge.App;
using AirBridge.Core;

// WPF im Speicher prüfen. Kein Show(), kein Loaded-Ereignis, kein WLAN-Zugriff.
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        _ = new Application();
        var target = args is ["--images", var path] ? path : null;
        if (target is not null) Directory.CreateDirectory(target);
        foreach (bool legacy in new[] { false, true })
        {
            var window = new MainWindow(legacy, false);
            var view = (Grid)window.Content;
            var ready = new BridgeStatus("Bereit zum Start",
                "Windows verlangt beim Start eine Bestätigung, um bestehende Internetfreigaben zu prüfen. Danach prüft die App den Sender und das 5-GHz-Signal.",
                "D-Link DWA-F18 VR Air Bridge", @"USB\VID_2001&PID_3323", "Wi-Fi 2",
                "Realtek · 1.27.831.2023", legacy ? "Windows 10" : "Windows 11 · 25H2",
                "Route zu 1.1.1.1 über Wi-Fi; DNS und HTTPS OK", true, false);
            window.SsidBox.Text = "Quest-AirBridge";
            // Synthetischer Platzhalter. Die Vorschau zeigt nur die Maskierung.
            window.PasswordBox.Password = new string('x', 20);
            window.StartButton.IsEnabled = true;
            foreach (bool en in new[] { false, true, false })
            {
                window.SetLanguage(en);
                window.Render(ready);
                Arrange(view, 1000, 660);
                Check(window.Icon is BitmapFrame { Decoder.Frames.Count: >= 6 } &&
                      window.HeadsetIcon.Source == window.Icon, "VR-Symbol in Titelzeile und Fenster");
                Check((window.StartButton.Content as string)?.Contains(en ? "Start" : "Starten") == true, "Schaltfläche");
                Check(window.StateText.Text == (en ? "Ready to start" : ready.State), "Status");
                Check(window.LegacyPanel.Visibility == (legacy ? Visibility.Visible : Visibility.Collapsed), "Windows-Profil");
                Check(window.CredentialsPanel.Visibility == (legacy ? Visibility.Collapsed : Visibility.Visible), "Passwortfeld");
                Check(window.SsidBox.Text == "Quest-AirBridge", "WLAN-Name");
                Check(window.WifiWaves.Stroke.ToString() == "#FFFF737D", "Rot im Leerlauf");
                Check(window.InternetText.TextWrapping == TextWrapping.Wrap &&
                      window.InternetText.TextTrimming == TextTrimming.None, "Internettext wird umbrochen");
                Check(window.MenuButton.FocusVisualStyle is not null &&
                      !window.MenuButton.Template.Triggers.OfType<Trigger>()
                          .Any(trigger => trigger.Property == UIElement.IsKeyboardFocusedProperty),
                      "Menüfokus nur als Tastatur-Fokusvisual");
                if (!legacy && target is not null)
                    RenderSample(view, Path.Combine(target, en ? "quest-air-bridge-en.png" : "quest-air-bridge.png"));
                Check(window.MenuOverlay.Visibility == Visibility.Collapsed, "Menü initial geschlossen");
                window.MenuButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(window.MenuOverlay.Visibility == Visibility.Visible, "Menü öffnen");
                Arrange(view, 1000, 660);
                Check(window.TroubleshootButton.FocusVisualStyle == window.MenuButton.FocusVisualStyle &&
                      !window.TroubleshootButton.Template.Triggers.OfType<Trigger>()
                          .Any(trigger => trigger.Property == UIElement.IsKeyboardFocusedProperty),
                      "Diagnoseknopf behält nach Mausklick keinen Fokusrahmen");
                Check((window.TroubleshootButton.Content as string) == (en ? "Troubleshoot" : "Probleme erkennen"), "Probleme erkennen");
                Check((window.DriverSourceButton.Content as string) == (en ? "Open driver source" : "Treiberquelle öffnen"), "Treiberquelle");
                Check(window.DriverDownloadButton.IsVisible || window.DriverDownloadButton.Visibility == Visibility.Visible, "Treiber herunterladen");
                if (!legacy && target is not null)
                    RenderSample(view, Path.Combine(target, en ? "menu-en.png" : "menu.png"));
                window.MenuCloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(window.MenuOverlay.Visibility == Visibility.Collapsed, "Menü schließen");
                Check(window.MenuCloseButton.FocusVisualStyle is not null, "Menüschließen per Tastatur fokussierbar");
                Arrange(view, 1000, 660);
                window.Render(ready with { State = "Air Bridge aktiv", WifiActive = true, MonitorActive = true,
                    CanStart = false, CanStop = true, TrafficText = "↑ 83.1 Mbit/s    ↓ 2.4 Mbit/s" });
                Check(window.WifiWaves.Stroke.ToString() == "#FF59E6C6", "Grün im Betrieb");
                Check(window.TrafficPanel.Visibility == Visibility.Visible &&
                      window.TrafficText.Text.Contains("83.1 Mbit/s"), "Datenrate sichtbar");
                window.Render(ready with { State = "Berechtigung fehlt" });
                Check(window.LocationHelpText.Visibility == Visibility.Visible, "Standorthilfe");
                Check(window.TrafficPanel.Visibility == Visibility.Collapsed, "Datenrate im Leerlauf ausgeblendet");
                Arrange(view, 700, 460);
                Check(window.ActionFooter.ActualHeight > 0 && window.ActionFooter.ActualHeight < 150, "Fußleiste");
            }
            Console.WriteLine(legacy ? "Windows-Profil DE/EN/DE OK" : "Temporärer Modus DE/EN/DE OK");
        }
    }

    private static void Arrange(Grid view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    private static void Check(bool success, string test)
    {
        if (!success) throw new InvalidOperationException(test);
    }

    private static void RenderSample(Grid view, string path)
    {
        var image = new RenderTargetBitmap(1000, 660, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var context = background.RenderOpen())
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(11, 18, 32)), null, new Rect(0, 0, 1000, 660));
        image.Render(background);
        image.Render(view);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(path);
        png.Save(output);
    }
}

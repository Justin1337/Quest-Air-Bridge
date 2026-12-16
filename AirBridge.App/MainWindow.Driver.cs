using System.Diagnostics;
using System.Windows;
using AirBridge.Core;
using Microsoft.Win32;

namespace AirBridge.App;

public partial class MainWindow
{
    private bool _downloading;

    private async void DownloadDriver_Click(object sender, RoutedEventArgs e)
    {
        if (_downloading) return;
        var title = T("DWA-F18-Treiber", "DWA-F18 driver");
        var question = T(
            "Realtek 1.27.831.2023 (ca. 13 MB) direkt aus AlanBackers GitHub-Projekt herunterladen? Die App prüft die Dateien und installiert nichts. Einen funktionierenden Treiber kannst du behalten.",
            "Download Realtek 1.27.831.2023 (about 13 MB) directly from AlanBacker’s GitHub project? The app checks the files without installing anything. Keep your existing driver if it works.");
        if (MessageBox.Show(this, question, title, MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var picker = new OpenFolderDialog { Title = T("Speicherort auswählen", "Choose a destination") };
        if (picker.ShowDialog(this) != true) return;
        _downloading = true;
        var control = sender as FrameworkElement;
        if (control != null) control.IsEnabled = false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            var folder = await DriverSource.DownloadAsync(picker.FolderName, timeout.Token);
            if (!IsVisible) return;
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            MessageBox.Show(this, T(
                "Alle zehn Prüfsummen stimmen. Wenn Windows keinen Treiber findet, wähle im Geräte-Manager für die DWA-F18 „Treiber aktualisieren“ und gib den geöffneten Ordner an. Bestätige nur einen gültig signierten Treiber.",
                "All ten checksums match. If Windows cannot find a driver, select Update driver for the DWA-F18 in Device Manager and choose the folder that just opened. Accept only a valid signed driver."), title);
        }
        catch (Exception ex)
        {
            if (IsVisible) MessageBox.Show(this,
                T("Treiberdateien konnten nicht vollständig bereitgestellt werden. ", "Could not prepare the driver files. ") + ex.Message,
                title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _downloading = false;
            if (control != null) control.IsEnabled = true;
        }
    }
}

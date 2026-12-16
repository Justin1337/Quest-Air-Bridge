using System.Windows;

namespace AirBridge.App;

public partial class MainWindow
{
    private void Troubleshoot_Click(object sender, RoutedEventArgs e)
    {
        if (_closing || _busy && !_checkingConnection) return;
        HidePassword();
        var report = new TroubleshootWindow(_bridge, _english) { Owner = this };
        report.ShowDialog();
    }
}

using AirBridge.App;
using System.Runtime.InteropServices;
using System.Windows.Interop;

internal static class DisplayCases
{
    // Das eigene Testfenster ist zu diesem Zeitpunkt unsichtbar.
    internal static void CheckRestoration(MainWindow window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        const uint noSizeZOrderOrActivation = 0x0001 | 0x0004 | 0x0010;
        Check(handle != 0 && !window.IsVisible && window.Opacity == 0, "Eigener unsichtbarer Test");
        Check(SetWindowPos(handle, 0, -30000, -30000, 0, 0, noSizeZOrderOrActivation), "Position simulieren");
        bool outside = MonitorFromWindow(handle, 0) == 0;
        window.EnsureTitleReachable();
        Check(MonitorFromWindow(handle, 0) != 0 && !window.IsVisible, "Fenster nach Monitorverlust erreichbar");
        Console.WriteLine(outside ? "Fenster aus abgetrennter Fläche zurückgeholt" : "Windows hält Fenster auf dem Monitor");
    }

    // Nur für --tray-shell. Das Handle stammt vom eigenen WPF-Testfenster.
    internal static void VerifyDpi(nint hwnd)
    {
        if (hwnd == 0 || HwndSource.FromHwnd(hwnd) is not { IsDisposed: false } source ||
            !source.CheckAccess() || source.Handle != hwnd)
            throw new InvalidOperationException("Eigenes WPF-Testfenster fehlt.");

        const nint perMonitorV2 = -4; // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
        var context = GetWindowDpiAwarenessContext(hwnd);
        if (context == 0 || !AreDpiAwarenessContextsEqual(context, perMonitorV2))
            throw new InvalidOperationException("Das Testfenster verwendet kein PerMonitorV2.");
        var dpi = GetDpiForWindow(hwnd);
        if (dpi == 0) throw new InvalidOperationException("Fenster-DPI nicht verfügbar.");
        Console.WriteLine($"WPF-Testfenster mit PerMonitorV2 und {dpi} DPI");
    }

    // Rein synthetische Bildschirmkoordinaten, einschließlich Monitoren links und oben.
    internal static void Run()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 3 })
        foreach (var (left, top) in new[] { (0, 0), (-1920, -180), (80, -1080) })
        {
            int right = left + 1920, bottom = top + 1040;
            int w = (int)(144 * scale), h = (int)(24 * scale), title = (int)(40 * scale);
            bool Visible(int x, int y, int width = 900, int height = 600) =>
                MainWindow.HasReachableTitle(x, y, width, height, left, top, right, bottom, scale);

            Check(Visible(left, top), "Titel vollständig sichtbar");
            Check(Visible(right - w, bottom - h), "Mindestfläche rechts unten");
            Check(!Visible(right - w + 1, top), "Rechts ein Pixel zu wenig");
            Check(!Visible(left, bottom - h + 1), "Unten ein Pixel zu wenig");
            Check(Visible(left - 900 + w, top - title + h), "Mindestfläche links oben");
            Check(!Visible(left - 900 + w - 1, top), "Links ein Pixel zu wenig");
            Check(!Visible(left, top - title + h - 1), "Oben ein Pixel zu wenig");
            Check(!Visible(left, top - title), "Nur Fensterinhalt sichtbar");
            Check(!Visible(right + 1, top), "Abgetrennter Monitor");
            Check(Visible(left, top, 72, 12), "Kleines Fenster vollständig erreichbar");
            Check(!Visible(left - 1, top, 72, 12), "Kleines Fenster seitlich abgeschnitten");
            Check(!Visible(left, top - 1, 72, 12), "Kleines Fenster oben abgeschnitten");
        }

        Check(MainWindow.HasReachableTitle(-60, -8, 900, 600, -60, -8, 0, 0, 2),
            "Kleine Arbeitsfläche vollständig genutzt");
        Check(!MainWindow.HasReachableTitle(-59, -8, 900, 600, -60, -8, 0, 0, 2),
            "Kleine Arbeitsfläche in der Breite verfehlt");
        Check(!MainWindow.HasReachableTitle(-60, -7, 900, 600, -60, -8, 0, 0, 2),
            "Kleine Arbeitsfläche in der Höhe verfehlt");
        foreach (int bad in new[] { 0, -1 })
        {
            Check(!MainWindow.HasReachableTitle(0, 0, bad, 600, 0, 0, 1920, 1080, 1), "Fensterbreite");
            Check(!MainWindow.HasReachableTitle(0, 0, 900, bad, 0, 0, 1920, 1080, 1), "Fensterhöhe");
            Check(!MainWindow.HasReachableTitle(0, 0, 900, 600, 0, 0, bad, 1080, 1), "Arbeitsbreite");
            Check(!MainWindow.HasReachableTitle(0, 0, 900, 600, 0, 0, 1920, bad, 1), "Arbeitshöhe");
            Check(!MainWindow.HasReachableTitle(0, 0, 900, 600, 0, 0, 1920, 1080, bad), "Skalierung");
        }
        Console.WriteLine("Erreichbarkeit der Titelleiste bei 100 bis 300 Prozent OK");
    }

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("Titelleiste – " + step);
    }

    [DllImport("user32.dll")] private static extern nint GetWindowDpiAwarenessContext(nint hwnd);
    [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(nint first, nint second);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after,
        int x, int y, int width, int height, uint flags);
}

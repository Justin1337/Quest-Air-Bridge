namespace AirBridge.Core;

// Die Oberfläche steuert genau eine Sitzung. Tests können dieselben
// Klickfolgen ohne WLAN, Administratorabfrage oder Windows-Eingriffe prüfen.
public interface IBridgeSession
{
    // Beim Öffnen genügt eine lokale Vorschau. Die Startprüfung bleibt verpflichtend.
    Task<BridgeStatus> PreviewAsync() => DiagnoseAsync();
    Task<BridgeStatus> DiagnoseAsync();
    Task<BridgeStatus> StartAsync(string ssid, string passphrase, CancellationToken cancel = default);
    Task<BridgeStatus> StopAsync();
    Task<BridgeStatus> CheckActiveSessionAsync();
    // Nur der automatische Monitor darf bei einem Wechsel die Sitzung beenden.
    Task<BridgeStatus?> RecheckSenderAsync(bool monitor = true) => Task.FromResult<BridgeStatus?>(null);
    void CancelActiveCheck();
    void InterruptForSleep();
    // Null bedeutet, dass eine andere Prüfung die Sitzung gerade liest.
    Task<bool?> HasActiveSenderAsync();
    // Nur den lokalen Puffer prüfen, unabhängig vom Zustand des Hotspots.
    bool TrafficExpired => false;
    string? ReadTraffic();
    TrafficHistory? ReadHistory();
    Task<IReadOnlyList<DiagnosticRow>> TroubleshootAsync(bool english, CancellationToken token);
}

namespace AirBridge.Core;

/// <summary>
/// Lesbarer Zustand für die Oberfläche. Die Angaben sind Momentaufnahmen; ein
/// erfolgreicher Funk- oder Quest-Test wird daraus bewusst nicht abgeleitet.
/// </summary>
public sealed record BridgeStatus(
    string State,
    string Detail,
    string Adapter,
    string DeviceId,
    string InterfaceId,
    string Driver,
    string OsBuild,
    string Internet,
    bool CanStart,
    bool CanStop)
{
    // Startbereitschaft und Stop-Möglichkeit sagen allein nichts darüber
    // aus, ob der geprüfte Sender tatsächlich aktiv ist.
    public bool WifiActive { get; init; }
    public string? TrafficText { get; init; }

    // Eine Störung kann das Funksymbol ausschalten, obwohl die eigene
    // Sitzung weiterhin überwacht werden muss.
    public bool MonitorActive { get; init; }

    // Windows bestätigt bereits „Aus“. Nur der Abschluss des alten
    // Stop-Aufrufs fehlt noch, bevor ein neuer Start zulässig ist.
    public bool PendingShutdown { get; init; }
}

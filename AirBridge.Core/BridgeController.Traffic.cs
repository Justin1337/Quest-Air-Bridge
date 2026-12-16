using System.Diagnostics;
using System.Net.NetworkInformation;

namespace AirBridge.Core;

public sealed partial class BridgeController
{
    private TrafficSample? _traffic;

    internal sealed record TrafficSample(Guid Sender, long Timestamp, long Sent, long Received, string? Text = null)
    {
        internal TrafficSample WithRate(TrafficSample? previous)
        {
            // Der erste Messpunkt, ein Zählerreset und ein neuer Sender sind keine Datenrate.
            if (previous is null || Sender != previous.Sender || Timestamp <= previous.Timestamp ||
                Sent < previous.Sent || Received < previous.Received) return this;
            var seconds = Stopwatch.GetElapsedTime(previous.Timestamp, Timestamp).TotalSeconds;
            if (seconds is < 0.25 or > 10) return this;
            var factor = 8.0 / (seconds * 1_000_000);
            return this with { Text = $"↑ {(Sent - previous.Sent) * factor:F1} Mbit/s    ↓ {(Received - previous.Received) * factor:F1} Mbit/s" };
        }
    }

    // Nur Zähler des bestätigten virtuellen Senders lesen. Kein Ping, kein
    // Funk-Scan und kein künstlicher Datenverkehr während des Streamings.
    public string? ReadTraffic() => Volatile.Read(ref _traffic)?.Text;

    private void MeasureTraffic(NetworkInterface nic, Guid expected)
    {
        try
        {
            var stats = nic.GetIPStatistics();
            var point = new TrafficSample(expected, Stopwatch.GetTimestamp(), stats.BytesSent, stats.BytesReceived);
            Volatile.Write(ref _traffic, point.WithRate(_traffic));
        }
        catch (Exception)
        {
            // Ein fehlerhafter Zähler allein ist kein Verbindungsabbruch.
            Volatile.Write(ref _traffic, null);
        }
    }
}

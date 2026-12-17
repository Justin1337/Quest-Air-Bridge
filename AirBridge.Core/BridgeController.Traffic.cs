using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace AirBridge.Core;

/// <summary>Mbit/s aus Sicht des PCs. Bei Missing zählt nur die Dauer der Messlücke.</summary>
public sealed record TrafficRate(double Up, double Down, double Seconds = 2, bool Missing = false);

/// <summary>Alle Geräte gemeinsam. Ältestes Intervall zuerst, neuestes zuletzt.</summary>
public sealed record TrafficHistory(TrafficRate[] Samples, double AverageUp, double AverageDown, double Seconds)
{
    // Summe beider Richtungen auf dem virtuellen Adapter, nur für das sichtbare
    // Zeitfenster. Null bedeutet unvollständig, 0 bedeutet tatsächlich keine.
    public ulong? Errors { get; init; }
    public ulong? Discards { get; init; }
}

public sealed partial class BridgeController
{
    private static readonly long MaxPause = 10 * Stopwatch.Frequency;
    private readonly Lock _trafficLock = new();
    private readonly Interval[] _history = new Interval[15];
    private int _nextInterval, _intervalCount;
    private TrafficSample? _traffic;
    private long _receivedAt;
    internal Func<long> TrafficClock { get; init; } = Stopwatch.GetTimestamp;

    // Auch bei blockierter Senderprüfung altern die zuletzt angezeigten Werte.
    // Den Zeitpunkt nur für tatsächlich verwertete Messpunkte fortschreiben.
    public bool TrafficExpired
    {
        get { lock (_trafficLock) return Expired(); }
    }

    private bool Expired() => _traffic.HasValue && TrafficClock() - _receivedAt > MaxPause;

    private string? _rateText;
    internal readonly record struct PacketPair(ulong Incoming, ulong Outgoing);

    private readonly record struct TrafficSample(Guid Sender, long Timestamp, long Sent, long Received,
        PacketPair? Errors = null, PacketPair? Discards = null, bool Missing = false);

    private readonly record struct Interval(long Sent, long Received, double Seconds,
        ulong? Errors = null, ulong? Discards = null, bool Missing = false)
    {
        public double Up => Sent * 8d / (Seconds * 1_000_000);
        public double Down => Received * 8d / (Seconds * 1_000_000);
    }

    private static ulong? AddCounters(ulong? first, ulong? second) =>
        first is ulong a && second is ulong b && a <= ulong.MaxValue - b ? a + b : null;

    // Erst je Richtung die Differenz bilden. Sonst kann ein steigender
    // Sendezähler den Neustart des Empfangszählers verdecken.
    private static ulong? PacketDelta(PacketPair? before, PacketPair? after)
    {
        if (before is not { } a || after is not { } b ||
            b.Incoming < a.Incoming || b.Outgoing < a.Outgoing) return null;
        return AddCounters(b.Incoming - a.Incoming, b.Outgoing - a.Outgoing);
    }

    private static TrafficSample? Calculate(TrafficSample point, TrafficSample? previous, out Interval delta)
    {
        delta = default;
        if (previous is not { } last || point.Sender != last.Sender) return point;
        // Den letzten bekannten Stand nur für die Erkennung eines Zählerresets
        // behalten. Über eine Messlücke hinweg niemals eine Rate berechnen.
        if (point.Missing) point = point with { Sent = last.Sent, Received = last.Received };
        if (point.Sent < last.Sent || point.Received < last.Received) return point;
        // Kurze Gegenprüfungen dürfen den letzten gültigen Bezugspunkt nicht verschieben.
        if (point.Timestamp <= last.Timestamp) return null;
        if (point.Timestamp - last.Timestamp > MaxPause) return point;
        double seconds = Stopwatch.GetElapsedTime(last.Timestamp, point.Timestamp).TotalSeconds;
        if (point.Missing || last.Missing)
        {
            delta = new(0, 0, seconds, Missing: true);
            return point;
        }
        if (seconds < 0.25) return null;
        delta = new(point.Sent - last.Sent, point.Received - last.Received, seconds,
            PacketDelta(last.Errors, point.Errors), PacketDelta(last.Discards, point.Discards));
        return point;
    }

    internal void RecordTraffic(Guid sender, long timestamp, long sent, long received) =>
        StoreTraffic(new(sender, timestamp, sent, received));

    internal void RecordTraffic(Guid sender, long timestamp, long sent, long received,
        PacketPair? errors, PacketPair? discards) =>
        StoreTraffic(new(sender, timestamp, sent, received, errors, discards));

    internal void RecordTrafficGap(Guid sender, long timestamp) =>
        StoreTraffic(new(sender, timestamp, 0, 0, Missing: true));

    private void StoreTraffic(TrafficSample sample)
    {
        if (sample.Sender == Guid.Empty || sample.Sent < 0 || sample.Received < 0) { ResetTraffic(); return; }
        lock (_trafficLock)
        {
            if (Calculate(sample, _traffic, out var delta) is not { } point) return;
            _traffic = point;
            _receivedAt = TrafficClock();
            _rateText = null;
            if (delta.Seconds == 0)
            {
                // Neuer Sender, Zählerreset oder mehr als zehn Sekunden Pause.
                _nextInterval = _intervalCount = 0;
                return;
            }
            _history[_nextInterval] = delta;
            _nextInterval = (_nextInterval + 1) % _history.Length;
            _intervalCount = Math.Min(_intervalCount + 1, _history.Length);
        }
    }

    // Nur Zähler des bestätigten virtuellen Senders lesen. Kein Ping, kein
    // Funk-Scan und kein künstlicher Datenverkehr während des Streamings.
    public string? ReadTraffic()
    {
        // Im Infobereich wird weiter gemessen. Erst bei Bedarf die letzte
        // Rate formatieren und bis zur nächsten gültigen Messung behalten.
        lock (_trafficLock)
        {
            if (_intervalCount == 0 || Expired()) return null;
            var latest = _history[(_nextInterval + _history.Length - 1) % _history.Length];
            if (latest.Missing) return null;
            return _rateText ??= $"↑ {latest.Up:F1} Mbit/s    ↓ {latest.Down:F1} Mbit/s";
        }
    }

    internal void ResetTraffic()
    {
        lock (_trafficLock)
        {
            _traffic = null;
            _rateText = null;
            _nextInterval = _intervalCount = 0;
        }
    }

    public TrafficHistory? ReadHistory()
    {
        lock (_trafficLock)
        {
            if (_intervalCount == 0 || Expired()) return null;
            // Nur bei Abruf eine unabhängige Kopie erzeugen. Ungleich lange
            // Intervalle nach ihrer tatsächlichen Dauer gewichten.
            var samples = new TrafficRate[_intervalCount];
            var start = (_nextInterval + _history.Length - _intervalCount) % _history.Length;
            long sent = 0, received = 0;
            ulong? errors = 0, discards = 0;
            double elapsed = 0, measured = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                var interval = _history[(start + i) % _history.Length];
                samples[i] = new(interval.Up, interval.Down, interval.Seconds, interval.Missing);
                elapsed += interval.Seconds;
                // Fehlende Intervalle bleiben bis zum Verlassen des Rings unbekannt.
                errors = AddCounters(errors, interval.Errors);
                discards = AddCounters(discards, interval.Discards);
                if (interval.Missing) continue;
                sent += interval.Sent;
                received += interval.Received;
                measured += interval.Seconds;
            }
            if (measured == 0) return new(samples, 0, 0, elapsed);
            var total = new Interval(sent, received, measured);
            return new(samples, total.Up, total.Down, elapsed) { Errors = errors, Discards = discards };
        }
    }

    // Windows SDK netioapi.h, x64. Die unbenutzten Alias-, Adress- und
    // Statistikfelder verbleiben im Puffer. Kein Marshalling von Namen.
    [StructLayout(LayoutKind.Explicit, Size = 1352)]
    private struct InterfaceRow
    {
        [FieldOffset(0)] public ulong Luid;
        [FieldOffset(12)] public Guid Guid;
        [FieldOffset(1156)] public OperationalStatus Status;
        [FieldOffset(1208)] public ulong InOctets;
        [FieldOffset(1232)] public ulong InDiscards;
        [FieldOffset(1240)] public ulong InErrors;
        [FieldOffset(1280)] public ulong OutOctets;
        [FieldOffset(1304)] public ulong OutDiscards;
        [FieldOffset(1312)] public ulong OutErrors;
    }

    [StructLayout(LayoutKind.Explicit, Size = 168)]
    private struct IpInterfaceRow
    {
        [FieldOffset(0)] public ushort Family;
        [FieldOffset(8)] public ulong Luid;
    }

    [DllImport("iphlpapi.dll")]
    private static extern uint ConvertInterfaceGuidToLuid(in Guid guid, out ulong luid);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetIfEntry2(ref InterfaceRow row);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetIpInterfaceEntry(ref IpInterfaceRow row);

    internal bool TryMeasureSender(Guid expected, out bool active)
    {
        active = false;
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || expected == Guid.Empty)
            return false;
        try
        {
            // Keine Wiederverwendung einer alten Nummer nach Neuanschluss.
            if (ConvertInterfaceGuidToLuid(in expected, out var luid) != 0 || luid == 0) return false;
            var row = new InterfaceRow { Luid = luid };
            if (GetIfEntry2(ref row) != 0 || row.Guid != expected || row.Luid != luid) return false;
            if (row.Status != OperationalStatus.Up) return true;
            var ip = new IpInterfaceRow { Family = 2, Luid = luid }; // AF_INET
            if (GetIpInterfaceEntry(ref ip) != 0 || ip.Luid != luid || ip.Family != 2) return false;
            RecordTraffic(expected, Stopwatch.GetTimestamp(), (long)row.OutOctets, (long)row.InOctets,
                new PacketPair(row.InErrors, row.OutErrors), new PacketPair(row.InDiscards, row.OutDiscards));
            active = true;
            return true;
        }
        catch (EntryPointNotFoundException) { return false; }
        catch (DllNotFoundException) { return false; }
    }

    // Die Ersatzmessung verwendet dieselbe Statistik wie die Byterate.
    // Ein fehlender Paketzähler entwertet nicht die übrigen Messwerte.
    internal static PacketPair? ReadPackets(IPInterfaceStatistics stats, bool errors)
    {
        try
        {
            long incoming = errors ? stats.IncomingPacketsWithErrors : stats.IncomingPacketsDiscarded;
            long outgoing = errors ? stats.OutgoingPacketsWithErrors : stats.OutgoingPacketsDiscarded;
            return incoming < 0 || outgoing < 0 ? null : new PacketPair((ulong)incoming, (ulong)outgoing);
        }
        catch (Exception) { return null; }
    }

    internal void MeasureTraffic(NetworkInterface nic, Guid expected)
    {
        try
        {
            var stats = nic.GetIPStatistics();
            RecordTraffic(expected, Stopwatch.GetTimestamp(), stats.BytesSent, stats.BytesReceived,
                ReadPackets(stats, errors: true), ReadPackets(stats, errors: false));
        }
        catch (Exception)
        {
            // Ein fehlerhafter Zähler allein ist kein Verbindungsabbruch.
            RecordTrafficGap(expected, Stopwatch.GetTimestamp());
        }
    }
}

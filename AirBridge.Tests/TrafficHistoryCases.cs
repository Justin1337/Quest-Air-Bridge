using AirBridge.Core;
using System.Diagnostics;
using System.Net.NetworkInformation;
using Pair = AirBridge.Core.BridgeController.PacketPair;

// Synthetische Schnittstellenzähler. Keine Netzwerk- oder Gerätezugriffe.
internal static class TrafficHistoryCases
{
    public static void Run()
    {
        var bridge = new BridgeController();
        var sender = Guid.NewGuid();
        long second = Stopwatch.Frequency;
        void Sample(long ticks, long up, long down) => bridge.RecordTraffic(sender, ticks, up, down);
        TrafficHistory History() => bridge.ReadHistory() ?? throw new InvalidOperationException("Verlauf fehlt.");
        void Empty() => Require(bridge.ReadHistory() is null && bridge.ReadTraffic() is null, "Altdaten sichtbar.");

        Sample(0, 0, 0);
        Empty();
        Sample(second, 1_000_000, 500_000);
        var initial = bridge.ReadTraffic();
        Sample(second + second / 5, 1_250_000, 750_000);
        Require(bridge.ReadTraffic() == initial && History().Samples.Length == 1, "Kurze Gegenprüfung.");
        Sample(4 * second, 2_500_000, 3_500_000);
        Require(bridge.ReadTraffic()?.Replace(',', '.') == "↑ 4.0 Mbit/s    ↓ 8.0 Mbit/s",
            "Alter Anzeigetext nach einem neuen Intervall.");
        var measured = History();
        Require(measured.Samples is [{ Up: 8, Down: 4, Seconds: 1 }, { Up: 4, Down: 8, Seconds: 3 }] &&
                measured.Seconds == 4 && measured.AverageUp == 5 && measured.AverageDown == 7,
            "Zeitgewichtung oder Bezugspunkt fehlerhaft.");
        measured.Samples[0] = new(0, 0);
        Require(History().Samples[0].Up == 8, "Snapshot verändert den Puffer.");

        Sample(14 * second, 2_500_000, 3_500_000);
        Require(History().Samples[^1] == new TrafficRate(0, 0, 10), "Leerlauf ist ein gültiger Messwert.");
        Sample(25 * second, 3_000_000, 4_000_000);
        Empty();
        Sample(25 * second + second / 4, 3_250_000, 4_000_000);
        Require(History().Samples is [{ Up: 8, Down: 0 }], "Untergrenze von 250 ms.");
        Sample(26 * second, 1, 4_000_000);
        Empty();
        Sample(27 * second, 2, 4_000_000);
        sender = Guid.NewGuid();
        Sample(28 * second, 3, 5_000_000);
        Empty();

        bridge.ResetTraffic();
        long bytes = 0;
        Sample(0, 0, 0);
        for (int i = 1; i <= 32; i++)
        {
            bytes += i * 125_000;
            Sample(i * second, bytes, 0);
        }
        measured = History();
        Require(bridge.ReadTraffic()?.Replace(',', '.') == "↑ 32.0 Mbit/s    ↓ 0.0 Mbit/s",
            "Nach einer Pause immer das neueste Intervall zeigen.");
        Require(measured.Samples.Length == 15 && measured.AverageUp == 25 &&
                measured.Seconds == 15 && measured.AverageDown == 0, "Ringpuffer oder Mittelwert.");
        for (int i = 0; i < measured.Samples.Length; i++)
            Require(measured.Samples[i].Up == 18 + i, "Reihenfolge nach dem Umbruch.");
        bridge.ResetTraffic();
        Empty();
        Sample(33 * second, bytes, 0);
        Empty();

        CheckIrregularSeries();
        CheckMissingIntervals();
        CheckGapResets();
        CheckExpiry();
        CheckPacketWindow();
        CheckPacketValidity();
        CheckFallbackCounters();
    }

    private static void CheckPacketWindow()
    {
        long second = Stopwatch.Frequency, now = 0;
        var bridge = new BridgeController { TrafficClock = () => now };
        var sender = Guid.NewGuid();
        void Sample(int i)
        {
            ulong n = (ulong)i;
            bridge.RecordTraffic(sender, now = i * second, i * 125_000L, 0,
                new Pair(100 + n * n, 200 + 3 * n), new Pair(300 + n, 400 + 2 * n));
        }

        for (int i = 0; i <= 32; i++) Sample(i);
        // Nur 17→32: (32² - 17²) + 3 × 15 Fehler und 3 × 15 Verwerfungen.
        Require(bridge.ReadHistory() is { Samples.Length: 15, Seconds: 15, Errors: 780, Discards: 45 },
            "Paketzähler enthalten Werte vor dem sichtbaren Ring.");
        bridge.RecordTrafficGap(sender, now = 33 * second);
        Require(bridge.ReadHistory() is { Errors: null, Discards: null }, "Messlücke überbrückt.");
        for (int i = 34; i <= 48; i++) Sample(i);
        Require(bridge.ReadHistory() is { Errors: null, Discards: null }, "Letzte Messlücke noch sichtbar.");
        Sample(49);
        Require(bridge.ReadHistory() is { Errors: 1290, Discards: 45 }, "Nach Lücke keine neue Fenstersumme.");

        sender = Guid.NewGuid();
        Sample(50);
        Require(bridge.ReadHistory() is null, "Senderwechsel mischt Paketzähler.");
        Sample(60);
        now += 10 * second;
        Require(bridge.ReadHistory() is { Seconds: 10, Errors: 1130, Discards: 30 }, "Grenze von zehn Sekunden.");
        now++;
        Require(bridge.ReadHistory() is null, "Abgelaufene Paketstatistik sichtbar.");
        Sample(71);
        Require(bridge.ReadHistory() is null, "Lange Pause überbrückt.");
        Sample(72);
        Require(bridge.ReadHistory() is { Errors: 146, Discards: 3 }, "Neubeginn nach langer Pause.");
        bridge.RecordTraffic(sender, now = 73 * second, 0, 0, new Pair(42, 42), new Pair(55, 55));
        Require(bridge.ReadHistory() is null, "Rückläufige Bytezähler müssen den gesamten Verlauf löschen.");
    }

    private static void CheckPacketValidity()
    {
        var bridge = new BridgeController();
        var sender = Guid.NewGuid();
        void Sample(int time, Pair? errors, Pair? discards) =>
            bridge.RecordTraffic(sender, time * Stopwatch.Frequency, time * 125_000L, 0, errors, discards);
        var zero = new Pair(0, 0);
        Sample(0, new Pair(10, 0), zero);
        Sample(1, new Pair(9, 20), zero);
        Require(bridge.ReadHistory() is { Errors: null, Discards: 0, AverageUp: 1 },
            "Zählerreset der einen Richtung durch die andere verdeckt.");
        for (int i = 2; i <= 16; i++) Sample(i, new Pair(9, 20), zero);
        Require(bridge.ReadHistory() is { Errors: 0, Discards: 0 }, "Echte Nullwerte fehlen.");
        Sample(17, new Pair(10, 20), null);
        Require(bridge.ReadHistory() is { Errors: 1, Discards: null }, "Fehlender Einzelzähler als Null gewertet.");

        bridge.ResetTraffic();
        Sample(0, zero, zero);
        Sample(1, new Pair(ulong.MaxValue, 1), new Pair(ulong.MaxValue, 0));
        Require(bridge.ReadHistory() is { Errors: null, Discards: ulong.MaxValue },
            "Überlauf beim Addieren der Richtungen.");
        Sample(2, new Pair(ulong.MaxValue, 1), new Pair(ulong.MaxValue, 1));
        Require(bridge.ReadHistory() is { Errors: null, Discards: null }, "Überlauf der Fenstersumme.");
        for (int i = 3; i <= 16; i++) Sample(i, new Pair(ulong.MaxValue, 1), new Pair(ulong.MaxValue, 1));
        Require(bridge.ReadHistory() is { Errors: 0, Discards: 1 }, "Überlauf nach Ringwechsel nicht verworfen.");

        bridge.ResetTraffic();
        bridge.RecordTraffic(sender, 0, 0, 0);
        bridge.RecordTraffic(sender, Stopwatch.Frequency, 0, 0);
        Require(bridge.ReadHistory() is { Errors: null, Discards: null }, "Ohne Zähler keine Nullwerte.");
    }

    private static void CheckFallbackCounters()
    {
        var stats = new Statistics();
        Require(BridgeController.ReadPackets(stats, true) == new Pair(1, 2) &&
                BridgeController.ReadPackets(stats, false) == new Pair(3, 4), "Ersatzmessung vertauscht Zähler.");
        stats.Invalid = true;
        Require(BridgeController.ReadPackets(stats, true) is null && BridgeController.ReadPackets(stats, false) is null,
            "Negative oder nicht lesbare Ersatzwerte übernommen.");
    }

    private sealed class Statistics : IPInterfaceStatistics
    {
        internal bool Invalid;
        public override long IncomingPacketsWithErrors => Invalid ? -1 : 1;
        public override long OutgoingPacketsWithErrors => 2;
        public override long IncomingPacketsDiscarded => 3;
        public override long OutgoingPacketsDiscarded => Invalid ? throw new NotSupportedException() : 4;
        public override long BytesReceived => 0;
        public override long BytesSent => 0;
        public override long IncomingUnknownProtocolPackets => 0;
        public override long NonUnicastPacketsReceived => 0;
        public override long NonUnicastPacketsSent => 0;
        public override long OutputQueueLength => 0;
        public override long UnicastPacketsReceived => 0;
        public override long UnicastPacketsSent => 0;
    }

    private static void CheckExpiry()
    {
        long second = Stopwatch.Frequency, now = 0;
        var bridge = new BridgeController { TrafficClock = () => now };
        var sender = Guid.NewGuid();
        void Sample(int time) => bridge.RecordTraffic(sender, now = time * second, time * 125_000L, 0);
        void Expired() => Require(bridge.TrafficExpired && bridge.ReadTraffic() is null &&
            bridge.ReadHistory() is null, "Altdaten trotz ausbleibender Messung.");

        Sample(0);
        Sample(2);
        var initial = bridge.ReadTraffic();
        Require(initial != null && !bridge.TrafficExpired, "Erste gültige Ablesung fehlt.");
        now += second / 5;
        bridge.RecordTraffic(sender, now, 260_000, 0);
        now = 12 * second;
        Require(!bridge.TrafficExpired && ReferenceEquals(initial, bridge.ReadTraffic()) &&
            bridge.ReadHistory()?.Samples.Length == 1, "Exakt zehn Sekunden sind noch gültig.");
        now++;
        Expired();
        now += second;
        Expired();
        Sample(14);
        Require(!bridge.TrafficExpired && bridge.ReadTraffic() is null && bridge.ReadHistory() is null,
            "Neuer Bezugspunkt nach einer abgelaufenen Messung.");
        Sample(24);
        Require(bridge.ReadHistory()?.Samples is [{ Up: 1, Seconds: 10 }], "Neue Messung an der Grenze.");
        bridge.RecordTrafficGap(sender, now = 26 * second);
        now += 10 * second;
        Require(!bridge.TrafficExpired && bridge.ReadTraffic() is null &&
            bridge.ReadHistory()?.Samples is [_, { Missing: true }], "Aktuelle Messlücke verschwand zu früh.");
        now++;
        Expired();
        bridge.InterruptForSleep();
        Require(!bridge.TrafficExpired && bridge.ReadTraffic() is null && bridge.ReadHistory() is null,
            "Alte Messzeit nach Standby.");
    }

    private static void CheckMissingIntervals()
    {
        var bridge = new BridgeController();
        var sender = Guid.Parse("33333333-3333-4333-8333-333333333333");
        long second = Stopwatch.Frequency;
        void Sample(int time, long sent, long received) => bridge.RecordTraffic(sender, time * second, sent, received);
        void Gap(int time) => bridge.RecordTrafficGap(sender, time * second);
        TrafficHistory History() => bridge.ReadHistory() ?? throw new InvalidOperationException("Verlauf mit Lücken fehlt.");

        Sample(0, 0, 0);
        Sample(1, 1_000_000, 500_000);
        Require(bridge.ReadTraffic() is not null, "Erste Rate fehlt.");
        Gap(3);
        Require(bridge.ReadTraffic() is null && History().Samples is
            [{ Missing: false, Seconds: 1 }, { Missing: true, Seconds: 2 }], "Alte Rate trotz Messlücke.");
        Sample(7, 10_000_000, 10_000_000);
        Require(bridge.ReadTraffic() is null && History().Samples is
            [_, { Missing: true, Seconds: 2 }, { Missing: true, Seconds: 4 }], "Erster Zähler nach der Lücke ist nur ein Bezugspunkt.");

        // Nur 1 s mit 8/4 und 3 s mit 4/8 Mbit/s tragen zum Mittel der 10 Sekunden bei.
        Sample(10, 11_500_000, 13_000_000);
        var history = History();
        Require(history is { Seconds: 10, AverageUp: 5, AverageDown: 7 } &&
            history.Samples[^1] == new TrafficRate(4, 8, 3) &&
            bridge.ReadTraffic()?.Replace(',', '.') == "↑ 4.0 Mbit/s    ↓ 8.0 Mbit/s",
            "Zeitgewichtung bei ungleich langen Messlücken.");
        Sample(14, 11_500_000, 13_000_000);
        history = History();
        Require(history is { Seconds: 14, AverageUp: 2.5, AverageDown: 3.5 } &&
            history.Samples[^1] == new TrafficRate(0, 0, 4) &&
            bridge.ReadTraffic()?.Replace(',', '.') == "↑ 0.0 Mbit/s    ↓ 0.0 Mbit/s", "Echte Null nach Wiederanlauf.");

        // Beim Umbruch fällt zuletzt der gültige Leerlauf aus dem sichtbaren Fenster.
        for (int time = 15; time <= 28; time++) Gap(time);
        history = History();
        Require(history.Seconds == 18 && history.Samples.Length == 15 &&
            history.Samples[0] == new TrafficRate(0, 0, 4) && history.Samples.Skip(1).All(s => s.Missing),
            "Leerlauf und Lücken im Ringpuffer verwechselt.");
        Gap(29);
        history = History();
        Require(history is { Seconds: 15, AverageUp: 0, AverageDown: 0 } && history.Samples.Length == 15 &&
            history.Samples.All(s => s.Missing && s.Seconds == 1) && bridge.ReadTraffic() is null,
            "Vollständig fehlende Messreihe.");
        Sample(31, 12_000_000, 15_000_000);
        Require(bridge.ReadTraffic() is null && History().Samples[^1] is { Missing: true, Seconds: 2 },
            "Erster Bezugspunkt nach dem Umbruch.");
        Sample(32, 13_000_000, 15_250_000);
        history = History();
        Require(history is { Seconds: 16, AverageUp: 8, AverageDown: 2 } && history.Samples.Length == 15 &&
            history.Samples[^1] == new TrafficRate(8, 2, 1) &&
            bridge.ReadTraffic()?.Replace(',', '.') == "↑ 8.0 Mbit/s    ↓ 2.0 Mbit/s",
            "Neue Rate nach vollständig fehlender Messreihe.");
    }

    private static void CheckGapResets()
    {
        var bridge = new BridgeController();
        var sender = Guid.Parse("44444444-4444-4444-8444-444444444444");
        var other = Guid.Parse("55555555-5555-4555-8555-555555555555");
        long second = Stopwatch.Frequency;
        void Prepare()
        {
            bridge.ResetTraffic();
            bridge.RecordTraffic(sender, 0, 0, 0);
            bridge.RecordTraffic(sender, second, 100, 200);
            bridge.RecordTrafficGap(sender, 2 * second);
            Require(bridge.ReadHistory()?.Samples is [{ Missing: false }, { Missing: true }], "Testreihe fehlt.");
        }
        void ResetBy(Action action, string reason)
        {
            Prepare();
            action();
            Require(bridge.ReadHistory() is null && bridge.ReadTraffic() is null, $"Veralteter Verlauf bei {reason}.");
        }

        Prepare();
        bridge.RecordTraffic(sender, 12 * second, 101, 201);
        Require(bridge.ReadHistory()?.Samples is [_, _, { Missing: true, Seconds: 10 }],
            "Für die Zehn-Sekunden-Grenze zählt der letzte Messpunkt.");
        ResetBy(() => bridge.RecordTraffic(sender, 13 * second, 101, 201), "langer Pause vor gültiger Messung");
        ResetBy(() => bridge.RecordTrafficGap(sender, 13 * second), "langer Pause vor weiterer Lücke");
        ResetBy(() => bridge.RecordTraffic(other, 3 * second, 101, 201), "Senderwechsel nach Lücke");
        ResetBy(() => bridge.RecordTrafficGap(other, 3 * second), "Senderwechsel während Lücke");
        ResetBy(() => bridge.RecordTraffic(sender, 3 * second, 99, 201), "rückläufigem Sendezähler");
        ResetBy(() => bridge.RecordTraffic(sender, 3 * second, 101, 199), "rückläufigem Empfangszähler");
        ResetBy(bridge.ResetTraffic, "explizitem Zurücksetzen");
        bridge.RecordTraffic(sender, 3 * second, 101, 201);
        Require(bridge.ReadHistory() is null && bridge.ReadTraffic() is null, "Alter Bezugspunkt nach Reset.");
    }

    private readonly record struct Point(long Milliseconds, long Sent, long Received);
    private enum Expect { Accept, Ignore, Restart }

    private static void CheckIrregularSeries()
    {
        var bridge = new BridgeController();
        var sender = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var accepted = new List<Point>();
        long time = 0, sent = 1L << 33, received = 1L << 34;

        // Die Testfolge legt die gültigen Messpunkte ausdrücklich fest.
        // So übernimmt die Referenz keine Schwellenlogik aus dem Controller.
        void Add(int ms, int up, int down, Expect expected = Expect.Accept)
        {
            time += ms;
            sent += (long)ms * up;
            received += (long)ms * down;
            bridge.RecordTraffic(sender, time * Stopwatch.Frequency / 1000, sent, received);
            if (expected == Expect.Restart) accepted.Clear();
            if (expected != Expect.Ignore) accepted.Add(new(time, sent, received));
            Compare(bridge, accepted.TakeLast(16).ToArray(), time);
        }

        void WrapTwice()
        {
            for (int i = 1; i <= 37; i++)
                Add(251 + i * 7919 % 9748, i * 911 % 18001, i * 337 % 4011);
        }

        Add(0, 0, 0);
        WrapTwice();
        Add(249, 2500, 125, Expect.Ignore);
        Add(1, 0, 0); // Genau 250 ms ab dem letzten gültigen Punkt.
        Add(10_000, 0, 0);
        Add(10_001, 125, 250, Expect.Restart);
        WrapTwice();
        sender = Guid.Parse("22222222-2222-4222-8222-222222222222");
        Add(500, 300, 400, Expect.Restart);
        WrapTwice();
        sent = 0;
        Add(100, 0, 100, Expect.Restart); // Auch innerhalb einer kurzen Gegenprüfung.
        WrapTwice();
        received = 0;
        Add(500, 100, 0, Expect.Restart);
        WrapTwice();
        bridge.ResetTraffic();
        accepted.Clear();
        Compare(bridge, [], time);
        Add(500, 200, 300);
        Add(250, 400, 500);
    }

    private static void Compare(BridgeController bridge, Point[] points, long time)
    {
        // 125 Byte pro Millisekunde entsprechen 1 Mbit/s. Für das Mittel
        // genügen die beiden äußeren Zählerstände des sichtbaren Fensters.
        static TrafficRate Rate(Point a, Point b)
        {
            long ms = b.Milliseconds - a.Milliseconds;
            return new((b.Sent - a.Sent) / (125d * ms), (b.Received - a.Received) / (125d * ms), ms / 1000d);
        }

        static bool Near(double a, double b) => Math.Abs(a - b) < 1e-8;
        var history = bridge.ReadHistory();
        var text = bridge.ReadTraffic();
        if (points.Length < 2)
        {
            Require(history is null && text is null, $"Veraltete Daten bei {time} ms.");
            return;
        }
        if (history is null || history.Samples.Length != points.Length - 1)
            throw new InvalidOperationException($"Intervallzahl bei {time} ms.");
        for (int i = 0; i < history.Samples.Length; i++)
        {
            var actual = history.Samples[i];
            var expected = Rate(points[i], points[i + 1]);
            Require(!actual.Missing && Near(actual.Up, expected.Up) && Near(actual.Down, expected.Down) &&
                Near(actual.Seconds, expected.Seconds), $"Intervall {i} bei {time} ms.");
        }
        var mean = Rate(points[0], points[^1]);
        Require(Near(history.AverageUp, mean.Up) && Near(history.AverageDown, mean.Down) &&
            Near(history.Seconds, mean.Seconds), $"Zeitgewichtung bei {time} ms.");
        var last = Rate(points[^2], points[^1]);
        Require(text == $"↑ {last.Up:F1} Mbit/s    ↓ {last.Down:F1} Mbit/s", $"Aktuelle Rate bei {time} ms.");
    }

    private static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }
}

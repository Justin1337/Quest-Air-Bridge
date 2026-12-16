using System.Diagnostics;
using System.Net.NetworkInformation;
using AirBridge.Core;

// Nur lokale Zähler und Routennamen einer aktiven Schnittstelle lesen. Der Test sendet
// keine Pakete und misst weder die Funkleistung noch die Streaming-Latenz.
internal static class TrafficBenchmark
{
    internal static int Run()
    {
        try { return RunMeasurements(); }
        catch (Exception error)
        {
            // Keine lokalen Namen, Kennungen oder Pfade aus Ausnahmen protokollieren.
            Console.Error.WriteLine($"Messung abgebrochen ({error.GetType().Name}).");
            return 1;
        }
    }

    private static int RunMeasurements()
    {
        var nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            n.OperationalStatus == OperationalStatus.Up && n.Supports(NetworkInterfaceComponent.IPv4) &&
            n.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet);
        if (nic is null || !Guid.TryParse(nic.Id, out var expected)) return 2;
        var controller = new BridgeController();
        bool ByGuid() => controller.TryMeasureSender(expected, out var active) && active;
        bool Enumerate()
        {
            var match = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
                Guid.TryParse(n.Id, out var id) && id == expected && n.OperationalStatus == OperationalStatus.Up &&
                n.Supports(NetworkInterfaceComponent.IPv4));
            if (match is null) return false;
            controller.MeasureTraffic(match, expected);
            return true;
        }

        if (!Compare("Alle Adapter", Enumerate, "Gezielte Abfrage", ByGuid)) return 3;
        SimulateHistory(controller);

        // Beide Wege müssen bei jedem Aufruf denselben ursprünglichen Namen liefern.
        var name = nic.Name;
        if (string.IsNullOrWhiteSpace(name) ||
            nic.GetIPProperties().GetIPv4Properties()?.Index is not int index || index <= 0) return 4;
        uint route = (uint)index;
        bool ByList() => BridgeController.ReadRouteDetails(route, true, BridgeController.TryReadRouteAlias,
            NetworkInterface.GetAllNetworkInterfaces).Name == name;
        bool ByIndex()
        {
            var result = BridgeController.ReadRouteDetails(route, false, BridgeController.TryReadRouteAlias,
                NetworkInterface.GetAllNetworkInterfaces);
            return result.Adapters is null && result.Name == name;
        }
        return Compare("Routenname über Adapterliste", ByList, "Routenname über Index", ByIndex) ? 0 : 4;
    }

    private static bool Compare(string allLabel, Func<bool> enumerate, string directLabel, Func<bool> targeted)
    {
        // Methoden vorab ausführen. Die Messreihen abwechseln, um zeitliche
        // Schwankungen der Systemlast auf beide Verfahren zu verteilen.
        for (int i = 0; i < 10; i++) if (!enumerate() || !targeted()) return false;
        const int count = 101;
        var all = new long[count];
        var direct = new long[count];
        var allBytes = new long[count];
        var directBytes = new long[count];
        for (int i = 0; i < count; i++)
        {
            if ((i & 1) == 0) allBytes[i] = Measure(enumerate, out all[i]);
            directBytes[i] = Measure(targeted, out direct[i]);
            if ((i & 1) != 0) allBytes[i] = Measure(enumerate, out all[i]);
        }
        Print(allLabel, all, allBytes);
        Print(directLabel, direct, directBytes);
        return true;
    }

    // Die schnelle Abfrageschleife oben erfasst viele Intervalle unter 250 ms.
    // Den normalen Zwei-Sekunden-Takt mit Zeitstempeln gesondert durchspielen.
    private static void SimulateHistory(BridgeController controller)
    {
        var sender = Guid.NewGuid();
        long period = 2 * Stopwatch.Frequency;
        const int steps = 1800;
        controller.ResetTraffic();
        void Sample(int i) => controller.RecordTraffic(sender, i * period, i * 25_000_000L, i * 875_000L);
        Sample(0);
        for (int i = 1; i <= 16; i++) Sample(i);
        for (int hour = 0; hour < 8; hour++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            int start = 17 + hour * steps;
            for (int i = start; i < start + steps; i++) Sample(i);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (controller.ReadHistory() is not { Samples.Length: 15, AverageUp: 100,
                AverageDown: 3.5, Seconds: 30 })
                throw new InvalidOperationException("Verlauf abweichend.");
            Console.WriteLine($"Zeitstempelsimulation {hour + 1} h | 15 Intervalle | {bytes / steps} Byte/Messwert");
        }
        controller.ResetTraffic();
        if (controller.ReadHistory() is not null) throw new InvalidOperationException("Altdaten nach Stopp.");
    }

    private static long Measure(Func<bool> read, out long ticks)
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        if (!read()) throw new InvalidOperationException("Schnittstelle nicht mehr aktiv oder Messwerte nicht vergleichbar.");
        ticks = Stopwatch.GetTimestamp() - start;
        return GC.GetAllocatedBytesForCurrentThread() - bytes;
    }

    private static void Print(string label, long[] samples, long[] bytes)
    {
        Array.Sort(samples);
        Array.Sort(bytes);
        int median = samples.Length / 2;
        int p95 = (int)Math.Ceiling(samples.Length * 0.95) - 1;
        double us = 1_000_000.0 / Stopwatch.Frequency;
        Console.WriteLine($"{label} | n={samples.Length} | Median {us * samples[median]:F1} µs | " +
                          $"P95 {us * samples[p95]:F1} µs | .NET {bytes.Sum() / bytes.Length} Byte/Aufruf | " +
                          $"Median {bytes[median]} Byte | P95 {bytes[p95]} Byte");
    }
}

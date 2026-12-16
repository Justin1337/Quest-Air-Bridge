using System.Windows.Threading;

namespace AirBridge.App;

// Beim Anmelden ist Explorer manchmal erst nach der App bereit.
// Alle Aufrufe laufen auf dem UI-Thread. Im Normalbetrieb gibt es keinen Timer.
internal sealed class TrayRegistration(Func<bool> register, Action unavailable,
    Func<TimeSpan, Action, Action>? schedule = null) : IDisposable
{
    private static readonly int[] DelaysMs = [250, 500, 1000, 2000];
    private Action? _cancel;
    private int _attempt;
    private bool _disposed;

    internal bool Available { get; private set; }
    internal bool Waiting => _cancel != null;

    internal void Invalidate() => Available = false;

    internal void Start()
    {
        if (_disposed || Available || Waiting) return;
        if (register())
        {
            Available = true;
            _attempt = 0;
            return;
        }

        if (_attempt == DelaysMs.Length)
        {
            _attempt = 0;
            unavailable();
            return;
        }

        var delay = TimeSpan.FromMilliseconds(DelaysMs[_attempt++]);
        _cancel = (schedule ?? ScheduleOnce)(delay, Retry);
    }

    private void Retry()
    {
        _cancel = null;
        Start();
    }

    private static Action ScheduleOnce(TimeSpan delay, Action callback)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = delay };
        void Cancel()
        {
            timer.Stop();
            timer.Tick -= Tick;
        }
        void Tick(object? sender, EventArgs e)
        {
            Cancel();
            callback();
        }
        timer.Tick += Tick;
        timer.Start();
        return Cancel;
    }

    public void Dispose()
    {
        _disposed = true;
        Available = false;
        _cancel?.Invoke();
        _cancel = null;
    }
}

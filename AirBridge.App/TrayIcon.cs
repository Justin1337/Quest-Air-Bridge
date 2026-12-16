using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AirBridge.App;

internal sealed class TrayIcon : IDisposable
{
    private const int Callback = 0x8000 + 0x51; // WM_APP
    internal const ushort IconId = 1;
    private const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
    private const uint MessageFlag = 1, IconFlag = 2, TipFlag = 4, ShowTipFlag = 0x80;
    private readonly HwndSource? _source;
    private readonly int _taskbarCreated;
    private readonly Action<int, int> _showMenu;
    private readonly Action _restore;
    private readonly TrayRegistration _registration;
    private readonly DispatcherTimer _click = new(DispatcherPriority.Background);
    private NotifyData _data;
    private (int X, int Y) _point;
    private long _ignoreReleaseUntil;
    private bool _disposed, _added, _refreshPending;

    internal bool Available => _registration.Available;
    internal bool Waiting => _refreshPending || _registration.Waiting;

    internal TrayIcon(IntPtr window, Action<int, int> showMenu, Action restore, Action unavailable)
    {
        _showMenu = showMenu;
        _restore = restore;
        _registration = new TrayRegistration(Register, unavailable);
        _source = HwndSource.FromHwnd(window);
        if (_source is null || _source.IsDisposed || Environment.ProcessPath is not { } path) return;
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        if (_taskbarCreated == 0) return;
        _data = new NotifyData
        {
            Size = (uint)Marshal.SizeOf<NotifyData>(), Window = window, Id = IconId,
            CallbackMessage = Callback, Version = 4, Tip = "Quest Air Bridge"
        };
        if (ExtractIconExW(path, 0, IntPtr.Zero, out var icon, 1) != 1 || icon == IntPtr.Zero)
            return;
        try { _source.AddHook(WindowMessage); }
        catch (InvalidOperationException) { DestroyIcon(icon); return; }
        _data.Icon = icon;
        _click.Tick += ClickElapsed;
        _registration.Start();
    }

    internal void Update(string tooltip)
    {
        if (_disposed) return;
        // NOTIFYICONDATAW reserviert eines der 128 Zeichen für die Nullterminierung.
        if (tooltip.Length > 127) tooltip = tooltip[..(char.IsHighSurrogate(tooltip[126]) ? 126 : 127)];
        if (tooltip == _data.Tip) return;
        _data.Tip = tooltip;
        if (Available && !Notify(Modify, TipFlag | ShowTipFlag)) QueueRefresh();
    }

    private bool Notify(uint command, uint flags = 0)
    {
        _data.Flags = flags;
        return Shell_NotifyIconW(command, in _data);
    }

    private bool Register()
    {
        if (_disposed || _source is not { IsDisposed: false }) return false;
        if (_added) Notify(Delete);
        _added = Notify(Add, MessageFlag | IconFlag | TipFlag | ShowTipFlag);
        if (!_added) return false;
        if (Notify(SetVersion)) return true;
        Notify(Delete);
        _added = false;
        return false;
    }

    private void QueueRefresh()
    {
        _registration.Invalidate();
        // Mehrere Shell-Meldungen verlängern eine laufende Wartefolge nicht.
        if (Waiting || _disposed || _source is null) return;
        _refreshPending = true;
        _source.Dispatcher.InvokeAsync(() =>
        {
            _refreshPending = false;
            if (_disposed || _source.IsDisposed) return;
            _click.Stop();
            _registration.Start();
        });
    }

    internal enum Input { None, Left, Context, Keyboard, Restore }

    // NOTIFYICON_VERSION_4. Vorzeichen erhalten, auch auf Monitoren links/oben.
    internal static (Input Kind, int X, int Y) Decode(IntPtr wParam, IntPtr lParam)
    {
        var packed = unchecked((uint)lParam.ToInt64());
        if (packed >> 16 != IconId) return default;
        var kind = (packed & 0xffff) switch
        {
            0x0202 or 0x0400 => Input.Left,    // WM_LBUTTONUP, NIN_SELECT
            0x0203 => Input.Restore,           // WM_LBUTTONDBLCLK
            0x0205 or 0x007b => Input.Context, // WM_RBUTTONUP, WM_CONTEXTMENU
            0x0401 => Input.Keyboard,          // NIN_KEYSELECT
            _ => Input.None
        };
        var pos = wParam.ToInt64();
        return (kind, unchecked((short)pos), unchecked((short)(pos >> 16)));
    }

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_disposed) return IntPtr.Zero;
        if (message == _taskbarCreated) QueueRefresh();
        if (message != Callback || !Available) return IntPtr.Zero;
        handled = true;
        var input = Decode(wParam, lParam);
        if (input.Kind != Input.None)
            _source!.Dispatcher.InvokeAsync(() => HandleInput(input.Kind, input.X, input.Y));
        return IntPtr.Zero;
    }

    private void HandleInput(Input kind, int x, int y)
    {
        if (_disposed || !Available) return;
        if (kind == Input.Left && Environment.TickCount64 < _ignoreReleaseUntil) return;
        _click.Stop();
        if (kind == Input.Restore)
        {
            _ignoreReleaseUntil = Environment.TickCount64 + GetDoubleClickTime();
            _restore();
            return;
        }
        // WM_CONTEXTMENU garantiert keinen Punkt in wParam. Bei Tastaturbedienung
        // das Symbol selbst als Anker verwenden, unabhängig von der Mausposition.
        if (kind is Input.Context or Input.Keyboard)
        {
            var id = new IconIdentifier
            {
                Size = (uint)Marshal.SizeOf<IconIdentifier>(), Window = _data.Window, Id = IconId
            };
            if (Shell_NotifyIconGetRect(in id, out var rect) == 0)
                (x, y) = ((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
            else if (GetCursorPos(out var cursor)) (x, y) = (cursor.X, cursor.Y);
        }
        // Die Shell kann Klick und Auswahl für dieselbe Eingabe senden.
        // Nur beim Linksklick auf einen möglichen Doppelklick warten.
        _point = (x, y);
        _click.Interval = TimeSpan.FromMilliseconds(kind == Input.Left ? GetDoubleClickTime() : 35);
        _click.Start();
    }

    private void ClickElapsed(object? sender, EventArgs e)
    {
        _click.Stop();
        if (!_disposed && Available) _showMenu(_point.X, _point.Y);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _registration.Dispose();
        _click.Stop();
        _click.Tick -= ClickElapsed;
        if (_source is { IsDisposed: false } && _data.Icon != IntPtr.Zero)
            _source.RemoveHook(WindowMessage);
        if (_added) Notify(Delete);
        if (_data.Icon != IntPtr.Zero) DestroyIcon(_data.Icon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id, Flags, CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string? Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? Title;
        public uint InfoFlags;
        public Guid GuidItem;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconIdentifier { public uint Size; public IntPtr Window; public uint Id; public Guid GuidItem; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern bool Shell_NotifyIconW(uint command, in NotifyData data);
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int Shell_NotifyIconGetRect(in IconIdentifier id, out Rect bounds);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint ExtractIconExW(string file, int index, IntPtr large, out IntPtr small, uint count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegisterWindowMessageW(string message);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
}

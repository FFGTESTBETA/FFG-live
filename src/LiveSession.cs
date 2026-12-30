using System;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Forms;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using P = System.IntPtr;

internal static class Native
{
    [DllImport("user32.dll", SetLastError=true)] internal static extern bool RegisterHotKey(P h, int id, uint mod, int vk);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(P h, int id);
    [DllImport("user32.dll")] internal static extern P GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern P GetShellWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(P h, out Rect r);
    [DllImport("user32.dll")] internal static extern bool SetLayeredWindowAttributes(P h, uint key, byte alpha, int flags);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(P h, P after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool IsIconic(P h);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(P h);
    [DllImport("winmm.dll")] internal static extern uint timeBeginPeriod(uint n);
    [DllImport("winmm.dll")] internal static extern uint timeEndPeriod(uint n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(P h, int attr, out Rect r, int size);

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int x, y, r, b; }

    [StructLayout(LayoutKind.Sequential)]
    struct Msg { public P win; public uint msg; public P wp, lp; public uint time; public int x, y; public uint extra; }

    [DllImport("user32.dll")] static extern bool PeekMessage(out Msg m, P h, uint a, uint b, uint remove);

    internal static bool MessagesWaiting()
    {
        Msg msg;
        return PeekMessage(out msg, P.Zero, 0, 0, 0);
    }

    internal static Rectangle Bounds(P t)
    {
        Rect r;
        if (DwmGetWindowAttribute(t, 9, out r, Marshal.SizeOf(typeof(Rect))) != 0 && !GetWindowRect(t, out r))
            return Rectangle.Empty;
        return Rectangle.FromLTRB(r.x, r.y, r.r, r.b);
    }
}

// Transparent to input, opaque to the compositor. Never activate this window.
sealed class Overlay : Form
{
    public Overlay(Rectangle area)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        Bounds = area;
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x080800A0; // NOACTIVATE | LAYERED | TRANSPARENT | TOOLWINDOW
            return p;
        }
    }

    public void Reveal(Rectangle area)
    {
        Show();
        if (!Native.SetWindowPos(Handle, new P(-1), area.X, area.Y, area.Width, area.Height, 16))
            throw new InvalidOperationException("SetWindowPos");
    }
}

sealed class WindowStream : IDisposable
{
    Direct3D11CaptureFramePool pool;
    GraphicsCaptureSession session;
    GraphicsCaptureItem item;
    public Size Size { get; private set; }

    public void Select(P target)
    {
        var factory = (ItemFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
        Guid iid = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
        P ptr;
        Marshal.ThrowExceptionForHR(factory.CreateForWindow(target, ref iid, out ptr));
        try { item = (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(ptr); }
        finally { Marshal.Release(ptr); }
        Size = new Size(item.Size.Width, item.Size.Height);
        if (Size.Width < 32 || Size.Height < 32 || Size.Width > 7680 || Size.Height > 4320)
            throw new NotSupportedException("Window size");
    }

    public void Start(GraphicsEngine engine)
    {
        var format = engine.Hdr ? (DirectXPixelFormat)10 : DirectXPixelFormat.B8G8R8A8UIntNormalized;
        pool = Direct3D11CaptureFramePool.CreateFreeThreaded(engine.Gpu, format, 2, item.Size);
        session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = false;
        session.StartCapture();
    }

    public Direct3D11CaptureFrame Next()
    {
        // Drain at most one older frame. Never spin while the producer is running.
        var first = pool.TryGetNextFrame();
        if (first == null) return null;
        Direct3D11CaptureFrame next;
        try { next = pool.TryGetNextFrame(); }
        catch { first.Dispose(); throw; }
        if (next == null) return first;
        first.Dispose();
        return next;
    }

    public void Dispose()
    {
        try { if (session != null) session.Dispose(); }
        finally
        {
            if (pool != null) pool.Dispose();
            session = null;
            pool = null;
            item = null;
        }
    }
}

// Present the earlier frame on arrival of the later one. Only the remaining
// time up to the estimated next capture can be spent on intermediate phases.
sealed class Schedule
{
    readonly int multiplier;
    readonly int cap;
    int steps, next;
    double begin, period, lastSource;
    public int Inputs, Presents, Skipped;

    public Schedule(int factor, int outputLimit, double initialPeriod)
    {
        multiplier = factor;
        cap = outputLimit;
        period = initialPeriod;
    }

    public bool NeedsReset(double now)
    {
        return Inputs == 0 || now - begin > Math.Max(100, period * 3);
    }

    public void Push(double now, double source)
    {
        double gap = source - lastSource;
        if (Inputs > 0 && gap > 2 && gap < 150)
            period = Inputs == 1 ? gap : .8 * period + .2 * gap;
        Skipped += Math.Max(0, steps - next);
        steps = multiplier;
        if (cap > 0)
            steps = Math.Max(1, Math.Min(steps, (int)Math.Floor(period * cap / 1000 + .12)));
        lastSource = source;
        begin = now;
        next = 0;
        Inputs++;
    }

    public bool Due(double now, out float fraction)
    {
        fraction = 0;
        if (next >= steps) return false;
        int phase = Math.Min(steps - 1, (int)((now - begin) * steps / period));
        if (phase < next) return false;
        Skipped += phase - next;
        next = phase + 1;
        fraction = (float)phase / steps;
        return true;
    }
}

sealed class LiveSession : IDisposable
{
    readonly P target;
    readonly WindowStream stream = new WindowStream();
    readonly Stopwatch clock = new Stopwatch();
    readonly GraphicsEngine engine;
    readonly int factor, limit;
    Overlay layer;
    Rectangle original, area;
    Schedule timing;
    double last, poll;
    bool precision, visible;

    public LiveSession(P hwnd, GraphicsEngine graphics, int multiplier, int limitHz)
    {
        target = hwnd;
        engine = graphics;
        factor = multiplier;
        limit = limitHz;
    }

    public int Brightness { set { engine.Brightness = value; } }
    public bool Compare { set { engine.Compare = value; } }
    public int Inputs { get { return timing == null ? 0 : timing.Inputs; } }
    public int Presents { get { return timing == null ? 0 : timing.Presents; } }
    public double Seconds { get { return clock.Elapsed.TotalSeconds; } }

    public void Start()
    {
        original = Native.Bounds(target);
        stream.Select(target);
        area = new Rectangle(original.Location, stream.Size);
        layer = new Overlay(area);
        if (!Native.SetLayeredWindowAttributes(layer.Handle, 0, 255, 2))
            throw new InvalidOperationException("Layered window");
        engine.Init(layer.Handle, area.Width, area.Height);
        if (Native.GetForegroundWindow() != target) throw new InvalidOperationException("Focus changed");
        stream.Start(engine);
        timing = new Schedule(factor, limit, 1000.0 / 60);
        precision = Native.timeBeginPeriod(1) == 0;
        clock.Start();
    }

    public bool Tick()
    {
        double now = clock.Elapsed.TotalMilliseconds;
        if (now - poll >= 40 || !visible)
        {
            poll = now;
            if (Native.GetForegroundWindow() != target || Native.IsIconic(target) ||
                !Native.IsWindowVisible(target) || Native.Bounds(target) != original) return false;
        }
        if (now - last > 2500) throw new TimeoutException();
        using (var frame = stream.Next())
        {
            if (frame != null)
            {
                if (frame.ContentSize.Width != area.Width || frame.ContentSize.Height != area.Height)
                    return false;
                engine.Input(frame.Surface, timing.NeedsReset(now));
                timing.Push(now, frame.SystemRelativeTime.TotalMilliseconds);
                last = now;
                if (!visible)
                {
                    if (Native.GetForegroundWindow() != target) return false;
                    layer.Reveal(area);
                    visible = true;
                }
            }
        }
        float phase;
        if (timing.Due(now, out phase) && engine.PresentFrame(phase)) timing.Presents++;
        return true;
    }

    public void Dispose()
    {
        clock.Stop();
        if (precision) Native.timeEndPeriod(1);
        precision = false;
        if (layer != null) layer.Hide();
        try { stream.Dispose(); }
        finally
        {
            try { engine.Dispose(); }
            finally { if (layer != null) layer.Dispose(); }
        }
    }
}


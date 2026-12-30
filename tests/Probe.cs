using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using P = System.IntPtr;

// Readback is isolated from live capture. Only generated test patterns
// are mapped to CPU memory in the quality checks.
sealed partial class GraphicsEngine
{
    [StructLayout(LayoutKind.Sequential)]
    struct Mapped { public P data; public int row, depth; }
    delegate int Map(P c, P src, int sub, int type, int flags, out Mapped v);
    delegate void Unmap(P c, P src, int sub);

    internal byte[] ReadSynthetic(float phase)
    {
        if (Hdr) throw new InvalidOperationException();
        Render(phase);
        P dest = P.Zero, back = P.Zero;
        var t = new Tex {
            w = (uint)w, h = (uint)h, mips = 1, array = 1, fmt = 87, samples = 1,
            usage = 3, cpu = 131072
        };
        try
        {
            Check(Fn<CreateTex>(dev, 5)(dev, ref t, P.Zero, out dest));
            Guid id = TextureId;
            Check(Fn<GetBuffer>(swap, 9)(swap, 0, ref id, out back));
            Fn<Copy>(ctx, 47)(ctx, dest, back);
            Mapped v;
            Check(Fn<Map>(ctx, 14)(ctx, dest, 0, 1, 0, out v));
            try
            {
                byte[] data = new byte[w*h*4];
                for (int y=0; y<h; y++) Marshal.Copy(v.data+y*v.row, data, y*w*4, w*4);
                return data;
            }
            finally { Fn<Unmap>(ctx, 15)(ctx, dest, 0); }
        }
        finally { Release(ref back); Release(ref dest); }
    }
}

static class Verification
{
    const int W = 640, H = 360;
    static readonly StringBuilder Log = new StringBuilder();

    static void Require(bool good, string why)
    {
        if (!good) throw new Exception(why);
    }

    static byte[] Scene(int n, int test)
    {
        byte[] z = new byte[W*H*4];
        for (int y=0; y<H; y++)
        for (int x=0; x<W; x++)
        {
            int j = (y*W+x)*4;
            int u = x+1000-n*(test == 0 ? 2 : 0);
            int v = y+200-n*(test == 3 ? 3 : 0);
            int color = ((u/31*41+v/21*27)%180)+30;
            if (test == 1 && (x-290-n*4)*(x-290-n*4)+(y-180)*(y-180)<4900) color = 255;
            if (test == 2) color = n>2 ? 230 : 15;
            if (Math.Abs(x-320)<2 || Math.Abs(y-180)<2) color = 0;
            z[j] = z[j+1] = z[j+2] = (byte)color;
            z[j+3] = 255;
        }
        return z;
    }

    static void TestTiming()
    {
        foreach (int factor in new [] { 2,3,4,20 })
        {
            var schedule = new Schedule(factor,0,40);
            float p;
            schedule.Push(0,0);
            for (int i=0; i<factor; i++)
            {
                double now = i*40.0/factor + .01;
                Require(schedule.Due(now,out p) && Math.Abs(p-(float)i/factor)<.00001,"phase order");
                Require(!schedule.Due(now,out p),"duplicate phase");
            }
        }
        var cap = new Schedule(20,120,1000.0/60);
        cap.Push(0,0);
        float phase;
        Require(cap.Due(0,out phase) && cap.Due(10,out phase) && phase == .5f &&
                !cap.Due(15,out phase),"ceiling");
        var late = new Schedule(4,0,40);
        late.Push(0,0);
        Require(late.Due(0,out phase) && late.Due(31,out phase) && phase == .75f &&
                late.Skipped == 2 && late.NeedsReset(600),"late phase");
        Log.AppendLine("PASS  Scheduler: 2x, 3x, 4x, 20x, ceiling, stale phases and stalls");
    }

    static void Quality(Form surface, int profile)
    {
        using (var engine = new GraphicsEngine { Profile = profile })
        {
            engine.Init(surface.Handle,W,H);
            Log.AppendLine(new [] {"Light", "Balanced", "Detail"}[profile]);
            for (int i=0; i<4; i++)
            {
                byte[] a = Scene(0,i);
                engine.Synthetic(a,true);
                engine.Synthetic(Scene(4,i),false);
                long error = 0, hold = 0, hud = 0, large = 0;
                for (int k=1; k<4; k++)
                {
                    byte[] r = engine.ReadSynthetic(k*.25f), s = Scene(k,i);
                    for (int j=0; j<r.Length; j+=4)
                    {
                        int e = Math.Abs(r[j]-s[j]);
                        hold += Math.Abs(a[j]-s[j]);
                        error += e;
                        if (s[j] == 0) hud += e;
                        if (e>40) large++;
                    }
                }
                double total = W*H*3.0;
                Log.AppendFormat(CultureInfo.InvariantCulture,
                    "  {0,-10} MAE {1:F4}   hold {2:F4}   >40 {3}   HUD sum {4}\r\n",
                    new []{"pan","disk","cut","vertical"}[i],error/total,hold/total,large,hud);
                Require(error < hold && error / total < 10, "synthetic interpolation regression");
            }
            var rgb = Scene(0,1);
            for (int i=0; i<rgb.Length; i+=4) { rgb[i]=17; rgb[i+2]=239; }
            engine.Synthetic(rgb,true);
            engine.Compare = true;
            engine.Brightness = 80;
            byte[] split = engine.ReadSynthetic(.5f);
            for (int j=0; j<rgb.Length; j++)
            {
                if (j%4 == 3) continue;
                double expected = rgb[j]*(j/4%W<W/2 ? 1 : .8);
                Require(Math.Abs(split[j]-expected)<=1,"split brightness");
            }
            engine.Compare = false;
            engine.Brightness = 100;
            byte[] unchanged = engine.ReadSynthetic(0);
            for (int i=0;i<rgb.Length;i++) Require(unchanged[i] == rgb[i],"original color mismatch");
            for (int i=0;i<20;i++) engine.PresentFrame(i/20f);
            Log.AppendLine("  PASS  Static RGB, split gain and 20 render calls");
        }
    }

    // The only capture target of this diagnostic is its own test form.
    static void CheckCapture(Form source)
    {
        source.Show();
        source.Refresh();
        var timer = Stopwatch.StartNew();
        using (var engine = new GraphicsEngine())
        using (var stream = new WindowStream())
        using (var output = new Form())
        {
            stream.Select(source.Handle);
            engine.Init(output.Handle,stream.Size.Width,stream.Size.Height);
            stream.Start(engine);
            int count = 0;
            while (count<5 && timer.ElapsedMilliseconds < 4500)
            {
                source.BackColor = Color.FromArgb(25+count*7,60,90);
                source.Refresh();
                Application.DoEvents();
                using (var frame = stream.Next())
                {
                    if (frame != null)
                    {
                        engine.Input(frame.Surface, count==0);
                        engine.PresentFrame(.5f);
                        ++count;
                    }
                }
                Thread.Sleep(20);
            }
            Require(count==5, "Capture timed out");
            Log.AppendLine("PASS  Five frames from the test window. No game tested.");
        }
    }

    public static int UiTest()
    {
        try
        {
            using (var form = new Dashboard(false,null))
            {
                Exception problem = null;
                form.Shown += delegate {
                    form.BeginInvoke((Action)delegate {
                        try { form.ExerciseUi(); }
                        catch (Exception ex) { problem = ex; }
                        finally { form.Close(); }
                    });
                };
                Application.Run(form);
                if (problem != null) throw problem;
                if (form.KeyError != 0) Log.AppendLine("SKIP  Global hotkeys. Windows error " + form.KeyError);
                else Log.AppendLine("PASS  Shortcut registration and stop dispatch");
            }
            Log.AppendLine("PASS  Dashboard, countdown cancellation, demo drawing and stop");
        }
        catch (Exception ex) { Log.AppendLine("FAIL  " + ex.Message); }
        try { File.WriteAllText("FFG-ui-test.txt",Log.ToString(),Encoding.UTF8); }
        catch { return 2; }
        return !Log.ToString().Contains("FAIL") ? 0 : 1;
    }

    public static int Run(bool capture)
    {
        int exit = 0;
        try
        {
            Log.AppendLine("FFG Live 4.0 beta 1");
            using (var surface = new Form { ClientSize = new Size(W,H), Text = "FFG Live | Test" })
            {
                if (capture) CheckCapture(surface);
                else
                {
                    TestTiming();
                    for (int i=0;i<3;i++) Quality(surface,i);
                    using (var hdr = new GraphicsEngine { Hdr = true })
                    {
                        hdr.Init(surface.Handle,W,H);
                        Log.AppendLine("PASS  FP16 initialization only");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.AppendLine("FAIL  " + ex.GetType().Name + "  0x" + ex.HResult.ToString("X8"));
            Log.AppendLine(ex.Message);
            exit = 1;
        }
        try
        {
            string path = capture ? "FFG-capture-test.txt" : "FFG-self-test.txt";
            File.WriteAllText(path,Log.ToString(),Encoding.UTF8);
        }
        catch { return 2; }
        return exit;
    }
}


using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A deterministic scrolling test chart. The two halves share a source clock.
sealed class Demo : Form
{
    const int W = 800, H = 400;
    readonly GraphicsEngine engine;
    readonly Stopwatch clock = new Stopwatch();
    readonly Schedule timing;
    readonly bool it;
    readonly byte[] image = new byte[W * H * 4], field = new byte[W * H * 4];
    int last = -1;
    double nextTitle;
    bool started;
    internal int FrameCount { get { return timing.Inputs; } }
    public bool Compare { set { engine.Compare = value; } }
    public int Brightness { set { engine.Brightness = value; } }

    public Demo(GraphicsEngine graphics, int factor, int limit, bool italian)
    {
        engine = graphics;
        it = italian;
        timing = new Schedule(factor, limit, 1000.0 / 30);
        Text = "FFG Live   /   SDR";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(W,H);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) Close();
            if (e.KeyCode == Keys.Space) engine.Compare = !engine.Compare;
        };
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        using (Bitmap map = new Bitmap(W,H,PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(map))
            using (var sky = new LinearGradientBrush(new Rectangle(0,0,W,H),
                      Color.FromArgb(21,27,64),Color.FromArgb(236,118,83),90f))
            using (var tower = new SolidBrush(Color.FromArgb(25,31,53)))
            using (var light = new SolidBrush(Color.FromArgb(158,194,228)))
            using (var lane = new SolidBrush(Color.FromArgb(194,249,102)))
            {
                g.FillRectangle(sky,0,0,W,H);
                g.FillEllipse(Brushes.PeachPuff,485,62,136,136);
                var rng = new Random(188);
                for (int i=0; i<W; i+=32)
                {
                    int y = rng.Next(95,249);
                    g.FillRectangle(tower,i,y,32,H-y);
                    for (int j=y+10; j<276; j+=13)
                        if (rng.Next(3)>0) g.FillRectangle(light,i+5,j,13,3);
                }
                g.FillRectangle(Brushes.Black,0,282,W,118);
                g.FillRectangle(lane,0,282,W,4);
                for (int i=0; i<W; i+=100) g.FillRectangle(Brushes.White,i+4,348,54,6);
            }
            BitmapData data = map.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(data.Scan0, field, 0, field.Length);
            map.UnlockBits(data);
        }
        engine.Compare = true;
        engine.Init(Handle,W,H);
        started = true;
        clock.Start();
    }

    public void Tick()
    {
        if (!started || WindowState == FormWindowState.Minimized) return;
        double now = clock.Elapsed.TotalMilliseconds;
        int n = (int)(now * .03);
        if (n != last)
        {
            for (int y=0; y<H; y++)
            {
                int offset = ((y < 282 ? 4 : 12) * n % W) * 4;
                int row = y*W*4, kept = W*4-offset;
                Buffer.BlockCopy(field,row+offset,image,row,kept);
                Buffer.BlockCopy(field,row,image,row+kept,offset);
            }
            engine.Synthetic(image,n != last+1 || last < 0);
            timing.Push(now,n*1000.0/30);
            last = n;
        }
        float phase;
        if (timing.Due(now,out phase) && engine.PresentFrame(phase)) timing.Presents++;
        if (now >= nextTitle)
        {
            nextTitle = now + 800;
            Text = (engine.Compare ? (it ? "Sinistra 30 FPS   |   Destra FFG" : "Left 30 FPS   |   Right FFG") : "FFG Live") +
                (it ? "    •    Spazio per confrontare    •    Esc per uscire" : "    •    Space to compare    •    Esc to close");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            started = false;
            engine.Dispose();
        }
        base.Dispose(disposing);
    }
}

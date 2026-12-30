using System;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using P = System.IntPtr;

[assembly: AssemblyTitle("FFG Live")]
[assembly: AssemblyProduct("FFG Live")]
[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyInformationalVersion("4.0.0-beta.1")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

sealed class MenuChoice : Button
{
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    public int SelectedIndex { get; private set; }
    public string Selection { get; private set; }
    public event EventHandler Changed;

    public void LoadChoices(string[] items, int selected)
    {
        BackColor = Color.FromArgb(44,55,69);
        ForeColor = Color.White;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        TextAlign = ContentAlignment.MiddleLeft;
        Padding = new Padding(6,0,0,0);
        Cursor = Cursors.Hand;
        for (int i=0; i<items.Length; ++i)
        {
            int index = i;
            menu.Items.Add(items[i],null,delegate { Pick(index); });
        }
        Click += delegate { menu.Show(this, 0, Height); };
        Pick(selected);
    }

    void Pick(int index)
    {
        SelectedIndex = index;
        Text = Selection = menu.Items[index].Text;
        foreach (ToolStripMenuItem option in menu.Items) option.Checked = option.Text == Selection;
        if (Changed != null) Changed(this,EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int x = Width - 19, y = Height / 2;
        e.Graphics.FillPolygon(Brushes.White, new [] {
            new Point(x-4,y-2), new Point(x+4,y-2), new Point(x,y+3) });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) menu.Dispose();
        base.Dispose(disposing);
    }
}

sealed class Dashboard : Form
{
    static readonly Color Canvas = Color.FromArgb(14, 18, 24);
    static readonly Color Plate = Color.FromArgb(25, 32, 41);
    static readonly Color TextHi = Color.FromArgb(244, 247, 250);
    static readonly Color Sub = Color.FromArgb(179, 192, 208);
    static readonly Color Lime = Color.FromArgb(185, 248, 99);
    readonly bool it;
    readonly string preview;
    readonly Button[] factors = new Button[4];
    readonly MenuChoice profile = new MenuChoice(), limit = new MenuChoice();
    readonly CheckBox hdr = new CheckBox(), split = new CheckBox();
    readonly TrackBar gain = new TrackBar();
    readonly Label state, hint, level, summary, startKey, stopKey, startText, stopText, gainKeys;
    readonly Button demoButton;
    LiveSession live;
    Demo demo;
    int factor = 2;
    bool keys, closing, busy;
    internal int KeyError { get; private set; }
    readonly System.Windows.Forms.Timer countdown = new System.Windows.Forms.Timer { Interval = 200 };
    readonly System.Diagnostics.Stopwatch delay = new System.Diagnostics.Stopwatch();
    Button delayed, stop;
    string T(string en, string italian) { return it ? italian : en; }

    Label Caption(Control parent, string s, int x, int y, int w, int h, int size, Color ink, bool bold)
    {
        var label = new Label {
            Text = s, ForeColor = ink, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel),
            UseMnemonic = false, AutoEllipsis = true
        };
        label.SetBounds(x, y, w, h);
        parent.Controls.Add(label);
        return label;
    }

    Panel Card(int x, int y, int w, int h)
    {
        var panel = new Panel { BackColor = Plate };
        panel.SetBounds(x, y, w, h);
        Controls.Add(panel);
        return panel;
    }

    Button ActionButton(Control parent, string s, int x, int y, int w, int h)
    {
        var b = new Button {
            Text = s, ForeColor = TextHi, BackColor = Color.FromArgb(44,55,69),
            FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel)
        };
        b.FlatAppearance.BorderSize = 0;
        b.SetBounds(x, y, w, h);
        parent.Controls.Add(b);
        return b;
    }

    void Options(Control parent, MenuChoice box, string name, string[] items, int x, int width, int selected)
    {
        Caption(parent, name, x, 111, width, 24, 13, Sub, true);
        box.AccessibleName = name;
        box.LoadChoices(items, selected);
        box.SetBounds(x, 138, width, 36);
        parent.Controls.Add(box);
    }

    void Choose(int n)
    {
        factor = n;
        for (int i = 0; i < factors.Length; ++i)
        {
            var b = factors[i];
            bool current = (int)b.Tag == n;
            b.BackColor = current ? Lime : Color.FromArgb(44,55,69);
            b.ForeColor = current ? Canvas : TextHi;
            b.AccessibleDescription = current ? T("Selected", "Selezionato") : "";
        }
        Describe();
    }

    void Describe()
    {
        if (hint == null) return;
        hint.Text = factor == 20
            ? T("20× is a stress test. Late phases are skipped.", "20× è una prova estrema. Le fasi in ritardo saltano.")
            : profile.SelectedIndex == 0
            ? T("Larger tiles save GPU time at the cost of precision.", "Blocchi più grandi per usare meno GPU.")
            : profile.SelectedIndex == 2
            ? T("Subpixel motion and a wider vertical search.", "Movimento subpixel e ricerca verticale estesa.")
            : T("Start at 2× with a stable 30 or 60 FPS.", "Parti da 2× con 30 o 60 FPS stabili.");
    }

    public Dashboard(bool italian, string export)
    {
        it = italian;
        preview = export;
        AutoScaleMode = AutoScaleMode.None;
        Text = "FFG Live   /   4.0 beta";
        ClientSize = new Size(752, 578);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        Font = new Font("Segoe UI", 15, FontStyle.Regular, GraphicsUnit.Pixel);
        ForeColor = TextHi;
        BackColor = Canvas;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var mark = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom };
        mark.SetBounds(18, 16, 54, 54);
        Controls.Add(mark);
        Caption(this, "FFG Live", 74, 15, 172, 52, 30, TextHi, true);
        Caption(this, "4.0   BETA", 244, 26, 116, 32, 13, Lime, true);
        state = Caption(this, T("Ready", "Pronto"), 370, 23, 243, 36, 15, Lime, true);
        state.TextAlign = ContentAlignment.MiddleRight;
        var language = ActionButton(this, it ? "English" : "Italiano", 631, 23, 95, 36);
        language.Click += delegate {
            if (live != null || demo != null || delay.IsRunning) return;
            Program.Switch = true;
            Close();
        };

        Panel main = Card(26, 86, 419, 222);
        Caption(main, T("FRAME MULTIPLIER", "MOLTIPLICATORE"), 18, 12, 365, 26, 13, Sub, true);
        int[] values = { 2, 3, 4, 20 };
        for (int i = 0; i < values.Length; ++i)
        {
            int v = values[i];
            var b = ActionButton(main, v == 20 ? "20×  MEME" : v + "×", 20 + i * 87, 47, i == 3 ? 118 : 78, 47);
            b.Tag = v;
            b.Click += delegate { Choose(v); };
            factors[i] = b;
        }
        Options(main, profile, T("Motion search", "Movimento"),
            new [] { T("Light", "Leggero"), T("Balanced", "Bilanciato"), T("Detail", "Dettaglio") }, 20, 169, 1);
        Options(main, limit, T("Target ceiling", "Limite obiettivo"),
            new [] { T("No cap", "Nessun limite"), "60", "90", "120", "144", "165", "180", "240", "360" }, 205, 193, 0);
        hint = Caption(main, "", 18, 177, 392, 34, 13, Sub, false);
        profile.Changed += delegate { Describe(); };
        Choose(2);

        Panel color = Card(459, 86, 267, 222);
        Caption(color, T("DISPLAY", "IMMAGINE"), 17, 12, 220, 26, 13, Sub, true);
        split.Text = T("Split comparison", "Confronto a metà");
        hdr.Text = T("HDR   /   experimental", "HDR   /   sperimentale");
        split.SetBounds(20, 42, 233, 29);
        hdr.SetBounds(20, 73, 233, 29);
        color.Controls.Add(split);
        color.Controls.Add(hdr);
        split.CheckedChanged += delegate {
            if (live != null) live.Compare = split.Checked;
            if (demo != null) demo.Compare = split.Checked;
        };
        level = Caption(color, "", 16, 111, 159, 32, 14, TextHi, true);
        var reset = ActionButton(color, "100%", 180, 111, 65, 32);
        reset.Click += delegate { gain.Value = 100; };
        gain.SetBounds(10, 149, 246, 40);
        gain.Minimum = 40;
        gain.Maximum = 110;
        gain.Value = 100;
        gain.TickFrequency = 10;
        gain.AccessibleName = T("Brightness", "Luminosità");
        gain.ValueChanged += delegate { ApplyBrightness(); };
        color.Controls.Add(gain);
        ApplyBrightness();
        gainKeys = Caption(color, "Ctrl + F6   −     /     Ctrl + F7   +", 18, 184, 232, 25, 13, Sub, false);

        var controls = Card(26, 321, 700, 120);
        Caption(controls, T("In a windowed or borderless game", "Nel gioco in finestra o senza bordi"), 18, 8, 661, 32, 18, TextHi, true);
        startKey = Caption(controls, "Ctrl + F8", 18, 45, 93, 26, 15, Lime, true);
        startText = Caption(controls, T("Start on the active window", "Avvia nella finestra attiva"), 115, 45, 268, 26, 14, TextHi, false);
        stopKey = Caption(controls, "Ctrl + F9", 396, 45, 93, 26, 15, Lime, true);
        stopText = Caption(controls, T("Stop overlay", "Ferma overlay"), 490, 45, 183, 26, 14, TextHi, false);
        Caption(controls, T("Alt + Tab stops capture. Interpolation adds delay. Try a single-player game first.",
            "Alt + Tab ferma la cattura. L’interpolazione aggiunge ritardo. Prova prima in singolo."), 18, 78, 665, 27, 14, Sub, false);
        demoButton = ActionButton(this, T("Run demo", "Prova demo"), 26, 458, 153, 45);
        demoButton.BackColor = Lime;
        demoButton.ForeColor = Canvas;
        demoButton.Click += delegate { if (demo == null) StartDemo(); else demo.Close(); };
        delayed = ActionButton(this, T("Start in 5 s", "Avvia tra 5 s"), 190, 458, 146, 45);
        delayed.Click += delegate { Arm(); };
        countdown.Tick += Countdown;
        stop = ActionButton(this, T("Stop", "Ferma"), 347, 458, 103, 45);
        stop.Click += delegate { End(); };
        Caption(this, "DIRECT3D 11   /   WINDOWS", 458, 462, 268, 36, 13, Sub, true).TextAlign = ContentAlignment.MiddleRight;
        summary = Caption(this, T("Local processing. No video saved.", "Elaborazione locale. Nessun video salvato."), 24, 511, 706, 56, 14, Sub, false);

        float scale;
        using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
        var area = Screen.FromControl(this).WorkingArea;
        scale = Math.Min(scale, Math.Min((area.Width - 32f) / 752f, (area.Height - 72f) / 578f));
        if (scale > .5f && Math.Abs(scale - 1f) > .01f)
        {
            Scale(new SizeF(scale, scale));
            ScaleText(this, scale);
        }
        Shown += OnReady;
        Application.Idle += OnIdle;
    }

    static void ScaleText(Control control, float scale)
    {
        foreach (Control child in control.Controls) ScaleText(child, scale);
        control.Font = new Font(control.Font.FontFamily, control.Font.Size * scale, control.Font.Style, GraphicsUnit.Pixel);
    }

    void OnReady(object sender, EventArgs e)
    {
        if (preview != null)
        {
            using (var image = new Bitmap(Width, Height))
            {
                DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
                image.Save(preview, System.Drawing.Imaging.ImageFormat.Png);
            }
            Close();
            return;
        }
        keys = Native.RegisterHotKey(Handle, 1, 0x4002, 119) && Native.RegisterHotKey(Handle, 2, 0x4002, 120);
        if (!keys)
        {
            KeyError = Marshal.GetLastWin32Error();
            ReleaseKeys();
            startKey.Text = T("5 s delay", "Attesa 5 s");
            startText.Text = T("Switch to your game", "Passa al gioco");
            stopKey.Text = "Alt + Tab";
            stopText.Text = T("Stop overlay", "Ferma overlay");
            gainKeys.Text = T("Use slider before starting", "Regola prima di avviare");
            state.Text = T("Shortcuts unavailable", "Tasti occupati");
            summary.Text = T("Global shortcuts unavailable. Use Start in 5 s, then switch to your game. Alt + Tab stops capture.",
                "Scorciatoie non disponibili. Usa Avvia tra 5 s e passa al gioco. Alt + Tab ferma la cattura.");
        }
    }

    void ReleaseKeys()
    {
        for (int i = 1; i <= 5; i++) Native.UnregisterHotKey(Handle, i);
    }

    void ApplyBrightness()
    {
        level.Text = T("Brightness ", "Luminosità ") + gain.Value + "%";
        if (live != null) live.Brightness = gain.Value;
        if (demo != null) demo.Brightness = gain.Value;
    }

    int Limit { get { return limit.SelectedIndex == 0 ? 0 : Int32.Parse(limit.Selection); } }

    GraphicsEngine CreateEngine(bool useHdr)
    {
        return new GraphicsEngine { Profile = profile.SelectedIndex, Brightness = gain.Value,
            Hdr = useHdr, Compare = split.Checked };
    }

    void Arm()
    {
        if (live != null || demo != null || delay.IsRunning) return;
        delay.Restart();
        countdown.Start();
        state.Text = T("Starting in 5 s", "Avvio tra 5 s");
        summary.Text = T("Switch to your game. FFG will capture the foreground window. Press Stop to cancel.",
                         "Passa al gioco. FFG catturerà la finestra in primo piano. Premi Ferma per annullare.");
    }

    void Disarm()
    {
        countdown.Stop();
        delay.Reset();
        state.Text = T("Ready", "Pronto");
    }

    void Countdown(object sender, EventArgs e)
    {
        double seconds = 5 - delay.Elapsed.TotalSeconds;
        if (seconds > 0)
        {
            state.Text = T("Starting in ", "Avvio tra ") + Math.Ceiling(seconds) + " s";
            return;
        }
        Disarm();
        try { Begin(); } catch (Exception ex) { Fail(ex); }
    }

    void StartDemo()
    {
        if (live != null || delay.IsRunning) return;
        demo = new Demo(CreateEngine(false), factor, Limit, it);
        demo.FormClosed += delegate {
            demo = null;
            demoButton.Text = T("Run demo", "Prova demo");
            state.Text = T("Stopped", "Fermo");
        };
        demoButton.Text = T("Close demo", "Chiudi demo");
        state.Text = T("SDR demo", "Demo SDR");
        summary.Text = T("Demo uses the current multiplier and profile. Reopen to apply changes.",
                         "La demo usa il profilo e il moltiplicatore selezionati all’avvio. Riaprila per cambiarli.");
        try { demo.Show(); }
        catch (Exception ex)
        {
            if (demo != null) demo.Dispose();
            demo = null;
            demoButton.Text = T("Run demo", "Prova demo");
            Fail(ex);
        }
    }

    void Begin()
    {
        P window = Native.GetForegroundWindow();
        if (demo != null || window == P.Zero || window == Handle || window == Native.GetShellWindow() ||
            !Native.IsWindowVisible(window) || Native.IsIconic(window))
        {
            summary.Text = T("Close the demo, switch to the game and press Ctrl + F8.",
                "Chiudi la demo, passa al gioco e premi Ctrl + F8.");
            return;
        }
        live = new LiveSession(window, CreateEngine(hdr.Checked), factor, Limit);
        live.Start();
        state.Text = T("Overlay active", "Overlay attivo");
        if (!keys) return;
        bool extra = Native.RegisterHotKey(Handle, 3, 0x4002, 117);
        extra &= Native.RegisterHotKey(Handle, 4, 0x4002, 118);
        extra &= Native.RegisterHotKey(Handle, 5, 0x4002, 116);
        summary.Text = extra ? T("Ctrl + F5 toggles split comparison.", "Ctrl + F5 attiva o disattiva il confronto.")
            : T("Some optional shortcuts are busy.", "Alcuni comandi opzionali sono occupati.");
    }

    // Test only our own form and the real WM_HOTKEY dispatch path. This
    // neither synthesizes keyboard input nor starts a window capture.
    internal void ExerciseUi()
    {
        delayed.PerformClick();
        if (!delay.IsRunning) throw new Exception("Delay did not start.");
        stop.PerformClick();
        if (delay.IsRunning) throw new Exception("Delay did not cancel.");
        Choose(3);
        demoButton.PerformClick();
        if (demo == null) throw new Exception("Could not start demo: " + summary.Text);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 320)
        {
            demo.Tick();
            Thread.Sleep(2);
        }
        if (demo.FrameCount < 2) throw new Exception("Demo did not advance.");
        var stopMessage = Message.Create(Handle, 0x0312, new P(2), P.Zero);
        if (keys) WndProc(ref stopMessage); else End();
        if (demo != null) throw new Exception("Stop did not close demo.");
    }

    protected override void WndProc(ref Message msg)
    {
        if (msg.Msg != 0x0312 || !keys || closing) { base.WndProc(ref msg); return; }
        try
        {
            int id = msg.WParam.ToInt32();
            if (id == 2) End();
            else if (id == 1 && live == null && !delay.IsRunning) Begin();
            else if (id == 5) split.Checked = !split.Checked;
            else if (id == 3 || id == 4) gain.Value = Math.Min(110, Math.Max(40, gain.Value + (id == 3 ? -5 : 5)));
        }
        catch (Exception e) { Fail(e); }
    }

    void OnIdle(object sender, EventArgs args)
    {
        if (busy) return;
        busy = true;
        try
        {
            while (!closing && (live != null || demo != null) && !Native.MessagesWaiting())
            {
                if (live != null && !live.Tick()) End();
                else if (demo != null) demo.Tick();
                Thread.Sleep(1);
            }
        }
        catch (Exception ex) { Fail(ex); }
        finally { busy = false; }
    }

    void End()
    {
        if (delay.IsRunning)
        {
            Disarm();
            summary.Text = T("Countdown cancelled.", "Avvio annullato.");
        }
        if (demo != null) demo.Close();
        if (live == null) return;
        var finished = live;
        live = null;
        for (int i = 3; i <= 5; i++) Native.UnregisterHotKey(Handle, i);
        double seconds = finished.Seconds;
        int captured = finished.Inputs, presented = finished.Presents;
        finished.Dispose();
        state.Text = T("Stopped", "Fermo");
        summary.Text = seconds < .5 ? T("Stopped before sampling.", "Fermo prima della misura.") :
            String.Format(T("{0:F1} captured/s   ·   {1:F1} submitted/s   ·   {2:F1} s   ·   Visible FPS may differ.",
                            "{0:F1} catture/s   ·   {1:F1} invii/s   ·   {2:F1} s   ·   Gli FPS visibili possono variare."),
                            captured / seconds, presented / seconds, seconds);
    }

    void Fail(Exception ex)
    {
        try { End(); } catch { }
        state.Text = T("Stopped", "Fermo");
        string reason = ex is UnauthorizedAccessException
            ? T("Windows denied capture. Try a compatible window or the demo.", "Windows ha negato la cattura. Prova una finestra compatibile o la demo.")
            : ex is TimeoutException
            ? T("No new frames. Check window mode and whether the game pauses when covered.",
                "Nessun fotogramma. Controlla se il gioco si mette in pausa quando viene coperto.")
            : T("Check window mode and GPU support. ", "Verifica finestra e supporto GPU. ") + ex.Message;
        summary.Text = "0x" + ex.HResult.ToString("X8") + "  " + reason;
        if (!closing) Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closing = true;
        Application.Idle -= OnIdle;
        try { End(); } finally { countdown.Dispose(); ReleaseKeys(); }
        base.OnFormClosing(e);
    }
}

static class Program
{
    public static bool Switch;

    [STAThread]
    static int Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool italian = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it";
        string preview = null;
        if (args.Length != 0)
        {
            if (args[0] == "--ui-test") return Verification.UiTest();
            if (args[0] == "--self-test" || args[0] == "--capture-test")
                return Verification.Run(args[0] == "--capture-test");
            if (args[0] == "--preview" && args.Length == 2)
            {
                italian = args[1] == "it";
                preview = Path.GetFullPath(italian ? "preview-it.png" : "preview-en.png");
                if (File.Exists(preview)) return 3;
            }
        }
        do
        {
            Switch = false;
            using (var ui = new Dashboard(italian, preview)) Application.Run(ui);
            italian = !italian;
        } while (Switch);
        return 0;
    }
}


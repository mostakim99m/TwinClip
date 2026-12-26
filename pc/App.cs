using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("TwinClip")]
[assembly: AssemblyProduct("TwinClip")]

namespace TwinClip
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (var one = new Mutex(true, "TwinClip.One", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "TwinClip.Show"))
            {
                if (!first) { show.Set(); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) Look.K = g.DpiX / 96f;
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TwinClip");
                var f = new MainForm(new Store(dir));
                IntPtr h = f.Handle; // hotkeys need a window even while it is hidden
                new Thread(delegate () { while (true) { show.WaitOne(); try { f.BeginInvoke((Action)f.Open); } catch (Exception) { return; } } }) { IsBackground = true }.Start();
                if (Array.IndexOf(args, "-tray") < 0) f.Open();
                Application.Run();
                GC.KeepAlive(one);
            }
        }
    }

    public sealed class MainForm : Form
    {
        readonly Store store;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Panel page = new Smooth(); Panel head;
        readonly Timer copyWait = new Timer { Interval = 30 }, pasteWait = new Timer { Interval = 900 }, netWait = new Timer { Interval = 2500 }, minute = new Timer { Interval = 60000 };
        Link link; Route route; bool paused, quitting; string view = "home", query = ""; bool finding;
        HistoryList list; uint clipSeq; int copyTries; bool pasting; string bad = "";
        Keys keyCopy, keyPaste; Btn waiting; int waitingId; Crypto crypto; string cryptoCode;

        sealed class Smooth : Panel { public Smooth() { DoubleBuffered = true; } }

        public MainForm(Store s)
        {
            store = s;
            Text = "TwinClip"; AutoScaleMode = AutoScaleMode.None; KeyPreview = true; 
            ClientSize = new Size(Look.S(420), Look.S(660)); MinimumSize = SizeFromClientSize(new Size(Look.S(400), Look.S(620)));
            StartPosition = FormStartPosition.Manual;
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - Look.S(16), Math.Max(area.Top, area.Bottom - Height - Look.S(16)));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            Controls.Add(page); page.Dock = DockStyle.Fill;
            if (AutoStart) AutoStart = true; // the program may have moved or changed its name

            tray.Icon = Icon ?? SystemIcons.Application; tray.Visible = true;
            tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Open(); };
            // The items are made before Windows opens the menu (on the right button going down): filled in while
            // opening, the menu was measured empty and opened below the pointer instead of above it.
            var menu = new ContextMenuStrip { ShowImageMargin = false };
            menu.HandleCreated += delegate { Look.RoundMenu(menu.Handle); };
            Action fill = delegate
            {
                menu.Items.Clear();
                var st = menu.Items.Add(TrayStatus());
                st.Enabled = false;
                // the status in its route colour (teal on Wi-Fi, orange over the internet), bright text otherwise
                st.Tag = route != Route.Off && !paused ? Look.Dot(route) : Look.Ink;
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Open TwinClip", null, delegate { Open(); });
                menu.Items.Add(paused ? "Resume" : "Pause", null, delegate { Pause(); });
                menu.Items.Add("About TwinClip", null, delegate { ShowAbout(); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Quit", null, delegate { Quit(); });
                Look.ThemeMenu(menu);
            };
            fill();
            tray.MouseDown += (o, e) => { if (e.Button == MouseButtons.Right) fill(); };
            tray.ContextMenuStrip = menu;

            copyWait.Tick += CopyTick;
            pasteWait.Tick += delegate { Paste(null); };
            netWait.Tick += delegate { netWait.Stop(); if (link != null) link.Kick(); };
            minute.Tick += delegate { store.Trim(); if (Visible && view == "home") Fill(); };
            minute.Start();
            NetworkChange.NetworkAddressChanged += delegate { Ui(delegate { netWait.Stop(); netWait.Start(); }); };
            SystemEvents.PowerModeChanged += (o, e) => { if (e.Mode == PowerModes.Resume) Ui(delegate { netWait.Stop(); netWait.Start(); }); };
            SystemEvents.UserPreferenceChanged += (o, e) => { if (e.Category == UserPreferenceCategory.General && store.Theme == "system") Ui(Rebuild); };

            Toast.Quiet = !store.On("alert", true);
            if (!store.On("paired", false)) view = "pair";
            HandleCreated += delegate { Look.TitleBar(this); RegisterKeys(); };
            RegisterDefaults(); Connect(); Rebuild();
        }

        void RegisterDefaults()
        {
            keyCopy = (Keys)int.Parse(store.Get("keyCopy", ((int)(Keys.Alt | Keys.C)).ToString()));
            keyPaste = (Keys)int.Parse(store.Get("keyPaste", ((int)(Keys.Alt | Keys.V)).ToString()));
        }

        void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }

        void Connect()
        {
            if (link != null) link.Stop();
            route = Route.Off;
            if (paused) return;
            // The key comes from the pairing code through 100,000 rounds of PBKDF2 (about a second): made once per
            // code, not on every Resume, which froze the window for that long.
            if (crypto == null || cryptoCode != store.Code) { crypto = new Crypto(store.Code); cryptoCode = store.Code; }
            var l = new Link(crypto, RelayNow(), store.Get("phone", ""));
            link = l;
            l.Status += r => Ui(delegate
            {
                if (l != link) return;
                route = r;
                if (r != Route.Off && !store.On("paired", false)) { store.Set("paired", "1"); if (view == "pair") view = "home"; Toast.Pop("Phone connected", "", Look.Ground(r)); }
                Rebuild(true);
            });
            l.PhoneAt += at => Ui(delegate { store.Set("phone", at); });
            l.TextIn += t => Ui(delegate
            {
                store.Add(t, true);
                SetClip(t);
                Toast.Pop("New text from your phone", t, Look.Ground(route));
                Fill();
            });
            l.Delivered += t => Ui(delegate { Toast.Pop("Delivered to your phone", t, Look.Ground(route)); });
            l.Reply += t => Ui(delegate { if (pasting) Paste(t); });
            l.Start();
        }

        string RelayNow() { return store.On("net", true) ? store.Relay : ""; }

        // ---------- shortcuts ----------

        void RegisterKeys()
        {
            RegisterDefaults();
            bad = "";
            try
            {
                if (!Native.Register(Handle, 1, keyCopy)) bad = Native.Name(keyCopy);
                if (!Native.Register(Handle, 2, keyPaste)) bad += (bad.Length > 0 ? ", " : "") + Native.Name(keyPaste);
            }
            catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
            if (bad.Length > 0) Ui(delegate { Toast.Pop("Shortcut not available: " + bad, "Another app is using it. Change it in Settings.", Look.Hex(0xb3261e)); });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312)
            {
                if (m.WParam.ToInt32() == 1) StartCopy(); else if (m.WParam.ToInt32() == 2) StartPaste();
                return;
            }
            base.WndProc(ref m);
        }

        void StartCopy()
        {
            if (paused) { Toast.Pop("TwinClip is paused", "", Look.Ground(Route.Off)); return; }
            if (copyWait.Enabled) return;   // still busy with the last press
            // Ctrl+C is sent once the shortcut's keys are let go: sent while Alt and C were still held, some apps
            // copied nothing (and the text already on the clipboard went again) or saw the keys twice.
            Native.WaitKeysUp(keyCopy, 800);
            clipSeq = Native.GetClipboardSequenceNumber(); copyTries = 0;
            Native.Ctrl('C');
            copyWait.Start();
        }

        void CopyTick(object o, EventArgs e)
        {
            if (Native.GetClipboardSequenceNumber() == clipSeq)
            {
                if (++copyTries > 25) { copyWait.Stop(); Toast.Pop("No text is selected", "", Look.Ground(Route.Off)); }
                return;
            }
            copyWait.Stop();
            Thread.Sleep(40);   // some apps fill the clipboard in steps
            string t = GetClip();
            if (string.IsNullOrEmpty(t)) { Toast.Pop("There is no text to send here", "", Look.Ground(Route.Off)); return; }
            // The phone already has it when it is the newest text either way (sent from here or come from the phone).
            Item newest = null; foreach (var i in store.Items) if (newest == null || i.At > newest.At) newest = i;
            if (newest != null && newest.Text == t) { Toast.Pop("Already on your phone", t, Look.Ground(route)); return; }
            SendText(t);
        }

        bool SendText(string t)
        {
            if (t.Length > Link.MaxText) { Toast.Pop("That text is too long", "The limit is 200,000 characters at a time.", Look.Hex(0xb3261e)); return false; }
            if (link == null || paused) { Toast.Pop("TwinClip is paused", "", Look.Ground(Route.Off)); return false; }
            store.Add(t, false);
            link.SendText(t);
            if (route == Route.Off) Toast.Pop("Your phone is not connected", "The text will be sent when it connects.", Look.Ground(Route.Off));
            Fill();
            return true;
        }

        void StartPaste()
        {
            if (pasting) return;
            pasting = true;
            if (link != null && !paused && route != Route.Off) { link.AskPhone(); pasteWait.Start(); }
            else Paste(null);
        }

        /// Pastes the phone's clipboard if it answered, otherwise the last text it sent.
        void Paste(string live)
        {
            pasteWait.Stop(); pasting = false;
            string t = live;
            if (string.IsNullOrEmpty(t)) { Item last = null; foreach (var i in store.Items) if (i.FromPhone && (last == null || i.At > last.At)) last = i; t = last == null ? null : last.Text; }
            if (string.IsNullOrEmpty(t)) { Toast.Pop("Nothing has come from your phone yet", "", Look.Ground(Route.Off)); return; }
            if (!string.IsNullOrEmpty(live)) { store.Add(live, true); Fill(); }
            if (SetClip(t)) Native.Ctrl('V');
        }

        static bool SetClip(string t) { try { Clipboard.SetDataObject(t, true, 8, 40); return true; } catch (ExternalException) { return false; } }
        static string GetClip() { for (int i = 0; i < 6; i++) try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; } catch (ExternalException) { Thread.Sleep(40); } return null; }

        // ---------- window ----------

        public void Open()
        {
            // Painted while hidden from the screen (DWM cloak), then shown: no white flash on start or from the tray.
            if (!Visible) { Look.Cloak(Handle, true); Show(); Refresh(); Look.Cloak(Handle, false); }
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }
        void Quit() { quitting = true; tray.Visible = false; if (link != null) link.Stop(); Close(); Application.Exit(); }
        void Pause() { paused = !paused; if (paused) { if (link != null) link.Stop(); link = null; route = Route.Off; } else Connect(); Rebuild(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                if (!store.On("trayTold", false)) { store.Set("trayTold", "1"); Toast.Pop("TwinClip is still running", "Find it in the icons next to the clock.", Look.Ground(route)); }
            }
            base.OnFormClosing(e);
        }

        string TrayStatus() { return paused ? "Paused" : route == Route.Lan ? "Connected (Wi-Fi)" : route == Route.Net ? "Connected (internet)" : store.On("paired", false) ? "Not connected" : "Not set up yet"; }
        string StatusText() { return paused ? "Paused" : route == Route.Lan ? "Connected on the same Wi-Fi" : route == Route.Net ? "Connected over the internet" : store.On("paired", false) ? "Not connected" : "Not set up yet"; }

        string draft = "";
        void Rebuild() { Rebuild(false); }
        void Rebuild(bool statusOnly)
        {
            Look.Load(store.Theme);
            tray.Text = "TwinClip: " + StatusText();
            // A status change alone repaints the header, so nobody loses the box they are typing in.
            if (statusOnly && head != null && (string)head.Tag == view) { head.Invalidate(); return; }
            SuspendLayout();
            BackColor = page.BackColor = Look.Bg;
            if (IsHandleCreated) Look.TitleBar(this);
            while (page.Controls.Count > 0) page.Controls[0].Dispose();
            list = null; waiting = null;
            head = Add(page, new Smooth { BackColor = Look.Bg, Tag = view }, 0, 0, page.ClientSize.Width, 72);
            head.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            if (view == "home") Home(); else if (view == "pair") Pair(); else Settings();
            ResumeLayout(true);
        }

        static T Add<T>(Control to, T c, float x, float y, int w, float h) where T : Control { c.SetBounds(Look.S(x), Look.S(y), w, Look.S(h)); to.Controls.Add(c); return c; }
        static Label Say(Control to, string t, float px, bool bold, float x, float y, int w, float h, Color c) { return Add(to, new Label { Text = t, Font = Look.F(px, bold), ForeColor = c, UseMnemonic = false, BackColor = to.BackColor }, x, y, w, h); }
        int PageW { get { return page.ClientSize.Width - Look.S(32); } }
        void Go(string v) { if (waiting != null) { waiting = null; RegisterKeys(); } view = v; Rebuild(); }

        Btn Icon0(Control to, string icon, string name, Action click)
        {
            var b = Add(to, new Btn("", 15, true) { Icon = icon, Face = Look.Card, ForeColor = Look.Ink, Radius = 20, AccessibleName = name }, 0, 16, Look.S(40), 40);
            tips.SetToolTip(b, name); b.Click += delegate { click(); };
            return b;
        }
        readonly ToolTip tips = new ToolTip();

        void Title(string t)
        {
            Icon0(head, "back", "Back", delegate { Go("home"); }).Left = Look.S(16);
            Say(head, t, 20, true, 68, 21, Look.S(180), 32, Look.Ink);
        }

        void Home()
        {
            var one = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            var set = Icon0(head, "settings", "Settings", delegate { Go("settings"); });
            var pause = Add(head, new Btn(paused ? "Resume" : "Pause", 15, true) { Face = Look.Card, ForeColor = Look.Ink, Radius = 20 }, 0, 16, Look.S(82), 40);
            pause.Click += delegate { Pause(); };
            var find = Icon0(head, "find", "Search", delegate { finding = !finding; query = ""; Rebuild(); });
            int right = head.Width - Look.S(16);
            foreach (var b in new[] { set, pause, find }) { right -= b.Width; b.Left = right; right -= Look.S(8); b.Anchor = AnchorStyles.Top | AnchorStyles.Right; }
            var h = head;
            h.Paint += (o, e) =>
            {
                int w = find.Left - Look.S(24), d = Look.S(8);
                Look.Text(e.Graphics, "My phone", Look.F(20, true), new Rectangle(Look.S(16), Look.S(11), w, Look.S(28)), Look.Ink, one);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(Look.Dot(route))) e.Graphics.FillEllipse(b, Look.S(16), Look.S(46), d, d);
                Look.Text(e.Graphics, paused ? "Paused" : route == Route.Lan ? "Same Wi-Fi" : route == Route.Net ? "Internet" : "Not connected", Look.F(14, false), new Rectangle(Look.S(30), Look.S(39), w - Look.S(14), Look.S(22)), Look.Sub, one);
            };

            float y = 72;
            if (finding)
            {
                var q = Add(page, new Field("Search"), 16, y, PageW, 44);
                q.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
                q.Box.TextChanged += delegate { query = q.Box.Text; Fill(); };
                q.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; finding = false; query = ""; Ui(Rebuild); } };
                Ui(delegate { if (!q.IsDisposed) q.Box.Focus(); });
                y += 54;
            }
            list = Add(page, new HistoryList(), 16, y, PageW, 100);
            list.Height = page.ClientSize.Height - Look.S(y + 86);
            list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
            list.Copy += i => SetClip(i.Text);
            list.Pin += i => { i.Pinned = !i.Pinned; store.SaveItems(); Fill(); };
            list.Delete += i => { store.Items.Remove(i); store.SaveItems(); Fill(); };

            var f = Add(page, new Field("Type, or select text and press " + Native.Name(keyCopy)) { Radius = 29, Right0 = Look.S(52) }, 16, 0, PageW, 58);
            f.Top = page.ClientSize.Height - Look.S(16 + 58);
            f.Anchor = AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right;
            f.Box.Text = draft; f.Box.TextChanged += delegate { draft = f.Box.Text; };
            f.BackColor = Look.Bg;
            var go = Add(f, new Btn("", 15, true) { Icon = "send", Face = Look.Main, ForeColor = Look.On, Radius = 23, AccessibleName = "Send to phone", Under = Look.Card }, 0, 6, Look.S(46), 46);
            using (var r = Look.Round(new RectangleF(0, 0, go.Width, go.Height), Look.S(23))) go.Region = new Region(r);
            go.Left = f.Width - Look.S(52); go.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Action send = delegate { if (f.Box.Text.Trim().Length > 0 && SendText(f.Box.Text)) f.Box.Text = ""; f.Box.Focus(); };
            go.Click += delegate { send(); };
            f.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; send(); } };
            Fill();
        }

        /// Newest first on the large card, then the pinned ones, then the rest.
        void Fill()
        {
            if (list == null || list.IsDisposed) return;
            var all = new List<Item>(); var rest = new List<Item>();
            bool large = query.Length == 0;
            foreach (var i in store.Items)
            {
                if (i.Text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                if (large && i == store.Items[0]) continue;
                (i.Pinned ? all : rest).Add(i);
            }
            all.AddRange(rest);
            if (large && store.Items.Count > 0) all.Insert(0, store.Items[0]);
            list.Show(all, large, large ? "Nothing here yet. Select text in any app and press " + Native.Name(keyCopy) + " to send it to your phone." : "No text matches your search.", "Paste with " + Native.Name(keyPaste));
        }

        void Pair()
        {
            Title("Connect your phone");
            int w = PageW;
            Say(page, "Open TwinClip on your phone, tap Scan QR code and point it here.", 16, false, 16, 76, w, 50, Look.Sub);
            var m = Qr.Make("TWC1;" + Crypto.Normalize(store.Code) + ";" + (RelayNow().Length <= 100 ? RelayNow() : ""));
            var box = Add(page, new Smooth { BackColor = Look.Bg }, 0, 138, Look.S(300), 300);
            box.Left = (page.ClientSize.Width - box.Width) / 2; box.Anchor = AnchorStyles.Top;
            box.Paint += (o, e) =>
            {
                Look.Fill(e.Graphics, new RectangleF(0, 0, box.Width - 1, box.Height - 1), Look.S(24), Color.White);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                int n = m.GetLength(0), c = (box.Width - Look.S(24)) / (n + 2), at = (box.Width - c * n) / 2;
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (m[x, y]) e.Graphics.FillRectangle(Brushes.Black, at + x * c, at + y * c, c, c);
            };
            Say(page, "Or type this code on your phone", 15, false, 16, 454, w, 26, Look.Sub).TextAlign = ContentAlignment.MiddleCenter;
            var t = Add(page, new TextBox { ReadOnly = true, TabStop = false, BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, Text = store.Code, Font = Look.F(25, true), BackColor = Look.Bg, ForeColor = Look.Main }, 16, 482, w, 40);
            t.AccessibleName = "Pairing code";
            Say(page, "Treat this code like a password. Anyone who has it can read the text you send.", 14, false, 16, 540, w, 48, Look.Sub).TextAlign = ContentAlignment.TopCenter;
        }

        Panel card; float cy;

        void Card(float y, float h)
        {
            var c = Add(page, new Smooth { BackColor = Look.Bg }, 16, y, PageW, h);
            c.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            c.Paint += (o, e) => { e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; Look.Fill(e.Graphics, new RectangleF(0, 0, c.Width - 1, c.Height - 1), Look.S(20), Look.Card); };
            card = c; cy = 4;
        }

        void Settings()
        {
            Title("Settings");
            var ab = Add(head, new Btn("About", 15, true) { Face = Look.Card, ForeColor = Look.Ink, Radius = 20 }, 0, 16, Look.S(82), 40);
            ab.Left = head.Width - Look.S(16) - ab.Width; ab.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            ab.Click += delegate { ShowAbout(); };
            Card(72, 146);
            Row("Theme");
            string[] v = { "system", "light", "dark" }, n = { "System", "Light", "Dark" };
            for (int i = 0; i < 3; i++)
            {
                string val = v[i]; bool on = store.Theme == val;
                var b = AtRight(new Btn(n[i], 14, true) { Radius = 17, Under = Look.Card, Face = on ? Look.Main : Look.Bg, ForeColor = on ? Look.On : Look.Ink }, 68, 34);
                b.Left -= Look.S(72) * (2 - i);
                b.Click += delegate { store.Theme = val; Rebuild(); };
            }
            Hot("Send to phone", 1); Hot("Paste from phone", 2);

            Card(226, 146);
            Flip("Use the internet when away", "net", true, delegate { if (link != null) link.SetRelay(RelayNow()); });
            Say(card, "Relay address", 14, false, 18, 50, Look.S(200), 24, Look.Sub).BackColor = Look.Card;
            var f = Add(card, new Field("https://twinclip-relay.your-name.workers.dev") { BackColor = Look.Card, Fill = Look.Bg, Radius = 18 }, 14, 78, card.Width - Look.S(28 + 82), 46);
            f.Box.BackColor = Look.Bg; f.Box.Text = store.Relay; f.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            var save = Add(card, new Btn("Save", 15, true) { Radius = 18, Under = Look.Card, Face = Look.Main, ForeColor = Look.On }, 0, 78, Look.S(74), 46);
            save.Left = card.Width - Look.S(14) - save.Width; save.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            save.Click += delegate
            {
                string u = f.Box.Text.Trim().TrimEnd('/'); Uri uri;
                if (u.Length > 0 && !u.Contains("://")) u = "https://" + u;
                if (u.Length > 0 && (!Uri.TryCreate(u, UriKind.Absolute, out uri) || uri.Scheme != "https")) { Toast.Pop("That address does not work", "It must start with https://", Look.Hex(0xb3261e)); return; }
                store.Relay = u; f.Box.Text = u;
                if (link != null) link.SetRelay(RelayNow());
                Toast.Pop("Saved", u.Length > 0 ? "Your phone picks it up when it is connected." : "", Look.Hero);
            };

            Card(380, 146);
            Flip("Clear history after 24 hours", "clear", true, store.Trim);
            Flip("Show popups", "alert", true, delegate { Toast.Quiet = !store.On("alert", true); });
            var auto = Switch("Start with Windows", AutoStart);
            auto.CheckedChanged += delegate { AutoStart = auto.Checked; };

            int third = (PageW - Look.S(16)) / 3;
            string[] name = { "Show QR code", "New code", "Clear history" };
            Action[] act = { delegate { Go("pair"); }, NewCode, Wipe };
            for (int i = 0; i < 3; i++)
            {
                Action a = act[i];
                var b = Add(page, new Btn(name[i], 14, true) { Radius = 18, Face = Look.Card, ForeColor = i == 2 ? Look.Danger : Look.Ink }, 16, 540, third, 46);
                b.Left = Look.S(16) + i * (third + Look.S(8));
                b.Click += delegate { a(); };
            }
            Say(page, "Pinned texts stay when the history is cleared daily.", 14, false, 16, 598, PageW, 24, Look.Sub);
        }

        bool aboutOpen;
        void ShowAbout()
        {
            if (aboutOpen) return;
            aboutOpen = true;
            bool owned = Visible && WindowState != FormWindowState.Minimized;
            try { using (var f = new AboutForm(Icon, owned ? Bounds : Screen.FromPoint(Cursor.Position).WorkingArea, owned)) f.ShowDialog(owned ? this : null); }
            finally { aboutOpen = false; }
        }

        void NewCode()
        {
            if (MessageBox.Show(this, "The phone you use now will stop working until you scan the new code.", "Make a new code?", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            store.Code = Crypto.NewCode(); store.Set("paired", "0"); store.Set("phone", ""); Connect(); Go("pair");
        }

        void Wipe()
        {
            if (MessageBox.Show(this, "This deletes every text, including pinned ones.", "Clear history?", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            store.Items.Clear(); store.SaveItems();
        }

        void Row(string t)
        {
            var l = Say(card, t, 15, true, 18, cy + 11, Look.S(230), 26, Look.Ink); l.BackColor = Look.Card;
            cy += 46;
        }

        T AtRight<T>(T c, float w, float h) where T : Control
        {
            Add(card, c, 0, cy - 46 + (46 - h) / 2, Look.S(w), h);
            c.Left = card.Width - Look.S(14) - c.Width; c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            c.BringToFront();
            return c;
        }

        Toggle Switch(string t, bool on) { Row(t); return AtRight(new Toggle { Checked = on, BackColor = Look.Card, AccessibleName = t }, 54, 40); }
        void Flip(string t, string key, bool d, Action then) { var c = Switch(t, store.On(key, d)); c.CheckedChanged += delegate { store.Set(key, c.Checked ? "1" : "0"); then(); }; }

        void Hot(string t, int id)
        {
            Row(t);
            var b = AtRight(new Btn(Native.Name(id == 1 ? keyCopy : keyPaste), 15, true) { Radius = 17, Under = Look.Card, Face = Look.Bg, ForeColor = Look.Ink }, 140, 36);
            b.Click += delegate { if (waiting != null) return; waiting = b; waitingId = id; b.Text = "Press new keys"; try { Native.UnregisterHotKey(Handle, 1); Native.UnregisterHotKey(Handle, 2); } catch (Exception) { } };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (waiting == null) return base.ProcessCmdKey(ref msg, k);
            Keys c = k & Keys.KeyCode;
            if (c == Keys.Menu || c == Keys.ControlKey || c == Keys.ShiftKey || c == Keys.LWin || c == Keys.RWin) return true;
            // A shortcut without Ctrl or Alt would swallow normal typing.
            if (c != Keys.Escape && (k & (Keys.Alt | Keys.Control)) != 0) store.Set(waitingId == 1 ? "keyCopy" : "keyPaste", ((int)k).ToString());
            waiting = null; RegisterKeys(); Rebuild();
            return true;
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool AutoStart
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("TwinClip") != null; } catch (Exception) { return false; } }
            set { try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (value) k.SetValue("TwinClip", "\"" + Application.ExecutablePath + "\" -tray"); else k.DeleteValue("TwinClip", false); } catch (Exception) { } }
        }
    }
}

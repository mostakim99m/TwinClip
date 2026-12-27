using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TwinClip
{
    public static class Look
    {
        public static bool Dark;
        public static float K = 1;
        public static string Face = "Nirmala UI"; // has both English and Bangla letters
        public static Color Bg, Card, Ink, Sub, Line, Main, On, Hero, Danger;
        /// Filled buttons and on/off states: a deeper accent with white text, calm in dark mode too (Main stays for accent text).
        public static Color Solid, OnSolid;

        public static int S(float v) { return (int)Math.Round(v * K); }

        public static void Load(string theme)
        {
            Dark = theme == "dark" || (theme != "light" && SystemDark());
            Bg = Hex(Dark ? 0x0b1514 : 0xe4efec); Card = Hex(Dark ? 0x172524 : 0xffffff);
            Ink = Hex(Dark ? 0xe6f2ef : 0x0f2421); Sub = Hex(Dark ? 0x9db8b3 : 0x466660); Line = Hex(Dark ? 0x263836 : 0xd9e6e3);
            Main = Hex(Dark ? 0x4fd6bd : 0x00695c); On = Hex(Dark ? 0x05201b : 0xffffff); Hero = Hex(Dark ? 0x0f5a4f : 0x00695c);
            Danger = Hex(Dark ? 0xff9d94 : 0xb3261e);
            Solid = Hex(Dark ? 0x14463f : 0x00695c); OnSolid = Dark ? Main : Color.White;   // dark: a dim tint with the light accent, like the other apps
        }

        static bool SystemDark()
        {
            try { return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)) == 0; }
            catch (Exception) { return false; }
        }

        /// Menus (the tray menu) in the app's colours, light or dark.
        public static void ThemeMenu(ToolStrip m)
        {
            m.Renderer = new MenuLook();
            m.BackColor = Card;
            m.Font = F(14, false);
            m.Padding = new Padding(S(4), S(6), S(4), S(6));
            foreach (ToolStripItem it in m.Items) { it.ForeColor = it.Tag is Color ? (Color)it.Tag : it.Enabled ? Ink : Sub; it.BackColor = Card; it.Padding = new Padding(S(2), S(3), S(2), S(3)); }
            if (m.IsHandleCreated) RoundMenu(m.Handle);
        }

        public static Color Hex(int v) { return Color.FromArgb(255, v >> 16 & 255, v >> 8 & 255, v & 255); }
        /// Teal on Wi-Fi, orange over the internet, grey when the phone is away.
        public static Color Dot(Route r) { return r == Route.Lan ? Main : Hex(r == Route.Net ? (Dark ? 0xff9d5c : 0xb04a0c) : (Dark ? 0x7d918d : 0x7a8c88)); }
        public static Color Ground(Route r) { return r == Route.Lan ? Hero : Hex(r == Route.Net ? (Dark ? 0x8f3500 : 0xad3f00) : 0x3d4f4c); }

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static Font F(float px, bool bold)
        {
            string k = px + (bold ? "b" : "") + K;
            Font f;
            if (!fonts.TryGetValue(k, out f)) fonts[k] = f = new Font(Face, px * K, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float rad, Color c) { using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }

        public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags more)
        { TextRenderer.DrawText(g, s, f, r, c, more | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding); }

        /// Line icons on a 24 by 24 grid.
        public static void Icon(Graphics g, string name, RectangleF box, Color c)
        {
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y); g.ScaleTransform(box.Width / 24, box.Height / 24);
            using (var p = new Pen(c, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                switch (name)
                {
                    case "copy":
                        using (var r = Round(new RectangleF(8, 8, 12, 12), 3)) g.DrawPath(p, r);
                        g.DrawLines(p, new[] { new PointF(16, 5), new PointF(15, 4), new PointF(6, 4), new PointF(4, 6), new PointF(4, 15), new PointF(5, 16) }); break;
                    case "pin": case "pinned":
                        var pin = new[] { new PointF(9, 4), new PointF(15, 4), new PointF(14, 10), new PointF(17, 13), new PointF(7, 13), new PointF(10, 10) };
                        if (name == "pinned") using (var b = new SolidBrush(c)) g.FillPolygon(b, pin);
                        g.DrawPolygon(p, pin); g.DrawLine(p, 12, 13, 12, 20); break;
                    case "trash":
                        g.DrawLine(p, 5, 7, 19, 7); g.DrawLines(p, new[] { new PointF(7, 7), new PointF(8, 20), new PointF(16, 20), new PointF(17, 7) });
                        g.DrawLines(p, new[] { new PointF(9.5f, 7), new PointF(9.5f, 4), new PointF(14.5f, 4), new PointF(14.5f, 7) }); break;
                    case "send": g.DrawLine(p, 5, 12, 19, 12); g.DrawLines(p, new[] { new PointF(13, 6), new PointF(19, 12), new PointF(13, 18) }); break;
                    case "back": g.DrawLine(p, 5, 12, 19, 12); g.DrawLines(p, new[] { new PointF(11, 6), new PointF(5, 12), new PointF(11, 18) }); break;
                    case "find": g.DrawEllipse(p, 4.5f, 4.5f, 13, 13); g.DrawLine(p, 16, 16, 20.5f, 20.5f); break;
                    case "settings":
                        g.DrawLine(p, 4, 7, 13, 7); g.DrawLine(p, 19, 7, 20, 7); g.DrawEllipse(p, 13, 4, 6, 6);
                        g.DrawLine(p, 4, 17, 5, 17); g.DrawLine(p, 11, 17, 20, 17); g.DrawEllipse(p, 5, 14, 6, 6); break;
                }
            g.Restore(old);
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        public static void TitleBar(Form f) { try { int v = Dark ? 1 : 0; DwmSetWindowAttribute(f.Handle, 20, ref v, 4); } catch (Exception) { } }
        /// Hides a window from the screen while it is drawn (no white flash).
        public static void Cloak(IntPtr h, bool on) { try { int v = on ? 1 : 0; DwmSetWindowAttribute(h, 13, ref v, 4); } catch (Exception) { } }
        /// Windows 11: small round corners and a border in the theme's line colour (ignored on Windows 10).
        public static void RoundMenu(IntPtr h)
        {
            try { int v = 3; DwmSetWindowAttribute(h, 33, ref v, 4); v = Line.B << 16 | Line.G << 8 | Line.R; DwmSetWindowAttribute(h, 34, ref v, 4); } catch (Exception) { }
        }
    }

    public sealed class Btn : Button
    {
        public Color Face = Color.Empty, Border = Color.Empty; public float Radius = 14; public string Icon; public Color Under = Color.Empty; bool over;
        public Btn(string text, float px, bool bold)
        {
            Text = text; Font = Look.F(px, bold); FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Under != Color.Empty ? Under : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            if (Face != Color.Empty) Look.Fill(g, r, Look.S(Radius), over ? ControlPaint.Light(Face, .15f) : Face);
            if (Border != Color.Empty || (Focused && ShowFocusCues))
                using (var p = Look.Round(r, Look.S(Radius))) using (var pen = new Pen(Focused && ShowFocusCues ? ForeColor : Border, Look.K * 1.5f)) g.DrawPath(pen, p);
            if (Icon != null) { float d = Look.S(20); Look.Icon(g, Icon, new RectangleF((Width - d) / 2f - .5f, (Height - d) / 2f - .5f, d, d), ForeColor); return; }
            Look.Text(g, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    public sealed class Field : Panel
    {
        public readonly TextBox Box = new TextBox(); public Color Fill; public float Radius = 22; public int Right0;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        public Field(string hint)
        {
            DoubleBuffered = true; Fill = Look.Card;
            Box.BorderStyle = BorderStyle.None; Box.Font = Look.F(15, false); Box.BackColor = Look.Card; Box.ForeColor = Look.Ink; Box.AccessibleName = hint;
            Box.HandleCreated += delegate { try { SendMessage(Box.Handle, 0x1501, new IntPtr(1), hint); } catch (Exception) { } };
            Controls.Add(Box);
            Click += delegate { Box.Focus(); };
        }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Box.SetBounds(Look.S(18), (Height - Box.Height) / 2, Width - Look.S(34) - Right0, Box.Height); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Look.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Look.S(Radius), Fill);
        }
    }

    public sealed class Toggle : CheckBox
    {
        public Toggle() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Look.S(28), w = Look.S(50), y = (Height - h) / 2;
            Look.Fill(g, new RectangleF(1, y, w, h), h / 2, Checked ? Look.Solid : Look.Hex(0x788a86));
            float d = Look.S(20), pad = Look.S(4);
            using (var b = new SolidBrush(Checked ? Look.OnSolid : Color.White)) g.FillEllipse(b, Checked ? w - d - pad + 1 : pad + 1, y + pad, d, d);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
        }
    }

    /// The history: the newest text on a large card, the rest on small ones. One control paints them all.
    public sealed class HistoryList : Control
    {
        const int Copies = 0, Pins = 1, Deletes = 2;
        List<Item> rows = new List<Item>();
        bool hero; string empty = "", hint = "";
        public event Action<Item> Copy, Pin, Delete;
        Item copied; int hot = -1, top, drag = -1;
        readonly Timer clear = new Timer { Interval = 1200 };

        public HistoryList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            clear.Tick += delegate { clear.Stop(); copied = null; Invalidate(); };
        }
        protected override void Dispose(bool d) { if (d) clear.Dispose(); base.Dispose(d); }

        public void Show(List<Item> items, bool firstIsLarge, string whenEmpty, string pasteHint)
        {
            rows = items; hero = firstIsLarge && items.Count > 0; empty = whenEmpty; hint = pasteHint;
            Scroll(0); Invalidate();
        }

        static string Flat(string s) { return (s.Length > 600 ? s.Substring(0, 600) : s).Replace("\r", " ").Replace("\n", " "); }
        int RowH { get { return Look.S(66); } }
        int Gap { get { return Look.S(8); } }
        int TextH
        {
            get
            {
                int h = TextRenderer.MeasureText(Flat(rows[0].Text), Look.F(20, true), new Size(Width - Look.S(36), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
                return Math.Max(Look.S(30), Math.Min(h, Look.F(20, true).Height * 3)) + Look.S(6);
            }
        }
        int HeroH { get { return hero ? Look.S(42) + TextH + Look.S(50) : 0; } }
        int All { get { int n = rows.Count - (hero ? 1 : 0); return (hero ? HeroH + Gap : 0) + n * (RowH + Gap); } }
        void Scroll(int by) { top = Math.Max(0, Math.Min(top + by, All - Height)); }

        Rectangle Row(int i)
        {
            if (hero && i == 0) return new Rectangle(0, -top, Width - 1, HeroH);
            return new Rectangle(0, (hero ? HeroH + Gap : 0) + (i - (hero ? 1 : 0)) * (RowH + Gap) - top, Width - 1, RowH);
        }

        Rectangle Part(int i, int part)
        {
            var r = Row(i);
            if (hero && i == 0)
            {
                int y = r.Bottom - Look.S(44);
                return part == Copies ? new Rectangle(Look.S(8), y, Look.S(92), Look.S(38)) : part == Pins ? new Rectangle(Look.S(102), y, Look.S(88), Look.S(38)) : new Rectangle(Look.S(192), y, Look.S(38), Look.S(38));
            }
            int d = Look.S(38);
            return new Rectangle(r.Right - Look.S(10) - d * (part + 1), r.Y + (r.Height - d) / 2, d, d);
        }

        static void Mark(Graphics g, string icon, Rectangle r, Color c, float left)
        {
            float d = Look.S(18);
            Look.Icon(g, icon, new RectangleF(left < 0 ? r.X + (r.Width - d) / 2 : r.X + left, r.Y + (r.Height - d) / 2, d, d), c);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Look.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            var one = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            if (rows.Count == 0)
            {
                Look.Fill(g, new RectangleF(0, 0, Width - 1, Look.S(110)), Look.S(22), Look.Card);
                Look.Text(g, empty, Look.F(16, false), new Rectangle(Look.S(18), Look.S(18), Width - Look.S(36), Look.S(80)), Look.Sub, TextFormatFlags.WordBreak);
                return;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var r = Row(i);
                if (r.Bottom < 0) continue;
                if (r.Y > Height) break;
                var it = rows[i]; string who = it.FromPhone ? "From phone" : "From this PC";
                if (hero && i == 0)
                {
                    int x = Look.S(18), w = Width - Look.S(36);
                    Look.Fill(g, r, Look.S(22), Look.Hero);
                    Look.Text(g, who, Look.F(14, true), new Rectangle(x, r.Y + Look.S(13), w, Look.S(22)), Color.White, one);
                    Look.Text(g, Ago(it.At), Look.F(14, false), new Rectangle(x, r.Y + Look.S(13), w, Look.S(22)), Color.White, one | TextFormatFlags.Right);
                    Look.Text(g, Flat(it.Text), Look.F(20, true), new Rectangle(x, r.Y + Look.S(40), w, TextH), Color.White, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
                    var c = Part(i, Copies); var p = Part(i, Pins);
                    Mark(g, "copy", c, Color.White, Look.S(10)); Look.Text(g, copied == it ? "Copied" : "Copy", Look.F(15, true), new Rectangle(c.X + Look.S(35), c.Y, c.Width - Look.S(34), c.Height), Color.White, one);
                    Mark(g, it.Pinned ? "pinned" : "pin", p, Color.White, Look.S(8)); Look.Text(g, it.Pinned ? "Unpin" : "Pin", Look.F(15, true), new Rectangle(p.X + Look.S(32), p.Y, p.Width - Look.S(32), p.Height), Color.White, one);
                    if (hot == i) Mark(g, "trash", Part(i, Deletes), Color.White, -1);
                    else if (it.FromPhone) Look.Text(g, hint, Look.F(14, false), new Rectangle(p.Right, p.Y, Width - Look.S(18) - p.Right, p.Height), Color.White, one | TextFormatFlags.Right);
                    continue;
                }
                Look.Fill(g, r, Look.S(20), Look.Card);
                int left = hot == i ? Part(i, Deletes).X : it.Pinned ? Part(i, Pins).X : Part(i, Copies).X, tw = left - Look.S(24);
                Look.Text(g, Flat(it.Text), Look.F(16, false), new Rectangle(Look.S(18), r.Y + Look.S(9), tw, Look.S(26)), Look.Ink, one);
                Look.Text(g, copied == it ? "Copied" : who + ", " + Ago(it.At), Look.F(14, false), new Rectangle(Look.S(18), r.Y + Look.S(35), tw, Look.S(22)), copied == it ? Look.Main : Look.Sub, one);
                Mark(g, "copy", Part(i, Copies), Look.Main, -1);
                if (hot == i || it.Pinned) Mark(g, it.Pinned ? "pinned" : "pin", Part(i, Pins), Look.Main, -1);
                if (hot == i) Mark(g, "trash", Part(i, Deletes), Look.Danger, -1);
            }
            if (All > Height + Gap)
            {
                float h = Math.Max(Look.S(32), (float)Height * Height / All), y = (Height - h) * top / Math.Max(1, All - Height);
                Look.Fill(g, new RectangleF(Width - Look.S(5), y, Look.S(4), h), Look.S(2), Look.Sub);
            }
        }

        int At(Point p) { for (int i = 0; i < rows.Count; i++) if (Row(i).Contains(p)) return i; return -1; }
        int Hit(int i, Point p) { for (int k = 0; k < 3; k++) if (i >= 0 && Part(i, k).Contains(p)) return k; return -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag >= 0) { Scroll((e.Y - drag) * All / Math.Max(1, Height)); drag = e.Y; Invalidate(); return; }
            int i = At(e.Location);
            if (i != hot) { hot = i; Invalidate(); }
            Cursor = Hit(i, e.Location) >= 0 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = -1; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.X > Width - Look.S(9) && All > Height + Gap) { drag = e.Y; return; }
            int i = At(e.Location), k = Hit(i, e.Location);
            if (k < 0) return;
            var it = rows[i];
            if (k == Pins) { if (Pin != null) Pin(it); }
            else if (k == Deletes) { if (Delete != null) Delete(it); }
            else { copied = it; clear.Stop(); clear.Start(); if (Copy != null) Copy(it); Invalidate(); }
        }
        protected override void OnMouseWheel(MouseEventArgs e) { Scroll(-e.Delta * RowH / 120); Invalidate(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (rows.Count > 0) Scroll(0); }

        static string Ago(long at)
        {
            long m = Math.Max(0, Msg.Now - at) / 60000;
            return m < 1 ? "just now" : m < 60 ? m + " min ago" : m < 1440 ? m / 60 + " hr ago" : m / 1440 + (m < 2880 ? " day ago" : " days ago");
        }
    }

    /// Small message at the bottom right that never takes the keyboard.
    public sealed class Toast : Form
    {
        static Toast now;
        readonly Timer t = new Timer { Interval = 2600 };
        readonly string head, body;
        /// Settings › Show popups off: only problems (red) still pop up.
        public static bool Quiet;
        public static void Pop(string head, string body, Color ground) { if (Quiet && ground.ToArgb() != Look.Hex(0xb3261e).ToArgb()) return; if (now != null && !now.IsDisposed) now.Close(); now = new Toast(head, body, ground); now.Show(); }
        Toast(string h, string b, Color c)
        {
            head = h; body = (b ?? "").Replace("\r", " ").Replace("\n", " ");
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; DoubleBuffered = true; BackColor = c;
            Size = new Size(Look.S(360), Look.S(body.Length > 0 ? 84 : 56));
            var a = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(a.Right - Width - Look.S(16), a.Bottom - Height - Look.S(16));
            using (var p = Look.Round(new RectangleF(0, 0, Width, Height), Look.S(16))) Region = new Region(p);
            t.Tick += delegate { Close(); }; t.Start();
            Click += delegate { Close(); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } }
        protected override void OnFormClosed(FormClosedEventArgs e) { t.Dispose(); base.OnFormClosed(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var one = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            Look.Text(e.Graphics, head, Look.F(16, true), new Rectangle(Look.S(18), Look.S(body.Length > 0 ? 12 : 14), Width - Look.S(36), Look.S(28)), Color.White, one);
            if (body.Length > 0) Look.Text(e.Graphics, body, Look.F(15, false), new Rectangle(Look.S(18), Look.S(44), Width - Look.S(36), Look.S(26)), Color.White, one);
        }
    }

    class MenuColors : ProfessionalColorTable
    {
        static Color Hot { get { return Look.Hex(Look.Dark ? 0x21403b : 0xd7ebe6); } }
        public override Color ToolStripDropDownBackground { get { return Look.Card; } }
        public override Color ImageMarginGradientBegin { get { return Look.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Look.Card; } }
        public override Color ImageMarginGradientEnd { get { return Look.Card; } }
        public override Color MenuItemSelected { get { return Hot; } }
        public override Color MenuItemSelectedGradientBegin { get { return Hot; } }
        public override Color MenuItemSelectedGradientEnd { get { return Hot; } }
        public override Color MenuItemBorder { get { return Hot; } }
        public override Color MenuBorder { get { return Look.Line; } }
        public override Color SeparatorDark { get { return Look.Line; } }
        public override Color SeparatorLight { get { return Look.Line; } }
    }

    class MenuLook : ToolStripProfessionalRenderer
    {
        public MenuLook() : base(new MenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Tag is Color ? (Color)e.Item.Tag : e.Item.Enabled ? Look.Ink : Look.Sub;
            if (e.Item.Tag is Color) e.TextFont = Look.F(14, true);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Look.Sub;
            base.OnRenderArrow(e);
        }

        // Windows draws the (round) border on Windows 11; a square one drawn here would show at the corners.
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (Environment.OSVersion.Version.Build < 22000) base.OnRenderToolStripBorder(e);
        }

        // the highlighted item as a rounded box
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Look.Fill(e.Graphics, new RectangleF(Look.S(2), 0, e.Item.Width - Look.S(4) - 1, e.Item.Height - 1), Look.S(5), Look.Hex(Look.Dark ? 0x21403b : 0xd7ebe6));
        }
    }

    /// A yes / no question in the app's colours (the Windows message box stayed light in the dark theme).
    public sealed class AskForm : Form
    {
        public static bool Ask(Form owner, string title, string text, string yes, bool danger)
        {
            using (var f = new AskForm(owner, title, text, yes, danger)) return f.ShowDialog(owner) == DialogResult.OK;
        }

        AskForm(Form owner, string title, string text, string yes, bool danger)
        {
            Text = title; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Look.S(380), Look.S(168)); BackColor = Look.Bg; DoubleBuffered = true;
            if (owner != null && owner.Icon != null) Icon = owner.Icon;
            StartPosition = FormStartPosition.Manual;
            Rectangle over = owner != null && owner.Visible ? owner.Bounds : Screen.PrimaryScreen.WorkingArea;
            Location = new Point(over.X + (over.Width - Width) / 2, over.Y + (over.Height - Height) / 2);
            var h = new Label { Text = title, Font = Look.F(18, true), ForeColor = Look.Ink, BackColor = Look.Bg, UseMnemonic = false };
            h.SetBounds(Look.S(24), Look.S(20), Look.S(332), Look.S(30));
            var b = new Label { Text = text, Font = Look.F(14, false), ForeColor = Look.Sub, BackColor = Look.Bg, UseMnemonic = false };
            b.SetBounds(Look.S(24), Look.S(56), Look.S(332), Look.S(44));
            var ok = new Btn(yes, 15, true) { Face = danger ? Look.Danger : Look.Solid, ForeColor = danger && Look.Dark ? Look.On : Look.OnSolid, Radius = 18, DialogResult = DialogResult.OK };
            ok.SetBounds(Look.S(256), Look.S(114), Look.S(100), Look.S(38));
            var no = new Btn("Cancel", 15, true) { Face = Look.Card, ForeColor = Look.Ink, Radius = 18, DialogResult = DialogResult.Cancel };
            no.SetBounds(Look.S(146), Look.S(114), Look.S(100), Look.S(38));
            Controls.AddRange(new Control[] { h, b, ok, no });
            AcceptButton = ok; CancelButton = no;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Look.TitleBar(this); Look.Cloak(Handle, true); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); ActiveControl = null; Refresh(); Look.Cloak(Handle, false); }
    }

    /// The About popup, like the other apps: icon, name, version, what it does, who made it.
    public sealed class AboutForm : Form
    {
        public AboutForm(Icon icon, Rectangle over, bool owned)
        {
            Text = "About TwinClip"; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = !owned; TopMost = !owned;
            ClientSize = new Size(Look.S(400), Look.S(236)); BackColor = Look.Bg; DoubleBuffered = true;
            // placed by hand in the middle of the window, or of the screen with the tray: CenterScreen put it
            // at the top left when the main window was hidden
            StartPosition = FormStartPosition.Manual;
            Location = new Point(over.X + (over.Width - Width) / 2, over.Y + (over.Height - Height) / 2);
            if (icon != null) Icon = icon;
            var pic = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Look.Bg };
            pic.SetBounds(Look.S(24), Look.S(22), Look.S(52), Look.S(52));
            if (icon != null) using (var big = new Icon(icon, 64, 64)) pic.Image = big.ToBitmap();
            Controls.Add(pic);
            Add("TwinClip", 22, true, Look.Ink, 92, 20, 280, 32);
            Add("Version " + AppInfo.Version, 14, false, Look.Sub, 93, 52, 280, 22);
            Add("Copy text between your Android phone and this PC: directly on the same Wi-Fi, over the internet when away.", 14, false, Look.Ink, 24, 92, 352, 44);
            Add("Developed by Mostakim Alam", 15, true, Look.Main, 24, 146, 352, 24);
            var ok = new Btn("OK", 15, true) { Face = Look.Solid, ForeColor = Look.OnSolid, Radius = 18, DialogResult = DialogResult.OK };
            ok.SetBounds(Look.S(296), Look.S(184), Look.S(80), Look.S(38));
            Controls.Add(ok);
            AcceptButton = ok; CancelButton = ok;
        }

        void Add(string t, float px, bool bold, Color c, float x, float y, float w, float h)
        {
            var l = new Label { Text = t, Font = Look.F(px, bold), ForeColor = c, BackColor = Look.Bg, UseMnemonic = false };
            l.SetBounds(Look.S(x), Look.S(y), Look.S(w), Look.S(h));
            Controls.Add(l);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Look.TitleBar(this); Look.Cloak(Handle, true); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Refresh(); Look.Cloak(Handle, false); }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>界面的颜色和画法。尺寸都按 96 DPI 写，画的时候用 S 换算。</summary>
    internal static class Ui
    {
        public static readonly Color Back = Color.FromArgb(0xF3, 0xF5, 0xF5), Ink = Color.FromArgb(0x16, 0x21, 0x1F), Soft = Color.FromArgb(0x4A, 0x58, 0x56),
            Line = Color.FromArgb(0xD5, 0xDC, 0xDB), Edge = Color.FromArgb(0x8A, 0x97, 0x95), Dark = Color.FromArgb(0x0B, 0x3B, 0x47), DarkSoft = Color.FromArgb(0xBC, 0xD6, 0xDB),
            Teal = Color.FromArgb(0x0B, 0x6A, 0x7C), Tint = Color.FromArgb(0xE1, 0xEF, 0xF2), Chosen = Color.FromArgb(0xD3, 0xE6, 0xEA), Gold = Color.FromArgb(0xFF, 0xD1, 0x66),
            Off = Color.FromArgb(0x7F, 0x8C, 0x8A), Red = Color.FromArgb(0xB3, 0x26, 0x1E), Orange = Color.FromArgb(0xB4, 0x53, 0x09), Slate = Color.FromArgb(0x3F, 0x4A, 0x4D), Green = Color.FromArgb(0x0B, 0x8F, 0x6A),
            Amber = Color.FromArgb(0xD9, 0x77, 0x06); // 只用于状态圆点和图标，比 Orange 亮，和 Red 容易区分；文字用 Orange

        private static readonly float Factor = ReadFactor();
        private static float ReadFactor() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96F; }
        public static int S(int px) { return (int)Math.Round(px * Factor); }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>圆角方块；border 为 Empty 时不画边。</summary>
        public static void Box(Graphics g, Rectangle r, int radius, Color fill, Color border, int width = 1)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Math.Max(1, S(width));
            if (!border.IsEmpty) r = Rectangle.Inflate(r, -(w + 1) / 2, -(w + 1) / 2); else { r.Width--; r.Height--; }
            using (var p = Round(r, S(radius)))
            using (var b = new SolidBrush(fill))
            {
                g.FillPath(b, p);
                if (!border.IsEmpty) using (var pen = new Pen(border, w)) g.DrawPath(pen, p);
            }
        }

        /// <summary>让子控件始终留在 place 算出的位置。窗口缩放会直接改子控件的位置，所以显示时再放一次；缩放过程中不能动它，否则会被放大两次。</summary>
        public static void Pin(Control parent, Control child, Func<Point> place)
        {
            EventHandler put = delegate { child.Location = place(); parent.Invalidate(); };
            parent.Controls.Add(child);
            parent.SizeChanged += put; parent.HandleCreated += put;
        }

        public static Color Mix(Color a, Color b, float part) { return Color.FromArgb((int)(a.R + (b.R - a.R) * part), (int)(a.G + (b.G - a.G) * part), (int)(a.B + (b.B - a.B) * part)); }

        public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags more = TextFormatFlags.Default)
        {
            TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | more);
        }

        /// <summary>设置项的一行：标题、说明，以及和下一行之间的细线。</summary>
        public static void Row(Graphics g, Control c, string title, string hint, Font bold, int right)
        {
            g.Clear(c.Parent.BackColor);
            int x = S(3); right -= x; // 和卡片标题对齐
            int h = c.Font.Height, top = (c.Height - bold.Height - h) / 2;
            Text(g, title, bold, new Rectangle(x, top, right, bold.Height), c.Enabled ? Ink : Off);
            Text(g, hint, c.Font, new Rectangle(x, top + bold.Height, right, h + 2), c.Enabled ? Soft : Off);
            Control.ControlCollection all = c.Parent.Controls;
            if (all[all.Count - 1] != c) using (var p = new Pen(Ui.Line)) g.DrawLine(p, 0, c.Height - 1, c.Width, c.Height - 1);
        }
    }

    internal enum Look { Plain, Primary, Danger, Launch, OnDark, Nav, Chip }

    internal class FlatButton : Button
    {
        private Look look; private bool selected, over, down;
        public Look Look { get { return look; } set { if (look == value) return; look = value; Invalidate(); } }
        public bool Selected { get { return selected; } set { if (selected == value) return; selected = value; Invalidate(); } }
        /// <summary>靠右显示的小字。</summary>
        public string Aside = "";

        public FlatButton(string text, Look look = Look.Plain, Action click = null, bool focusable = true)
        {
            Text = text; this.look = look;
            UseMnemonic = false; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Padding = new Padding(8, 0, 8, 0); MinimumSize = new Size(0, look == Look.Nav ? 38 : 32); Margin = new Padding(0, 0, 6, 0);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, focusable);
            TabStop = focusable;
            if (click != null) Click += delegate { click(); };
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color fill = Color.White, text = Ui.Ink, edge = Ui.Edge;
            if (look == Look.Primary || look == Look.Plain && selected) { fill = edge = Ui.Teal; text = Color.White; }
            else if (look == Look.Danger) { text = edge = Ui.Red; }
            else if (look == Look.Launch) { fill = Ui.Gold; edge = Color.Empty; }
            else if (look == Look.OnDark) { fill = Parent.BackColor; text = Color.White; edge = Color.FromArgb(0x5E, 0x86, 0x90); }
            else if (look == Look.Nav) { fill = selected ? Ui.Chosen : Parent.BackColor; edge = Color.Empty; }
            else if (look == Look.Chip) { fill = selected ? Ui.Ink : Color.White; text = selected ? Color.White : Ui.Ink; edge = Color.Empty; }
            if (!Enabled) { if (look == Look.Primary) { fill = Color.White; edge = Ui.Edge; } fill = Ui.Mix(fill, Parent.BackColor, 0.6F); text = Ui.Off; if (look == Look.Launch) { bool dark = Parent.BackColor == Ui.Dark; fill = Parent.BackColor; edge = dark ? Color.FromArgb(0x5E, 0x86, 0x90) : Ui.Edge; text = dark ? Ui.DarkSoft : Ui.Soft; } }
            else if (over) fill = Ui.Mix(fill, text, down ? 0.16F : 0.07F);
            e.Graphics.Clear(Parent.BackColor);
            Ui.Box(e.Graphics, ClientRectangle, 7, fill, edge);
            var r = new Rectangle(Padding.Left, 0, Width - Padding.Horizontal, Height);
            int aside = Aside.Length == 0 ? 0 : TextRenderer.MeasureText(Aside, Font).Width;
            bool left = look == Look.Nav;
            using (var bold = new Font(Font, FontStyle.Bold))
                Ui.Text(e.Graphics, Text, look == Look.Primary || look == Look.Launch || selected ? bold : Font, new Rectangle(r.X, r.Y, r.Width - aside, r.Height), text, TextFormatFlags.VerticalCenter | (left ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
            if (aside > 0) Ui.Text(e.Graphics, Aside, Font, r, Enabled ? Ui.Soft : Ui.Off, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -Ui.S(3), -Ui.S(3)));
        }

        // 粗体比普通字宽一点，按粗体留位置，选中时不会截断。
        public override Size GetPreferredSize(Size proposed)
        {
            using (var bold = new Font(Font, FontStyle.Bold))
            {
                Size s = TextRenderer.MeasureText(Text, bold);
                return new Size(Math.Max(MinimumSize.Width, s.Width + Padding.Horizontal), Math.Max(MinimumSize.Height, s.Height + Ui.S(8)));
            }
        }
    }

    /// <summary>弹窗的公共样式，和主窗口一致。先放好内容，最后调用 Fill。</summary>
    internal class Dialog : Form
    {
        public Dialog(string title)
        {
            SuspendLayout(); // 控件都放好之后再统一缩放
            Text = title; Font = new Font("Microsoft YaHei UI", 9F); BackColor = Ui.Back; ForeColor = Ui.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        /// <summary>从上到下放内容，最下面一行是靠右的按钮。</summary>
        public void Fill(Control[] parts, params FlatButton[] buttons)
        {
            var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 12, 0, 0) };
            foreach (FlatButton b in buttons) { b.Margin = new Padding(6, 0, 0, 0); line.Controls.Add(b); }
            var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14) };
            foreach (Control c in parts) root.Controls.Add(c);
            root.Controls.Add(line);
            Controls.Add(root);
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(true);
        }

        public static FlatButton CloseButton(string text = "关闭") { return new FlatButton(text) { DialogResult = text == "关闭" ? DialogResult.OK : DialogResult.Cancel }; }
    }

    /// <summary>圆角卡片，内容从上到下排列。</summary>
    internal sealed class Card : TableLayoutPanel
    {
        public Card(Color back, params Control[] rows)
        {
            AutoSize = true; ColumnCount = 1; ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            BackColor = back; Dock = DockStyle.Fill; Padding = new Padding(12, 8, 12, 10); Margin = new Padding(0, 0, 0, 10);
            DoubleBuffered = true; ResizeRedraw = true;
            foreach (Control c in rows) { c.Anchor = AnchorStyles.Left | AnchorStyles.Right; Controls.Add(c); }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Ui.Box(e.Graphics, ClientRectangle, 10, BackColor, Color.Empty);
        }
    }

    /// <summary>一行开关：整行都能点。右侧可以再放一个控件。</summary>
    internal sealed class Switch : CheckBox
    {
        private string hint; private readonly Font bold;
        public string Hint { set { if (hint == value) return; hint = AccessibleDescription = value; Invalidate(); } }

        public Switch(string title, string hint, Control extra = null)
        {
            Text = title; this.hint = hint; AccessibleDescription = hint;
            AutoSize = false; Size = MinimumSize = new Size(100, 46); Margin = new Padding(0); Cursor = Cursors.Hand; UseMnemonic = false;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            bold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            if (extra != null) { extra.Cursor = Cursors.Default; Ui.Pin(this, extra, () => new Point(Track - extra.Width - Ui.S(16), (Height - extra.Height) / 2)); }
        }

        private int Track { get { return Width - Ui.S(42); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Row(g, this, Text, hint, bold, (Controls.Count > 0 ? Controls[0].Left : Track) - Ui.S(8));
            var r = new Rectangle(Track, (Height - Ui.S(22)) / 2, Ui.S(40), Ui.S(22));
            Ui.Box(g, r, 11, !Enabled ? Ui.Line : Checked ? Ui.Teal : Ui.Off, Color.Empty);
            int d = Ui.S(16), gap = Ui.S(3);
            g.FillEllipse(Brushes.White, Checked ? r.Right - d - gap - 1 : r.Left + gap, r.Top + gap, d - 1, d - 1);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(r, Ui.S(3), Ui.S(3)));
        }

        protected override void Dispose(bool disposing) { if (disposing) bold.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>一行说明，右侧放一个按钮或数字框。</summary>
    internal sealed class ActionRow : Control
    {
        private readonly string hint; private readonly Font bold;

        public ActionRow(string title, string hint, Control action)
        {
            Text = title; this.hint = hint;
            Size = MinimumSize = new Size(100, 46); Margin = new Padding(0);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            bold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            if (action is FlatButton) { action.AutoSize = false; action.Size = new Size(84, 32); } // 同一列的按钮一样宽
            action.AccessibleDescription = title + "。" + hint; action.Margin = new Padding(0);
            Ui.Pin(this, action, () => new Point(Width - action.Width, (Height - action.Height) / 2));
        }

        protected override void OnPaint(PaintEventArgs e) { Ui.Row(e.Graphics, this, Text, hint, bold, Controls[0].Left - Ui.S(8)); }
        protected override void Dispose(bool disposing) { if (disposing) bold.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>格子右上角的“智能”：关闭时空心，开启时实心。能点的范围比画出来的高一点。</summary>
    internal sealed class Pill : CheckBox
    {
        private bool over;

        public Pill()
        {
            Text = "智能"; AutoSize = false; Size = new Size(40, 24); Cursor = Cursors.Hand;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Color fill = Checked ? Ui.Teal : Parent.BackColor;
            if (over) fill = Ui.Mix(fill, Ui.Ink, 0.08F);
            bool focus = Focused && ShowFocusCues;
            Ui.Box(e.Graphics, Rectangle.Inflate(ClientRectangle, 0, -Ui.S(2)), 10, fill, focus ? Ui.Ink : Checked ? Ui.Teal : Ui.Off, focus ? 2 : 1);
            using (var small = new Font(Font.FontFamily, 8F))
                Ui.Text(e.Graphics, Text, small, ClientRectangle, Checked ? Color.White : Ui.Soft, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }
    }

    /// <summary>点一下再按键即可录入的输入框；Backspace 清除。</summary>
    internal sealed class KeyBox : TextBox
    {
        private static readonly float[] Sizes = { 12F, 10F, 9F, 8F, 7F };

        public KeyBox() { ReadOnly = true; BorderStyle = BorderStyle.None; BackColor = Color.White; ForeColor = Ui.Ink; ShortcutsEnabled = false; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SendMessage(Handle, 0x1501, (IntPtr)1, "未设置"); } // EM_SETCUEBANNER

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); FitText(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); FitText(); }

        /// <summary>组合键太长时缩小字号。</summary>
        private void FitText()
        {
            foreach (float size in Sizes)
            {
                var f = new Font("Microsoft YaHei UI", size, FontStyle.Bold);
                if (size > Sizes[Sizes.Length - 1] && TextRenderer.MeasureText(Text, f, Size.Empty, TextFormatFlags.NoPadding).Width > Width - Ui.S(4)) { f.Dispose(); continue; }
                if (Font.Equals(f)) f.Dispose(); else Font = f;
                return;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Tab || key == Keys.Escape || keyData == (Keys.Alt | Keys.F4))
                return base.ProcessCmdKey(ref msg, keyData);
            if (key == Keys.Back) { Text = ""; return true; }
            if (KeyCombo.IsBindable((int)key)) SetKey((int)key);
            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Focused) return;
            if (e.Button == MouseButtons.Middle) SetKey(4);
            else if (e.Button == MouseButtons.XButton1) SetKey(5);
            else if (e.Button == MouseButtons.XButton2) SetKey(6);
        }

        private void SetKey(int vk)
        {
            Keys m = ModifierKeys;
            Text = new KeyCombo(vk, (m & Keys.Control) != 0, (m & Keys.Alt) != 0, (m & Keys.Shift) != 0).ToString();
        }
    }

    /// <summary>一个按键格子：名称、“智能”和按键。整格都能点；和别的按键重复时变红。</summary>
    internal sealed class KeyCell : Panel
    {
        public readonly KeyBox Box; public readonly string Title;
        private readonly Pill pill; private bool clash;

        /// <param name="inside">名称写在格子里；否则由外面另写。</param>
        public KeyCell(string title, KeyBox box, Pill pill, bool inside)
        {
            Title = title; Box = box; this.pill = pill; Inside = inside;
            Size = MinimumSize = new Size(80, inside ? 60 : 32); Margin = new Padding(3); BackColor = Color.White; Cursor = Cursors.Hand;
            DoubleBuffered = true; ResizeRedraw = true;
            box.AccessibleName = title; Controls.Add(box);
            if (pill != null) { pill.AccessibleName = title + " 智能施法"; Controls.Add(pill); }
            box.Enter += delegate { Recolor(); }; box.Leave += delegate { Recolor(); };
            Click += delegate { box.Focus(); };
        }

        private bool Inside { get; set; }
        public bool Clash { get { return clash; } set { if (clash == value) return; clash = value; Recolor(); } }

        private void Recolor()
        {
            BackColor = Box.BackColor = Box.Focused ? Ui.Tint : Color.White;
            Box.ForeColor = clash ? Ui.Red : Ui.Ink;
            Invalidate(true);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Ui.S(8);
            int top = Inside ? Ui.S(6) + Font.Height : 0;
            Box.Width = Width - 2 * x;
            Box.Location = new Point(x, top + (Height - Ui.S(Inside ? 4 : 0) - top - Box.Height) / 2);
            if (pill != null) pill.Location = new Point(Width - pill.Width - Ui.S(6), Ui.S(4));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Ui.Box(e.Graphics, ClientRectangle, 7, BackColor, clash ? Ui.Red : Box.Focused ? Ui.Teal : Ui.Edge, clash || Box.Focused ? 2 : 1);
            if (Inside) Ui.Text(e.Graphics, Title, Font, new Rectangle(Ui.S(8), Ui.S(6), Width, Font.Height + 2), Ui.Soft);
        }
    }
}
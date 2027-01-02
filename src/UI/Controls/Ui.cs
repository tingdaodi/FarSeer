using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>画法。颜色、字号和间距在 Theme.cs。尺寸都按 96 DPI 写，画的时候用 S 换算。</summary>
    internal static partial class Ui
    {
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

        private static readonly Graphics Measuring = Graphics.FromHwnd(IntPtr.Zero);

        /// <summary>文字不留边时的大小。MeasureText 不传 Graphics 时会忽略 NoPadding，量出来偏宽。</summary>
        public static Size Measure(string s, Font f, int most, TextFormatFlags flags) { return TextRenderer.MeasureText(Measuring, s, f, new Size(most, int.MaxValue), flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix); }

        /// <summary>设置项的一行：标题、说明，以及和下一行之间的细线。</summary>
        public static void Row(Graphics g, Control c, string title, string hint, int right, bool hero = false)
        {
            g.Clear(c.Parent.BackColor);
            Font big = Fonts.Get(hero ? Fonts.Hero : Fonts.Row, hero);
            int h = c.Font.Height, top = (c.Height - big.Height - h) / 2;
            Text(g, title, big, new Rectangle(0, top, right, big.Height), c.Enabled ? Ink : Off);
            Text(g, hint, c.Font, new Rectangle(0, top + big.Height, right, h + 2), c.Enabled ? Soft : Off);
            Control.ControlCollection all = c.Parent.Controls;
            if (c.Parent is Card && all[all.Count - 1] != c) using (var p = new Pen(Line)) g.DrawLine(p, 0, c.Height - 1, c.Width, c.Height - 1);
        }

        /// <summary>小卡片：名称、当前值、说明。</summary>
        public static void Tile(Graphics g, Control c, string title, string value, string detail, int right)
        {
            g.Clear(c.Parent.BackColor);
            Box(g, c.ClientRectangle, Sizes.Round, Back, HighContrast ? Ink : Color.Empty);
            Font big = Fonts.Get(Fonts.Title, true);
            int x = S(Space.Group), h = c.Font.Height, top = (c.Height - 2 * h - big.Height) / 2;
            Text(g, title, c.Font, new Rectangle(x, top, right - x, h), Soft);
            Text(g, value, big, new Rectangle(x, top + h, right - x, big.Height), c.Enabled ? Ink : Off);
            Text(g, detail, c.Font, new Rectangle(x, top + h + big.Height, right - x, h + 2), Soft);
        }

        /// <summary>下拉列表和列表框里的一项。</summary>
        public static void Item(DrawItemEventArgs e, string text, Font font)
        {
            bool on = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(on ? Chosen : Panel)) e.Graphics.FillRectangle(b, e.Bounds);
            int x = S(Space.Near);
            Text(e.Graphics, text, font, new Rectangle(e.Bounds.X + x, e.Bounds.Y, e.Bounds.Width - 2 * x, e.Bounds.Height), on ? OnChosen : Ink, TextFormatFlags.VerticalCenter);
        }

        /// <summary>向下的小箭头，x、y 是中心。</summary>
        public static void Arrow(Graphics g, int x, int y, Color c)
        {
            float d = S(4);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(c, Math.Max(1, S(1)) * 1.3F)) g.DrawLines(p, new[] { new PointF(x - d, y - d / 2), new PointF(x, y + d / 2), new PointF(x + d, y - d / 2) });
        }

        /// <summary>键盘焦点：控件内侧的一圈线。</summary>
        public static void Focus(Graphics g, Rectangle r, Color c) { Box(g, Rectangle.Inflate(r, -S(3), -S(3)), Sizes.Round - 3, Color.Transparent, c, 2); }

        /// <summary>同一列的按钮一样宽。</summary>
        public static void FixButton(Control c, int width) { if (c is FlatButton) { c.AutoSize = false; c.Padding = new Padding(Space.Near, Space.None, Space.Near, Space.None); c.Size = new Size(width, Sizes.Control); } }
    }

    internal enum Look { Plain, Primary, Danger, Launch, OnDark, Nav, Chip, Text }

    internal class FlatButton : Button
    {
        private Look look; private bool selected, over, down;
        public Look Look { get { return look; } set { if (look == value) return; look = value; Invalidate(); } }
        public bool Selected { get { return selected; } set { if (selected == value) return; selected = value; Invalidate(); } }
        /// <summary>靠右显示的小字。</summary>
        public string Aside = "";
        /// <summary>右侧画一个向下的箭头，表示点了会打开菜单。</summary>
        public bool Arrow;

        public FlatButton(string text, Look look = Look.Plain, Action click = null, bool focusable = true)
        {
            Text = text; this.look = look;
            UseMnemonic = false; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Font = Fonts.Get(Fonts.Body); Padding = new Padding(Space.Group, Space.None, Space.Group, Space.None); MinimumSize = new Size(0, look == Look.Nav ? Sizes.Nav : Sizes.Control); Margin = new Padding(Space.None);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, focusable);
            TabStop = focusable;
            if (click != null) Click += delegate { click(); };
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }

        private Font Strong(bool on) { return Fonts.Get(look == Look.Nav ? Fonts.Row : Font.SizeInPoints, on); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = Parent.BackColor, fill = Ui.Panel, text = Ui.Ink, edge = Ui.Edge;
            bool dark = back == Ui.Dark && !Ui.HighContrast;
            if (look == Look.Primary || look == Look.Plain && selected) { fill = edge = Ui.Teal; text = Ui.OnTeal; }
            else if (look == Look.Danger) { text = edge = Ui.Red; }
            else if (look == Look.Launch) { fill = Ui.Gold; text = Ui.OnGold; edge = Color.Empty; }
            else if (look == Look.OnDark) { fill = back; text = Ui.OnDark; edge = Ui.DarkEdge; }
            else if (look == Look.Nav) { fill = selected ? Ui.Chosen : back; text = selected ? Ui.OnChosen : Ui.Ink; edge = Color.Empty; }
            else if (look == Look.Chip) { fill = selected ? Ui.Ink : Ui.Panel; text = selected ? Ui.Panel : Ui.Ink; edge = Color.Empty; }
            else if (look == Look.Text) { fill = back; text = Ui.HighContrast ? Ui.Ink : Ui.Teal; edge = Color.Empty; }
            if (!Enabled)
            {
                if (look == Look.Launch) { fill = back; edge = dark ? Ui.DarkEdge : Ui.Edge; text = dark ? Ui.DarkSoft : Ui.Soft; } // “游戏运行中”是要给人看的
                else { if (look == Look.Primary) { fill = Ui.Panel; edge = Ui.Edge; } fill = Ui.Mix(fill, back, 0.6F); if (edge != Color.Empty) edge = Ui.Mix(edge, back, 0.4F); text = Ui.Off; }
            }
            else if (over) fill = Ui.Mix(fill, text, down ? 0.16F : 0.07F);
            g.Clear(back);
            Ui.Box(g, ClientRectangle, Sizes.Round, fill, edge);
            bool left = look == Look.Nav, strong = look == Look.Primary || look == Look.Launch || selected;
            var r = new Rectangle(look == Look.Text ? 0 : Padding.Left, 0, Width - (look == Look.Text ? 0 : Padding.Horizontal), Height);
            if (Arrow) { Ui.Arrow(g, r.Right - Ui.S(4), Height / 2, text); r.Width -= Ui.S(12); }
            int aside = Aside.Length == 0 ? 0 : TextRenderer.MeasureText(Aside, Font).Width;
            Ui.Text(g, Text, Strong(strong), new Rectangle(r.X, r.Y, r.Width - aside, r.Height), text, TextFormatFlags.VerticalCenter | (left ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
            if (aside > 0) Ui.Text(g, Aside, Font, r, !Enabled ? Ui.Off : selected ? Ui.Mix(text, fill, 0.2F) : Ui.Soft, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            if (!Focused || !ShowFocusCues) return;
            if (look == Look.Text) using (var b = new SolidBrush(text)) g.FillRectangle(b, 0, Height - Ui.S(2), Width, Ui.S(2)); // 文字占满了宽度，画圈会压到字
            else Ui.Focus(g, ClientRectangle, look == Look.Plain && !selected || look == Look.Danger ? Ui.Teal : text);
        }

        // 粗体比普通字宽一点，按粗体留位置，选中时不会截断。
        public override Size GetPreferredSize(Size proposed)
        {
            if (look == Look.Text) return new Size(Ui.Measure(Text, Font, int.MaxValue, TextFormatFlags.SingleLine).Width, Math.Max(MinimumSize.Height, Font.Height)); // 和上下的文字对齐
            Size s = TextRenderer.MeasureText(Text, Strong(true));
            return new Size(Math.Max(MinimumSize.Width, s.Width + Padding.Horizontal + (Arrow ? Ui.S(12) : 0)), Math.Max(MinimumSize.Height, s.Height + Ui.S(8)));
        }

        private Timer flash; private string normal;
        /// <summary>按钮上短暂显示结果，例如“已复制 ✓”，不用再弹窗口。</summary>
        public void Flash(string text)
        {
            if (flash == null)
            {
                flash = new Timer { Interval = 2000 };
                flash.Tick += delegate { flash.Stop(); Text = normal; };
                Disposed += delegate { flash.Dispose(); };
            }
            if (!flash.Enabled) normal = Text;
            MinimumSize = Size; // 换成短文字时按钮不缩小
            Text = text; flash.Stop(); flash.Start();
        }
    }

    /// <summary>格子右上角的“智能”：关闭时浅灰，开启时青色。能点的范围比画出来的高一点。</summary>
    internal sealed class Pill : CheckBox
    {
        private bool over;

        public Pill()
        {
            Text = "智能"; AutoSize = false; Font = Fonts.Get(Fonts.Small); Margin = new Padding(Space.None); Size = new Size(40, 24); Cursor = Cursors.Hand;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Color fill = Checked ? Ui.Teal : Ui.Quiet;
            if (over) fill = Ui.Mix(fill, Ui.Ink, 0.08F);
            bool focus = Focused && ShowFocusCues;
            Ui.Box(e.Graphics, Rectangle.Inflate(ClientRectangle, 0, -Ui.S(3)), 9, fill, focus || Ui.HighContrast ? Ui.Ink : Color.Empty, focus ? 2 : 1);
            Ui.Text(e.Graphics, Text, Font, ClientRectangle, Checked ? Ui.OnTeal : Ui.Soft, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }
    }

    /// <summary>点一下再按键即可录入的输入框；Backspace 清除。</summary>
    internal sealed class KeyBox : TextBox
    {
        private static readonly float[] Sizes = { 12F, 10F, 9F, 8F, 7F };

        public KeyBox() { ReadOnly = true; BorderStyle = BorderStyle.None; BackColor = Ui.Panel; ForeColor = Ui.Ink; Margin = new Padding(Space.None); ShortcutsEnabled = false; }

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
    internal sealed class KeyCell : Panel, IFrame
    {
        public readonly KeyBox Box; public readonly string Title;
        private readonly Pill pill; private bool clash;

        /// <param name="inside">名称写在格子里；否则由外面另写。</param>
        public KeyCell(string title, KeyBox box, Pill pill, bool inside)
        {
            Title = title; Box = box; this.pill = pill; Inside = inside;
            Size = MinimumSize = new Size(80, inside ? 58 : Sizes.Control); Margin = new Padding(Space.None); BackColor = Ui.Panel; Font = Fonts.Get(Fonts.Body); Cursor = Cursors.Hand;
            DoubleBuffered = true; ResizeRedraw = true;
            box.AccessibleName = title; Controls.Add(box);
            if (pill != null) { pill.AccessibleName = title + " 智能施法"; Controls.Add(pill); }
            box.Enter += delegate { Recolor(); }; box.Leave += delegate { Recolor(); };
            Click += delegate { box.Focus(); };
        }

        private bool Inside { get; set; }
        /// <summary>这一格开了智能施法。</summary>
        public bool Smart { get { return pill != null && pill.Checked; } }
        public bool Clash { get { return clash; } set { if (clash == value) return; clash = value; Recolor(); } }

        private void Recolor()
        {
            BackColor = Box.BackColor = Box.Focused ? Ui.Tint : Ui.Panel;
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
            Ui.Box(e.Graphics, ClientRectangle, Sizes.Round, BackColor, clash ? Ui.Red : Box.Focused ? Ui.Teal : Inside ? Ui.CellEdge : Ui.Edge, clash || Box.Focused ? 2 : 1);
            if (Inside) Ui.Text(e.Graphics, Title, Font, new Rectangle(Ui.S(8), Ui.S(6), Width, Font.Height + 2), Ui.Soft);
        }
    }
}
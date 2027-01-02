using System;
using System.Drawing;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>排版用的积木。页面和弹窗用它们拼，不用自己写间距。</summary>
    internal static class Blocks
    {
        public static Label Words(string text, Color? color = null, float size = Fonts.Body, bool strong = false)
        {
            return new TextLabel { Text = text, AutoSize = true, ForeColor = color ?? Ui.Ink, Font = Fonts.Get(size, strong), Margin = new Padding(Space.None) };
        }

        public static TableLayoutPanel Table(int columns) { return new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = columns, Margin = new Padding(Space.None) }; }

        /// <summary>从左到右排成一行，垂直居中。</summary>
        public static FlowLayoutPanel Line(int gap, params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(Space.None), Anchor = AnchorStyles.Left };
            for (int i = 0; i < controls.Length; i++) { controls[i].Anchor = AnchorStyles.Left; controls[i].Margin = new Padding(i == 0 ? Space.None : gap, Space.None, Space.None, Space.None); row.Controls.Add(controls[i]); }
            return row;
        }

        /// <summary>从上到下排，每个都占满宽度。</summary>
        public static TableLayoutPanel Stack(int gap, params Control[] controls)
        {
            TableLayoutPanel t = Table(1);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            for (int i = 0; i < controls.Length; i++) { controls[i].Anchor = AnchorStyles.Left | AnchorStyles.Right; controls[i].Margin = new Padding(Space.None, Space.None, Space.None, i < controls.Length - 1 ? gap : Space.None); t.Controls.Add(controls[i]); }
            return t;
        }

        /// <summary>等宽的几列，从左到右、从上到下放；只在格子之间留空，四边和卡片内容对齐。</summary>
        public static TableLayoutPanel Grid(int columns, int gap, params Control[] controls)
        {
            var share = new float[columns];
            for (int i = 0; i < columns; i++) share[i] = 1;
            return Grid(share, gap, controls);
        }

        /// <summary>按 share 的比例分列。</summary>
        public static TableLayoutPanel Grid(float[] share, int gap, params Control[] controls)
        {
            int n = share.Length, rows = (controls.Length + n - 1) / n;
            TableLayoutPanel t = Table(2 * n - 1);
            t.Anchor = AnchorStyles.Left | AnchorStyles.Right; t.RowCount = rows;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, gap)); // 空列当间隔，这样各列内容一样宽
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F * share[i]));
            }
            for (int i = 0; i < controls.Length; i++)
            {
                controls[i].Margin = new Padding(Space.None, Space.None, Space.None, i / n < rows - 1 ? gap : Space.None);
                controls[i].Anchor = AnchorStyles.Left | AnchorStyles.Right | (controls[i] is Card ? AnchorStyles.Top | AnchorStyles.Bottom : AnchorStyles.None);
                t.Controls.Add(controls[i], i % n * 2, i / n);
            }
            return t;
        }

        /// <summary>一组设置的标题，旁边可以有一句说明，右端可以放一个控件。</summary>
        public static Control Head(string title, string aside = "", Control right = null)
        {
            TableLayoutPanel t = Table(3);
            t.RowCount = 1; t.Margin = new Padding(Space.None, Space.None, Space.None, Space.Tight);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Label name = Words(title, null, Fonts.Title, true), more = Words(aside, Ui.Soft);
            name.Anchor = more.Anchor = AnchorStyles.Left; more.Margin = new Padding(Space.Group, Space.Tight, Space.None, Space.None);
            t.Controls.Add(name, 0, 0); t.Controls.Add(more, 1, 0);
            if (right != null) { right.Anchor = AnchorStyles.Right; right.Margin = new Padding(Space.None); t.Controls.Add(right, 2, 0); }
            return t;
        }
    }

    /// <summary>文字从控件最左边开始画。系统的 Label 会留几像素空白，字号越大越多，和别的控件对不齐。</summary>
    internal sealed class TextLabel : Label
    {
        public TextLabel() { UseMnemonic = false; SetStyle(ControlStyles.ResizeRedraw, true); }

        private string text; private int width; private Font font; private Size size; // 上次量的结果

        private TextFormatFlags Flags { get { return TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | (AutoSize ? TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl : TextFormatFlags.SingleLine | TextFormatFlags.PathEllipsis); } }

        public override Size GetPreferredSize(Size proposed)
        {
            if (Text.Length == 0) return new Size(0, Font.Height);
            int most = MaximumSize.Width > 0 ? MaximumSize.Width : int.MaxValue;
            if (Text == text && most == width && Font.Equals(font)) return size; // 排版时会问很多次
            text = Text; width = most; font = Font;
            return size = Ui.Measure(Text, Font, most, Flags);
        }

        protected override void OnPaint(PaintEventArgs e) { TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, Flags); }
    }

    /// <summary>圆角卡片，内容从上到下排列。</summary>
    internal sealed class Card : TableLayoutPanel
    {
        public Card(Color back, params Control[] rows)
        {
            AutoSize = true; ColumnCount = 1; ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            BackColor = back; Dock = DockStyle.Fill; Padding = new Padding(Space.Edge, Space.Group, Space.Edge, Space.Group); Margin = new Padding(Space.None, Space.None, Space.None, Space.Group);
            DoubleBuffered = true; ResizeRedraw = true;
            foreach (Control c in rows) { c.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(c); } // 卡片被拉高时，内容仍从上往下排
        }

        public Card(params Control[] rows) : this(Ui.Panel, rows) { }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Ui.Box(e.Graphics, ClientRectangle, Sizes.CardRound, BackColor, Ui.HighContrast ? Ui.Ink : Color.Empty);
        }
    }

    /// <summary>一行开关：整行都能点。右侧可以再放一个控件。</summary>
    internal sealed class Switch : CheckBox
    {
        private string hint;
        public string Hint { set { if (hint == value) return; hint = AccessibleDescription = value; Invalidate(); } }
        /// <summary>画成小卡片，并写出现在的状态：关闭时的文字、打开时的文字。为 null 时是普通的一行。</summary>
        private readonly string[] states;

        public Switch(string title, string hint, Control extra = null, string[] states = null)
        {
            Text = title; this.hint = hint; AccessibleDescription = hint; this.states = states;
            AutoSize = false; Size = MinimumSize = new Size(100, states == null ? Sizes.Row : Tile.High); Margin = new Padding(Space.None); Cursor = Cursors.Hand; UseMnemonic = false; Font = Fonts.Get(Fonts.Body);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            if (extra != null) { extra.Cursor = Cursors.Default; Ui.Pin(this, extra, () => new Point(Track - extra.Width - Ui.S(Space.Edge), (Height - extra.Height) / 2)); }
        }

        private int Track { get { return Width - Ui.S(states == null ? 40 : 40 + Space.Group); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (states == null) Ui.Row(g, this, Text, hint, (Controls.Count > 0 ? Controls[0].Left : Track) - Ui.S(Space.Edge));
            else Ui.Tile(g, this, Text, states[Checked ? 1 : 0], hint, Track - Ui.S(Space.Near));
            var r = new Rectangle(Track, (Height - Ui.S(22)) / 2, Ui.S(40), Ui.S(22));
            bool hollow = Ui.HighContrast && !Checked; // 高对比度时靠空心、实心区分
            Ui.Box(g, r, 11, !Enabled ? Ui.Muted : Checked ? Ui.Teal : hollow ? Ui.Panel : Ui.Off, hollow ? Ui.Ink : Color.Empty);
            int d = Ui.S(16), gap = Ui.S(3);
            using (var knob = new SolidBrush(hollow ? Ui.Ink : Ui.OnTeal)) g.FillEllipse(knob, Checked ? r.Right - d - gap - 1 : r.Left + gap, r.Top + gap, d - 1, d - 1);
            if (Focused && ShowFocusCues) Ui.Box(g, Rectangle.Inflate(r, Ui.S(3), Ui.S(3)), 14, Color.Transparent, Ui.Ink, 2);
        }
    }

    /// <summary>一行说明，右侧放一个按钮或数字框。</summary>
    internal sealed class ActionRow : Control
    {
        private readonly string hint; private readonly bool hero;

        /// <param name="hero">每页最重要的那一项，标题更大。</param>
        public ActionRow(string title, string hint, Control action, bool hero = false)
        {
            Text = title; this.hint = hint; this.hero = hero; Font = Fonts.Get(Fonts.Body);
            Size = MinimumSize = new Size(100, Sizes.Row); Margin = new Padding(Space.None);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            Ui.FixButton(action, hero ? 104 : 84);
            action.AccessibleDescription = title + "。" + hint; action.Margin = new Padding(Space.None);
            Ui.Pin(this, action, () => new Point(Width - action.Width, (Height - action.Height) / 2));
        }

        protected override void OnPaint(PaintEventArgs e) { Ui.Row(e.Graphics, this, Text, hint, Controls[0].Left - Ui.S(Space.Edge), hero); }
    }

    /// <summary>不常改的设置：小卡片，直接写出当前值，右侧一个按钮。</summary>
    internal sealed class Tile : Control
    {
        public const int High = 84;
        private string value = "", detail = "";
        public string Value { get { return value; } }
        public string Detail { get { return detail; } }
        private readonly FlatButton action;

        public Tile(string title, FlatButton action)
        {
            Text = title; this.action = action; Font = Fonts.Get(Fonts.Body); BackColor = Ui.Back; // 按钮的四角用这个颜色
            Size = MinimumSize = new Size(100, High); Margin = new Padding(Space.None);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            Ui.FixButton(action, 64); action.Margin = new Padding(Space.None);
            Ui.Pin(this, action, () => new Point(Width - action.Width - Ui.S(Space.Group), (Height - action.Height) / 2));
        }

        public void Show(string value, string detail)
        {
            if (this.value == value && this.detail == detail) return;
            this.value = value; this.detail = detail;
            action.AccessibleDescription = Text + "，现在是" + value + "。" + detail;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) { Ui.Tile(e.Graphics, this, Text, value, detail, action.Left - Ui.S(Space.Near)); }
    }
}

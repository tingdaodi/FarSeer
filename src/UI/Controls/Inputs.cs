using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>自己画边框、里面装一个系统输入控件的外壳。测试据此判断里面的系统控件是不是包装过的。</summary>
    internal interface IFrame { }

    /// <summary>下拉框。仍是系统控件，键盘操作和读屏都不变，只重画外观。</summary>
    internal sealed class Select : ComboBox
    {
        private bool over;

        public Select()
        {
            DropDownStyle = ComboBoxStyle.DropDownList; DrawMode = DrawMode.OwnerDrawFixed; FlatStyle = FlatStyle.Flat; Font = Fonts.Get(Fonts.Body);
            ItemHeight = Ui.S(Sizes.Control) - 6; // 系统会再加 6 像素的边。窗口缩放不管这个值，所以直接写缩放后的
            Margin = new Padding(Space.None); BackColor = Ui.Panel; ForeColor = Ui.Ink; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            bool focus = Focused || DroppedDown;
            Ui.Box(g, ClientRectangle, Sizes.Round, over && Enabled ? Ui.Mix(Ui.Panel, Ui.Ink, 0.05F) : Ui.Panel, focus ? Ui.Teal : Ui.Edge, focus ? 2 : 1);
            int x = Ui.S(Space.Group), arrow = Ui.S(28);
            Ui.Text(g, SelectedIndex < 0 ? "" : GetItemText(SelectedItem), Font, new Rectangle(x, 0, Width - x - arrow, Height), Enabled ? Ui.Ink : Ui.Off, TextFormatFlags.VerticalCenter);
            Ui.Arrow(g, Width - arrow / 2 - Ui.S(2), Height / 2, Enabled ? Ui.Soft : Ui.Off);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if ((e.State & DrawItemState.ComboBoxEdit) != 0) { Invalidate(); return; } // 收起时的那一格由 OnPaint 画
            if (e.Index >= 0) Ui.Item(e, GetItemText(Items[e.Index]), Font);
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
    }

    /// <summary>圆角边框里放一个没有边框的系统控件；获得焦点时边框变色。</summary>
    internal abstract class Framed : Panel, IFrame
    {
        protected readonly Control Inner;

        protected Framed(Control inner)
        {
            Inner = inner; DoubleBuffered = true; ResizeRedraw = true;
            Margin = inner.Margin = new Padding(Space.None); BackColor = inner.BackColor = Ui.Panel; inner.ForeColor = Ui.Ink; inner.Font = Fonts.Get(Fonts.Body);
            Controls.Add(inner);
            inner.GotFocus += delegate { Invalidate(); }; inner.LostFocus += delegate { Invalidate(); };
            Click += delegate { inner.Focus(); };
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Ui.Box(e.Graphics, ClientRectangle, Sizes.Round, Ui.Panel, Inner.Focused ? Ui.Teal : Ui.Edge, Inner.Focused ? 2 : 1);
        }
    }

    /// <summary>单行文字输入框。</summary>
    internal sealed class TextField : Framed
    {
        public readonly TextBox Box;

        public TextField(string name, string text, string placeholder) : base(new TextBox { BorderStyle = BorderStyle.None, Text = text })
        {
            Box = (TextBox)Inner; Box.AccessibleName = name; Cursor = Cursors.IBeam;
            Size = new Size(260, Sizes.Control);
            Box.HandleCreated += delegate { SendMessage(Box.Handle, 0x1501, (IntPtr)1, placeholder); }; // EM_SETCUEBANNER
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Ui.S(Space.Group);
            Inner.SetBounds(x, (Height - Inner.Height) / 2, Width - 2 * x, Inner.Height);
        }
    }

    /// <summary>整数框，两侧是加减按钮；也可以直接输入，或用上下键、滚轮。</summary>
    internal sealed class NumberBox : Framed
    {
        private readonly TextBox box; private readonly int min, max, step; private readonly Timer repeat = new Timer();
        private int value, side, over; // side、over：-1 减号，1 加号

        public NumberBox(string name, int min, int max, int step) : base(new TextBox { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, MaxLength = 6 })
        {
            box = (TextBox)Inner; this.min = min; this.max = max; this.step = step; value = min; box.Text = min.ToString();
            box.AccessibleName = name; box.AccessibleRole = AccessibleRole.SpinButton;
            Size = new Size(112, Sizes.Control);
            box.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
            box.KeyDown += (s, e) => { int d = e.KeyCode == Keys.Up ? 1 : e.KeyCode == Keys.Down ? -1 : 0; if (d != 0) { Step(d); e.Handled = true; } };
            box.MouseWheel += (s, e) => { if (box.Focused) Step(Math.Sign(e.Delta)); };
            box.Leave += delegate { Value = Value; }; // 超出范围的改成最接近的
            repeat.Tick += delegate { repeat.Interval = 60; Step(side); };
        }

        /// <summary>正在输入、还不完整时，返回最接近的有效值，但不改动框里的文字。</summary>
        public int Value
        {
            get { int n; return int.TryParse(box.Text, out n) ? Math.Max(min, Math.Min(max, n)) : value; }
            set { this.value = Math.Max(min, Math.Min(max, value)); string t = this.value.ToString(); if (box.Text != t) box.Text = t; }
        }

        internal void Step(int direction) { Value = Value + direction * step; }

        private int Button { get { return Ui.S(30); } }
        private int SideAt(int x) { return x < Button ? -1 : x >= Width - Button ? 1 : 0; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            side = e.Button == MouseButtons.Left && Enabled ? SideAt(e.X) : 0;
            box.Focus();
            if (side == 0) return;
            Step(side); repeat.Interval = 400; repeat.Start(); Invalidate(); // 按住不放时连续加减
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Release(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) Release(); }
        private void Release() { repeat.Stop(); side = 0; Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(SideAt(e.X)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(0); }
        private void Hover(int n) { Cursor = n == 0 ? Cursors.IBeam : Cursors.Hand; if (over == n) return; over = n; Invalidate(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Button + Ui.S(4);
            Inner.SetBounds(x, (Height - Inner.Height) / 2, Width - 2 * x, Inner.Height);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            base.OnPaintBackground(e);
            int edge = Ui.S(2);
            using (GraphicsPath round = Ui.Round(Rectangle.Inflate(ClientRectangle, -edge, -edge), Ui.S(Sizes.Round - 2)))
            {
                g.SetClip(round);
                foreach (int n in new[] { -1, 1 })
                {
                    var r = new Rectangle(n < 0 ? 0 : Width - Button, 0, Button, Height);
                    using (var b = new SolidBrush(over == n ? Ui.Mix(Ui.Quiet, Ui.Ink, side == n ? 0.2F : 0.1F) : Ui.Quiet)) g.FillRectangle(b, r);
                    int cx = r.X + r.Width / 2, cy = r.Height / 2, half = Ui.S(4);
                    g.SmoothingMode = SmoothingMode.None;
                    using (var p = new Pen(Enabled ? Ui.Ink : Ui.Off, Math.Max(1, Ui.S(1))))
                    {
                        g.DrawLine(p, cx - half, cy, cx + half, cy);
                        if (n > 0) g.DrawLine(p, cx, cy - half, cx, cy + half);
                    }
                }
                g.ResetClip();
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) repeat.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>一直展开的单选列表。</summary>
    internal sealed class PickList : Framed
    {
        public readonly ListBox List;

        public PickList(string name) : base(new ListBox { BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed })
        {
            List = (ListBox)Inner; List.AccessibleName = name; List.ItemHeight = Ui.S(28); // 窗口缩放不管这个值
            Padding = new Padding(Space.Tight); List.Dock = DockStyle.Fill;
            List.DrawItem += (s, e) => { if (e.Index >= 0) Ui.Item(e, List.GetItemText(List.Items[e.Index]), List.Font); };
            List.SelectedIndexChanged += delegate { List.Invalidate(); };
        }
    }

    /// <summary>勾选框。</summary>
    internal sealed class Check : CheckBox
    {
        public Check(string text)
        {
            Text = text; AutoSize = true; UseMnemonic = false; Cursor = Cursors.Hand; Margin = new Padding(Space.None); Font = Fonts.Get(Fonts.Body);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public override Size GetPreferredSize(Size proposed) { return new Size(Ui.S(18 + Space.Near) + TextRenderer.MeasureText(Text, Font).Width, Ui.S(24)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            int d = Ui.S(18), x = d + Ui.S(Space.Near);
            var r = new Rectangle(0, (Height - d) / 2, d, d);
            bool focus = Focused && ShowFocusCues;
            Ui.Box(g, r, 4, Checked ? Ui.Teal : Ui.Panel, focus ? Ui.Ink : Checked ? Ui.Teal : Ui.Edge, focus ? 2 : 1);
            if (Checked) using (var p = new Pen(Ui.OnTeal, Ui.S(2)))
                g.DrawLines(p, new[] { new PointF(r.X + d * 0.24F, r.Y + d * 0.52F), new PointF(r.X + d * 0.43F, r.Y + d * 0.70F), new PointF(r.X + d * 0.76F, r.Y + d * 0.32F) });
            Ui.Text(g, Text, Font, new Rectangle(x, 0, Width - x, Height), Enabled ? Ui.Ink : Ui.Off, TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>可以点选的方块，同一个父控件里只能选一个。有图时图在上、文字居中，否则是标题和一行说明。</summary>
    internal sealed class OptionCard : RadioButton
    {
        private readonly string detail; private bool over, slim;
        /// <summary>只有标题的小按钮，用在一行几个的短选项上。</summary>
        public bool Slim { get { return slim; } set { slim = value; if (slim) Size = new Size(52, Sizes.Control); } }

        public OptionCard(string title, string detail, Image image = null)
        {
            Text = title; this.detail = detail; Image = image; AccessibleDescription = detail;
            AutoSize = false; UseMnemonic = false; Cursor = Cursors.Hand; Margin = new Padding(Space.None); Font = Fonts.Get(Fonts.Body);
            Size = image == null ? new Size(140, 56) : new Size(104, 112);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            Color fill = Checked ? Ui.Tint : Ui.Panel;
            Ui.Box(g, ClientRectangle, Sizes.Round, over ? Ui.Mix(fill, Ui.Ink, 0.05F) : fill, Checked ? Ui.Teal : Ui.Edge, Checked ? 2 : 1);
            int x = Ui.S(Space.Group), h = Font.Height;
            if (Image != null)
            {
                g.DrawImage(Image, (Width - Image.Width) / 2, Ui.S(Space.Group), Image.Width, Image.Height);
                Ui.Text(g, Text, Fonts.Get(Fonts.Body, Checked), new Rectangle(0, Height - h - Ui.S(Space.Near), Width, h), Ui.Ink, TextFormatFlags.HorizontalCenter);
            }
            else if (slim) Ui.Text(g, Text, Fonts.Get(Fonts.Body, Checked), ClientRectangle, Enabled ? Ui.Ink : Ui.Off, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            else
            {
                Font title = Fonts.Get(Fonts.Row, true);
                int top = (Height - title.Height - h) / 2;
                Ui.Text(g, Text, title, new Rectangle(x, top, Width - 2 * x, title.Height), Enabled ? Ui.Ink : Ui.Off);
                Ui.Text(g, detail, Font, new Rectangle(x, top + title.Height, Width - 2 * x, h), Enabled ? Ui.Soft : Ui.Off);
            }
            if (Focused && ShowFocusCues) Ui.Focus(g, ClientRectangle, Ui.Teal);
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }
    }

    /// <summary>右键菜单和“更多”菜单。高对比度模式下用系统的画法。</summary>
    internal sealed class PopupMenu : ContextMenuStrip
    {
        public PopupMenu() { Font = Fonts.Get(Fonts.Body); if (!Ui.HighContrast) { Renderer = new ToolStripProfessionalRenderer(new Colors()) { RoundedEdges = false }; ForeColor = Ui.Ink; } }

        private sealed class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Ui.Panel; } }
            public override Color MenuBorder { get { return Ui.Edge; } }
            public override Color MenuItemBorder { get { return Ui.Chosen; } }
            public override Color MenuItemSelected { get { return Ui.Chosen; } }
            public override Color ImageMarginGradientBegin { get { return Ui.Panel; } }
            public override Color ImageMarginGradientMiddle { get { return Ui.Panel; } }
            public override Color ImageMarginGradientEnd { get { return Ui.Panel; } }
            public override Color SeparatorDark { get { return Ui.Line; } }
            public override Color SeparatorLight { get { return Ui.Panel; } }
            public override Color CheckBackground { get { return Ui.Chosen; } }
            public override Color CheckSelectedBackground { get { return Ui.Chosen; } }
            public override Color ButtonSelectedBorder { get { return Ui.Chosen; } }
        }
    }
}

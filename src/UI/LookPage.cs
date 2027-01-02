using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>“外观”页：小窗口的风格、大小、是否固定，以及程序图标。点了立即生效，不用保存。</summary>
    internal sealed class LookPage
    {
        internal readonly OptionCard[] Styles = new OptionCard[MiniStyle.Names.Length], Scales = new OptionCard[MiniSize.Names.Length], Icons = new OptionCard[AppIcon.Names.Length];
        internal readonly Switch Keep = new Switch("固定在最前面", "关掉后，从托盘打开时点别处就收起");
        internal readonly MiniStage Stage = new MiniStage();
        public readonly Control[] Cards;

        /// <summary>几个操作没成功时（设置保存不了）返回 false，页面用 refresh 恢复成原来的选择。</summary>
        public LookPage(Func<string, bool> style, Func<string, bool> size, Func<bool, bool> keep, Func<string, bool> icon, Action refresh)
        {
            for (int i = 0; i < Styles.Length; i++)
            {
                string name = MiniStyle.Names[i];
                Styles[i] = Live(new OptionCard(MiniStyle.Titles[i], MiniStyle.Hints[i], Shrink(MiniForm.Sample(name), Ui.S(140), Ui.S(40))) { Size = new Size(100, 80) }, () => style(name), refresh);
            }
            for (int i = 0; i < Scales.Length; i++)
            {
                string name = MiniSize.Names[i];
                Scales[i] = Live(new OptionCard(MiniSize.Title(name), "小窗口的大小，" + Math.Round(MiniSize.Zoom(name) * 100) + "%") { Slim = true, Enabled = MiniSize.Fits(name) }, () => size(name), refresh);
            }
            for (int i = 0; i < Icons.Length; i++)
            {
                string name = AppIcon.Names[i];
                Icons[i] = Live(new OptionCard(AppIcon.Titles[i], "程序图标", AppIcon.Draw(name, Ui.S(44))) { Size = new Size(100, 88) }, () => icon(name), refresh);
            }
            Keep.Click += delegate { if (!keep(Keep.Checked)) refresh(); };

            TableLayoutPanel pick = Blocks.Table(2);
            pick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); pick.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pick.Controls.Add(Blocks.Line(Space.Near, Blocks.Words("大小", null, Fonts.Row), Blocks.Words(MiniSize.Fits(MiniSize.Names[0]) ? "" : "小号会看不清", Ui.Soft)), 0, 0);
            pick.Controls.Add(Blocks.Line(Space.Near, Scales), 1, 0);
            Cards = new Control[]
            {
                new Card(Blocks.Head("小窗口", Ui.HighContrast ? "高对比度模式下统一用系统颜色的简单样式" : "点一款立即生效，在小窗口上点右键也能换"),
                    Blocks.Grid(2, Space.Group, Stage, Blocks.Stack(Space.Near, Blocks.Grid(2, Space.Near, Styles), pick, Keep))),
                new Card(Blocks.Head("程序图标", "窗口、任务栏和托盘一起更换"), Blocks.Grid(Icons.Length, Space.Near, Icons))
            };
        }

        private static OptionCard Live(OptionCard c, Func<bool> choose, Action refresh)
        {
            c.Click += delegate { if (!choose()) refresh(); };
            Image image = c.Image;
            if (image != null) c.Disposed += delegate { image.Dispose(); };
            return c;
        }

        /// <summary>标出现在用的是哪一款。</summary>
        public void Show(Config c)
        {
            string style = MiniStyle.Valid(c.MiniStyle), size = MiniSize.Valid(c.MiniSize);
            Styles[Array.IndexOf(MiniStyle.Names, style)].Checked = true;
            Scales[Array.IndexOf(MiniSize.Names, size)].Checked = true;
            Icons[Array.IndexOf(AppIcon.Names, AppIcon.Valid(c.Icon))].Checked = true;
            Keep.Checked = c.MiniKeep;
            Stage.Show(style, size);
        }

        /// <summary>缩小到放得下，最多放大到 most 倍，在 w×h 的透明底上居中。from 用完就释放。</summary>
        internal static Bitmap Shrink(Bitmap from, int w, int h, float most = 1)
        {
            var to = new Bitmap(Math.Max(1, w), Math.Max(1, h));
            float k = Math.Min(most, Math.Min((float)w / from.Width, (float)h / from.Height));
            using (from)
            using (Graphics g = Graphics.FromImage(to))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(from, (w - from.Width * k) / 2, (h - from.Height * k) / 2, from.Width * k, from.Height * k);
            }
            return to;
        }

        /// <summary>深色的底，大预览和左下角的卡片共用。</summary>
        internal static void Deep(Graphics g, Rectangle r, int radius, bool over = false)
        {
            if (Ui.HighContrast) { Ui.Box(g, r, radius, Ui.Panel, Ui.Ink, over ? 2 : 1); return; }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color top = Color.FromArgb(0x35, 0x60, 0x6B), low = Color.FromArgb(0x12, 0x2C, 0x34);
            if (over) { top = Ui.Mix(top, Ui.OnDark, 0.1F); low = Ui.Mix(low, Ui.OnDark, 0.1F); }
            r.Width--; r.Height--;
            using (GraphicsPath p = Ui.Round(r, Ui.S(radius)))
            using (var b = new LinearGradientBrush(Rectangle.Inflate(r, 1, 1), top, low, LinearGradientMode.ForwardDiagonal)) g.FillPath(b, p);
        }
    }

    /// <summary>小窗口的大预览。三种大小用同一个比例画，所以换大小时看得出差别。</summary>
    internal sealed class MiniStage : Control
    {
        private string style, size; private Bitmap image;

        public MiniStage()
        {
            Size = MinimumSize = new Size(100, 264); Margin = new Padding(Space.None); TabStop = false; AccessibleRole = AccessibleRole.Graphic;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        public void Show(string style, string size)
        {
            if (this.style == style && this.size == size) return;
            this.style = style; this.size = size;
            AccessibleName = "小窗口预览：" + MiniStyle.Titles[Array.IndexOf(MiniStyle.Names, style)] + "，" + MiniSize.Title(size);
            Drop(); Invalidate();
        }

        private void Drop() { if (image != null) image.Dispose(); image = null; }
        protected override void OnSizeChanged(EventArgs e) { Drop(); base.OnSizeChanged(e); }
        protected override void Dispose(bool disposing) { if (disposing) Drop(); base.Dispose(disposing); }

        /// <summary>画好预览图，返回图里的小窗口有多宽（像素）。</summary>
        internal int Prepare()
        {
            int pad = Ui.S(Space.Near), w = Width - 2 * pad, h = Height - 2 * pad;
            Bitmap mini = MiniForm.Sample(style, size);
            float large = MiniSize.Zoom(MiniSize.Names[MiniSize.Names.Length - 1]) / MiniSize.Zoom(size); // 按“大”算比例
            float k = Math.Min(1, Math.Min(w / (mini.Width * large), h / (mini.Height * large)));
            int shown = (int)(mini.Width * k);
            Drop(); image = LookPage.Shrink(mini, w, h, k);
            return shown;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            LookPage.Deep(e.Graphics, ClientRectangle, Sizes.Round);
            if (style == null) return;
            if (image == null) Prepare();
            e.Graphics.DrawImage(image, Ui.S(Space.Near), Ui.S(Space.Near), image.Width, image.Height);
        }
    }

    /// <summary>主窗口左下角的卡片：画着现在的小窗口，点了就切过去。</summary>
    internal sealed class MiniCard : Button
    {
        private string style; private Bitmap image; private bool over;

        public MiniCard(Action click)
        {
            Text = "切到小窗口"; AccessibleDescription = "收起主窗口，只在桌面上显示状态和常用按钮";
            AutoSize = false; Size = MinimumSize = new Size(100, 116); Margin = new Padding(Space.None); Cursor = Cursors.Hand; UseMnemonic = false; Font = Fonts.Get(Fonts.Body, true);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            Click += delegate { click(); };
        }

        /// <summary>现在画的是哪种风格。</summary>
        public string Style { get { return style; } }
        public void Show(string style) { if (this.style == style) return; this.style = style; Drop(); Invalidate(); }

        private void Drop() { if (image != null) image.Dispose(); image = null; }
        protected override void OnSizeChanged(EventArgs e) { Drop(); base.OnSizeChanged(e); }
        protected override void Dispose(bool disposing) { if (disposing) Drop(); base.Dispose(disposing); }
        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            LookPage.Deep(g, ClientRectangle, Sizes.CardRound, over);
            int pad = Ui.S(Space.Group), top = Ui.S(Space.Near), line = Ui.S(Space.Wide), y = Height - line - Ui.S(Space.Near);
            if (image == null && style != null) image = LookPage.Shrink(MiniForm.Sample(style), Width - 2 * top, y - top - Ui.S(Space.Tight));
            if (image != null) g.DrawImage(image, top, top, image.Width, image.Height);
            Color ink = Ui.HighContrast ? Ui.Ink : Ui.OnDark;
            Ui.Text(g, Text, Font, new Rectangle(pad, y, Width - 2 * pad - line, line), ink, TextFormatFlags.VerticalCenter);
            float s = Ui.S(100) / 100F, x = Width - pad - 11 * s, t = y + (line - 11 * s) / 2; // 方框里指向右上角的箭头
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(ink, 1.4F * s))
            {
                g.DrawLines(p, new[] { new PointF(x + 5 * s, t), new PointF(x + 11 * s, t), new PointF(x + 11 * s, t + 6 * s) });
                g.DrawLine(p, x + 11 * s, t, x + 5 * s, t + 6 * s);
                g.DrawLines(p, new[] { new PointF(x + 3 * s, t + 3 * s), new PointF(x, t + 3 * s), new PointF(x, t + 11 * s), new PointF(x + 8 * s, t + 11 * s), new PointF(x + 8 * s, t + 8 * s) });
            }
            if (Focused && ShowFocusCues) Ui.Focus(g, ClientRectangle, ink);
        }
    }
}

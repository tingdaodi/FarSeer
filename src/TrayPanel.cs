using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>托盘面板要显示的内容。</summary>
    internal sealed class PanelState
    {
        public string Title, Hint, Toggle, Active, Launch; public Color Color; public bool CanLaunch, Free;
        public List<KeyValuePair<string, string>> Profiles; // 方案名和直达键
    }

    /// <summary>左键点托盘图标弹出的小面板；点别处自动收起。每次打开都新建。</summary>
    internal sealed class TrayPanel : Form
    {
        private readonly Func<PanelState> read;
        private readonly Label title = Blocks.Words("", Ui.OnDark, Fonts.Title, true), hint = Blocks.Words("", Ui.DarkSoft);
        private readonly List<FlatButton> profiles = new List<FlatButton>();
        private readonly FlatButton launch, toggle;
        private readonly Eye eye = new Eye();
        private bool leaving;

        public TrayPanel(Func<PanelState> read, Action<string> pick, Action start, Action flip, Action open)
        {
            this.read = read;
            Text = "FarSeer 先知"; Font = Fonts.Get(Fonts.Body); BackColor = Ui.Panel;
            SuspendLayout(); // 控件都放好之后再统一缩放
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; KeyPreview = true;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Padding = new Padding(1);

            hint.MaximumSize = new Size(200, 0);
            TableLayoutPanel words = Blocks.Stack(Space.Tight, title, hint), head = Blocks.Table(2);
            words.Anchor = AnchorStyles.Left;
            head.BackColor = Ui.Dark; head.Padding = new Padding(Space.Edge, Space.Group, Space.Edge, Space.Group); head.Dock = DockStyle.Fill;
            head.Controls.Add(eye, 0, 0); head.Controls.Add(words, 1, 0);

            PanelState s = read();
            const int width = 276;
            const int row = Sizes.Nav + Space.Tight;
            TableLayoutPanel list = Blocks.Table(1);
            foreach (var p in s.Profiles)
            {
                string name = p.Key;
                var b = new FlatButton(name, Look.Nav, () => { pick(name); Reload(); }) { Aside = p.Value, AutoSize = false, Size = new Size(width - (s.Profiles.Count > 6 ? 20 : 0), Sizes.Nav), Margin = new Padding(Space.None, Space.None, Space.None, Space.Tight) };
                profiles.Add(b); list.Controls.Add(b);
            }
            Control area = list;
            if (s.Profiles.Count > 6) // 方案很多时在面板里滚动
            {
                var scroll = new Panel { AutoScroll = true, Size = new Size(width, 6 * row), Margin = new Padding(Space.None) };
                scroll.Controls.Add(list); area = scroll;
            }
            launch = new FlatButton("启动游戏", Look.Launch, () => { Dismiss(); start(); }) { AutoSize = false, Size = new Size(width, Sizes.Nav), Margin = new Padding(Space.None, Space.Tight, Space.None, Space.Near) };
            toggle = new FlatButton("", Look.Plain, () => { flip(); Reload(); }) { AutoSize = false, Size = new Size((width - Space.Near) / 2, Sizes.Control) };
            var settings = new FlatButton("打开设置", Look.Plain, () => { Dismiss(); open(); }) { AutoSize = false, Size = new Size((width - Space.Near) / 2, Sizes.Control) };
            Control last = Blocks.Line(Space.Near, toggle, settings);
            TableLayoutPanel body = Blocks.Table(1);
            body.Padding = new Padding(Space.Group);
            body.Controls.Add(area); body.Controls.Add(launch); body.Controls.Add(last);

            TableLayoutPanel root = Blocks.Table(1);
            root.Location = new Point(1, 1); // 外面留一条线的位置
            root.Controls.Add(head); root.Controls.Add(body);
            Controls.Add(root);
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(true);
            Reload();
        }

        /// <summary>按现在的状态更新文字和选中的方案。</summary>
        public void Reload()
        {
            if (IsDisposed) return;
            PanelState s = read();
            title.Text = s.Title; hint.Text = s.Hint; toggle.Text = s.Toggle; eye.Iris = s.Color;
            launch.Enabled = s.CanLaunch; launch.Text = s.Launch;
            foreach (FlatButton b in profiles) { b.Selected = b.Text == s.Active; b.Enabled = s.Free; }
        }

        /// <summary>显示在鼠标（托盘图标）旁边，不超出屏幕，也不盖住任务栏。</summary>
        public void Open(Point at)
        {
            Location = Place(at, GetPreferredSize(Size.Empty), Screen.FromPoint(at).WorkingArea);
            Show();
            Location = Place(at, Size, Screen.FromPoint(at).WorkingArea); // 缩放之后大小才准确
            Activate();
        }

        internal static Point Place(Point at, Size size, Rectangle area)
        {
            int gap = Ui.S(8);
            area.Inflate(-gap, -gap);
            return new Point(Math.Max(area.Left, Math.Min(at.X - size.Width / 2, area.Right - size.Width)), Math.Max(area.Top, Math.Min(at.Y - size.Height, area.Bottom - size.Height)));
        }

        private void Dismiss() { if (leaving) return; leaving = true; Close(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!leaving && IsHandleCreated) BeginInvoke((Action)Dismiss); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) Dismiss(); }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using (var p = new Pen(Ui.Edge)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }

        /// <summary>先知之眼，虹膜的颜色表示状态。</summary>
        private sealed class Eye : Control
        {
            private Color iris = Ui.Off;
            public Color Iris { set { if (iris == value) return; iris = value; Invalidate(); } }
            public Eye() { Size = new Size(64, 34); Margin = new Padding(Space.None, Space.None, Space.Group, Space.None); Anchor = AnchorStyles.Left; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
                float w = Width - 1, h = Height - 1, r = h * 0.36F;
                using (var p = new GraphicsPath())
                using (var b = new SolidBrush(iris))
                using (var pupil = new SolidBrush(Color.FromArgb(7, 27, 32)))
                {
                    p.AddBezier(0, h / 2, w * 0.24F, -h * 0.13F, w * 0.76F, -h * 0.13F, w, h / 2);
                    p.AddBezier(w, h / 2, w * 0.76F, h * 1.13F, w * 0.24F, h * 1.13F, 0, h / 2);
                    g.FillPath(Brushes.White, p);
                    g.FillEllipse(b, w / 2 - r, h / 2 - r, 2 * r, 2 * r);
                    g.FillEllipse(pupil, w / 2 - r * 0.45F, h / 2 - r * 0.45F, r * 0.9F, r * 0.9F);
                    g.FillEllipse(Brushes.White, w / 2 + r * 0.15F, h / 2 - r * 0.6F, r * 0.4F, r * 0.4F);
                }
            }
        }
    }
}
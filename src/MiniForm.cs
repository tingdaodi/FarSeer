using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>改键的状态：没开、已开启、暂时停用（聊天、校准）、无法生效。</summary>
    internal enum Mood { Off, On, Wait, Bad }

    /// <summary>小窗口要显示的内容。</summary>
    internal sealed class PanelState
    {
        public Mood Mood; public string Title, Hint, Key, Active;
        public bool On;      // 点开关会暂停
        public bool Free;    // 没有开着别的对话框，可以切方案和启动游戏
        public bool Running; // 游戏在运行
        public Health View;
        public List<KeyValuePair<string, string>> Profiles; // 方案名和直达键
    }

    /// <summary>小窗口里的操作，由主窗口提供。</summary>
    internal sealed class MiniActions { public Action Flip, Start, Restart, Check, Expand, Pin, Exit; public Action<string> Pick, Style, Size; }

    /// <summary>小窗口的风格。新增一种时，在这里加名称，在 MiniForm.Arrange 里加摆法。</summary>
    internal static class MiniStyle
    {
        // 名称写进 config.json；第一个是默认值。
        public static readonly string[] Names = { "Eye", "Bar", "White", "Ring" };
        public static readonly string[] Titles = { "先知之眼", "光条", "白瓷", "星环" };
        public static readonly string[] Hints = { "状态最醒目", "最不挡画面", "浅色，和主窗口统一", "圆形，外圈切换方案" };
        /// <summary>不认识的名称一律当作默认风格。</summary>
        public static string Valid(string name) { return Array.IndexOf(Names, name) >= 0 ? name : Names[0]; }
    }

    /// <summary>小窗口的大小，整体等比缩放。</summary>
    internal static class MiniSize
    {
        public const string Medium = "Medium";
        public static readonly string[] Names = { "Small", Medium, "Large" }; // 名称写进 config.json
        private static readonly string[] titles = { "小", "中", "大" };
        private static readonly float[] zooms = { 0.85F, 1, 1.3F };
        /// <summary>Windows 缩放不到 125% 时，“小”的文字只有约 10 像素，看不清，所以不提供。</summary>
        public static bool Fits(string name) { return Zoom(name) >= 1 || Ui.S(100) >= 120; }
        /// <summary>不认识的、现在不提供的，都当作“中”。</summary>
        public static string Valid(string name) { return Array.IndexOf(Names, name) >= 0 && Fits(name) ? name : Medium; }
        public static string Title(string name) { return titles[Array.IndexOf(Names, name)]; }
        public static float Zoom(string name) { return zooms[Array.IndexOf(Names, name)]; }
    }

    /// <summary>一种风格用到的颜色。</summary>
    internal sealed class MiniColors
    {
        public Color Top, Bottom, Ink, Soft, Icon, Edge, Track; public Color[] Moods;
        private static Color Rgb(int v) { return Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255); }

        public static MiniColors Of(string style)
        {
            if (Ui.HighContrast) return new MiniColors { Top = Ui.Panel, Bottom = Ui.Panel, Ink = Ui.Ink, Soft = Ui.Ink, Icon = Ui.Ink, Edge = Ui.Ink, Track = Ui.Panel, Moods = new[] { Ui.Ink, Ui.Ink, Ui.Ink, Ui.Ink } };
            if (style == "White") return new MiniColors { Top = Ui.Panel, Bottom = Ui.Panel, Ink = Ui.Ink, Soft = Ui.Soft, Icon = Ui.Soft, Edge = Ui.Edge, Track = Ui.Quiet, Moods = new[] { Ui.Off, Ui.Green, Ui.Amber, Ui.Red } };
            return new MiniColors
            {
                Top = Rgb(style == "Bar" ? 0x082B35 : style == "Ring" ? 0x0F4353 : 0x0E4351), Bottom = Rgb(0x06252E), Ink = Rgb(0xEAF6F8), Soft = Rgb(0xA9C9CF), Icon = Rgb(0x9FC0C7), Edge = Rgb(0x5E8690), Track = Rgb(0x06252E),
                Moods = new[] { Rgb(0x9DB1B5), Rgb(0x3DDC97), Rgb(0xFFB020), Rgb(0xFF7A6B) }
            };
        }
    }

    /// <summary>
    /// 小窗口：看一眼状态、点一下。没固定时从托盘弹出，点别处收起；固定后一直显示，点它不会抢走游戏的焦点。
    /// 几种风格共用状态、按钮和行为，只有 Arrange（摆放）和 Back（底色）不同。尺寸都按 96 DPI 写，用 Ui.S 换算。
    /// </summary>
    internal sealed class MiniForm : Form
    {
        private readonly Func<PanelState> read; private readonly MiniActions act;
        private readonly ToolTip tips = new ToolTip { ShowAlways = true }; // 固定时窗口从不激活，也要能显示提示
        private readonly PopupMenu menu = new PopupMenu(), list = new PopupMenu();
        private readonly Timer motion = new Timer { Interval = 15 }, outside = new Timer { Interval = 50 };
        private PanelState state; private string shown = "";
        private float lid = -1, lidFrom; private int lidStart; // 眼睛睁开多少
        private bool leaving, glass, remaking; private Point? grab; private bool dragged;
        private Rectangle titleAt, hintAt; private Font titleFont;

        public readonly bool Pinned;
        public string Style { get; private set; }
        public string SizeName { get; private set; }
        /// <summary>固定时被拖到了新位置。</summary>
        public event Action Moved = delegate { };
        /// <summary>各显示器能用的范围。测试时替换，以免窗口出现在屏幕上。</summary>
        internal static Func<Rectangle[]> Areas = () => Screen.AllScreens.OrderByDescending(s => s.Primary).Select(s => s.WorkingArea).ToArray();

        /// <summary>放大多少。窗口里的尺寸和字号都经过 S 和 F，所以各种风格不用分别处理。</summary>
        private float zoom = 1;
        internal int S(int px) { return Ui.S(px, zoom); }
        /// <summary>字号按整数像素向下取，免得四舍五入后文字比窗口放大得多，放不下。</summary>
        internal Font F(float size, bool strong = false)
        {
            float dpi = Ui.S(96);
            return Fonts.Get(zoom == 1 ? size : (float)Math.Floor(size * zoom * dpi / 72 + 0.01) * 72 / dpi, strong);
        }
        internal void Block(Graphics g, Rectangle r, int radius, Color fill, Color border, int width = 1) { Ui.Box(g, r, (int)Math.Round(radius * zoom), fill, border, width); }

        public MiniForm(string style, string size, bool pinned, Func<PanelState> read, MiniActions act)
        {
            this.read = read; this.act = act; Pinned = pinned;
            Text = "FarSeer 先知"; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; KeyPreview = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            motion.Tick += delegate { MoveLid(); };
            outside.Tick += delegate { CloseMenuOutside(); };
            menu.Opening += delegate { FillMenu(); };
            foreach (PopupMenu m in new[] { menu, list }) { m.Opened += delegate { outside.Start(); }; m.Closed += delegate { outside.Stop(); }; }
            ContextMenuStrip = menu;
            SetLook(style, size);
        }

        internal Color Ground { get { return Colors.Bottom; } }
        internal MiniColors Colors { get; private set; }
        internal PanelState State { get { return state; } }
        internal Rectangle TitleAt { get { return titleAt; } }
        internal Rectangle HintAt { get { return hintAt; } }
        internal bool WordsFit { get { return Ui.Measure(state.Title, titleFont, int.MaxValue, TextFormatFlags.SingleLine).Width <= titleAt.Width && (hintAt.IsEmpty || Ui.Measure(state.Hint, Font, int.MaxValue, TextFormatFlags.SingleLine).Width <= hintAt.Width); } }
        internal float Lid { get { return lid; } }
        internal Color MoodColor { get { return Colors.Moods[(int)state.Mood]; } }

        /// <summary>换风格或大小，窗口尽量留在原来的位置。</summary>
        public void SetLook(string style, string size)
        {
            SizeName = MiniSize.Valid(size); zoom = MiniSize.Zoom(SizeName); Font = F(Fonts.Body);
            Style = Ui.HighContrast ? MiniStyle.Names[0] : MiniStyle.Valid(style); // 高对比度模式只用一种简单的样式
            Colors = MiniColors.Of(Style); BackColor = Colors.Bottom; ForeColor = Colors.Ink;
            Rectangle was = Bounds; bool round = Region != null;
            shown = ""; Reload();
            if (!IsHandleCreated) return;
            if (round != Ring) { remaking = true; RecreateHandle(); remaking = false; if (!Pinned && Visible) Activate(); } // 阴影和圆角在窗口创建时就定了
            Location = Keep(was, Size, Areas());
        }

        /// <summary>按现在的状态更新。没有变化时什么都不做。</summary>
        public void Reload()
        {
            if (IsDisposed) return;
            PanelState s = read();
            string now = string.Join("\n", s.Mood, s.Title, s.Hint, s.Key, s.Active, s.On, s.Free, s.Running, s.View, string.Join("\t", s.Profiles.Select(p => p.Key + "\r" + p.Value)));
            if (shown == now) return;
            shown = now; state = s;
            Arrange();
            tip = s.Title + "：" + s.Hint + (s.Running ? "\n" + ViewText(s) : "");
            hover = -1; tips.SetToolTip(this, tip);
            float to = Open(s.Mood);
            if (lid < 0 || !Visible || !Animated()) { motion.Stop(); lid = to; }
            else if (lid != to) { lidFrom = lid; lidStart = Environment.TickCount; motion.Start(); } // 只在状态变化时动一次
            Invalidate(true);
        }

        private static string ViewText(PanelState s) { return s.Mood == Mood.Bad || s.View == Health.Waiting ? "游戏运行中" : s.View == Health.Good ? "画面功能正常" : "画面功能未生效"; }
        private static float Open(Mood m) { return m == Mood.On ? 1 : m == Mood.Wait ? 0.7F : m == Mood.Off ? 0.42F : 0.16F; }

        private void MoveLid()
        {
            float t = Math.Min(1, unchecked(Environment.TickCount - lidStart) / 250F), to = Open(state.Mood);
            lid = lidFrom + (to - lidFrom) * (1 - (1 - t) * (1 - t));
            if (t >= 1) { lid = to; motion.Stop(); }
            foreach (Control c in Controls) { var b = c as MiniButton; if (b != null && b.Kind == MiniKind.Eye) b.Invalidate(); }
        }

        // ---------- 星环的外圈 ----------

        private const int RingSize = 232, RingRadius = 108, MostArcs = 6; // 方案再多，弧就短得不好点，改用箭头
        private int disc; // 圆形是按多宽裁的
        private int hover = -1, pressed = -1; private string tip = ""; // 鼠标指着、按下的是第几段弧
        private bool Ring { get { return Style == "Ring"; } }
        private int Arcs { get { int n = state.Profiles.Count; return Ring && n > 1 && n <= MostArcs ? n : 0; } }

        /// <summary>这个点在第几段弧上，从正上方顺时针数；不在弧上时是 -1。</summary>
        internal int ArcAt(Point p)
        {
            int n = Arcs;
            if (n == 0) return -1;
            double x = p.X - Width / 2.0, y = p.Y - Height / 2.0, far = Math.Sqrt(x * x + y * y);
            if (far < S(RingRadius - 7) || far > Width / 2.0) return -1;
            double turn = (Math.Atan2(x, -y) * 180 / Math.PI + 360 + 180.0 / n) % 360;
            return Math.Min(n - 1, (int)(turn * n / 360));
        }

        private void DrawRing(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var all = new RectangleF(0, 0, Width, Height);
            MiniButton.Glow(g, all, Colors.Top, Colors.Bottom);
            float w = Width, line = Math.Max(1, S(1)), r = S(RingRadius);
            using (var p = new Pen(Frame, line * 2)) g.DrawEllipse(p, line, line, w - 2 * line, w - 2 * line); // 圆形窗口的边缘没有平滑，用和底色相近的线盖住
            using (var p = new Pen(Color.FromArgb(0x24, 0x5A, 0x68), line) { DashPattern = new[] { 1F, 5F } }) { float d = S(101); g.DrawEllipse(p, w / 2 - d, w / 2 - d, 2 * d, 2 * d); }
            var ring = new RectangleF(w / 2 - r, w / 2 - r, 2 * r, 2 * r);
            int n = Arcs;
            if (n == 0) { using (var p = new Pen(MoodColor, S(4))) g.DrawEllipse(p, ring); return; }
            float gap = 5, part = 360F / n;
            for (int i = 0; i < n; i++)
            {
                bool on = state.Profiles[i].Key == state.Active;
                using (var p = new Pen(on ? MoodColor : i == hover && state.Free ? Colors.Icon : Colors.Edge, S(on ? 7 : 4)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, ring, -90 - part / 2 + i * part + gap, part - 2 * gap);
            }
        }

        private void Hover(int i)
        {
            if (hover == i) return;
            hover = i; Cursor = i >= 0 && state.Free ? Cursors.Hand : Cursors.Default;
            tips.SetToolTip(this, i < 0 ? tip : "方案：" + state.Profiles[i].Key + (string.IsNullOrEmpty(state.Profiles[i].Value) ? "" : "（" + state.Profiles[i].Value + "）"));
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }

        // ---------- 四种摆法 ----------

        private readonly Dictionary<string, MiniButton> parts = new Dictionary<string, MiniButton>();
        private readonly HashSet<string> used = new HashSet<string>();

        /// <summary>放一个按钮；已经有了就只改位置和文字，键盘焦点不会丢。</summary>
        private MiniButton Put(string id, MiniKind kind, int x, int y, int w, int h, string text, string name, Action click, bool enabled = true)
        {
            MiniButton b;
            if (!parts.TryGetValue(id, out b))
            {
                parts[id] = b = new MiniButton(this, !Pinned);
                MiniButton made = b;
                b.Click += delegate { if (made.Do != null) made.Do(); };
                Controls.Add(b);
            }
            b.Kind = kind; b.Font = Font; b.Bounds = Box(x, y, w, h); b.Text = text; b.AccessibleName = name; b.Do = click; b.Enabled = enabled; b.On = false; b.TabIndex = used.Count;
            used.Add(id);
            tips.SetToolTip(b, name);
            return b;
        }

        private void Arrange()
        {
            used.Clear();
            SuspendLayout();
            PanelState s = state;
            int w, h;
            titleFont = F(Style == "White" ? Fonts.Title : Style == "Bar" ? Fonts.Body : Fonts.Row, true);
            bool bad = s.Mood == Mood.Bad;
            string flip = (s.On ? "暂停" : "开启") + "（" + s.Key + "）";
            Action toggle = () => { act.Flip(); Reload(); };
            string eye = (s.On ? "暂停" : "开启") + "改键";
            if (Style == "Bar")
            {
                w = 488; h = 44;
                Put("eye", MiniKind.Eye, 8, 7, 46, 30, "", eye, toggle, !bad);
                titleAt = Box(60, 0, 92, h); hintAt = Rectangle.Empty;
                PutProfiles(158, 10, 84);
                PutOne(302, 8, 98, "重启", flip, toggle);
                PutTools(408, 10);
            }
            else if (Ring)
            {
                w = h = RingSize;
                Put("eye", MiniKind.Eye, 66, 30, 100, 66, "", eye, toggle, !bad);
                titleAt = Box(30, 97, 172, 22); hintAt = Rectangle.Empty;
                if (s.Profiles.Count > MostArcs) PutProfiles(34, 120, 116);
                else Put("name", MiniKind.Name, 42, 120, 148, 24, s.Active, "方案：" + s.Active + (Arcs > 0 ? "，点一下选择其他方案" : ""), Arcs > 0 ? (Action)ShowProfiles : null, s.Free);
                PutOne(62, 149, 108, "以管理员重启", flip, toggle);
                PutTools(80, 181);
            }
            else if (Style == "White")
            {
                w = 300; h = 152;
                titleAt = Box(16, 13, 196, 24); hintAt = Box(16, 38, 268, 18);
                if (Segments(s)) PutTabs(18, 68, 264, 28); else PutProfiles(18, 70, 216);
                if (bad) Put("do", MiniKind.Gold, 16, 108, 124, 32, "以管理员重启", "以管理员身份重启", act.Restart);
                else Put("do", MiniKind.Switch, 16, 108, 96, 32, "改键", "改键：" + (s.On ? "已开启，点一下暂停" : "已暂停，点一下开启"), toggle).On = s.On;
                PutGame(164, 108, 120);
                PutTools(222, 6);
            }
            else
            {
                w = 320; h = 148;
                Put("eye", MiniKind.Eye, 10, 10, 124, 84, "", eye, toggle, !bad);
                titleAt = Box(142, 30, 170, 22); hintAt = Box(142, 52, 172, 18);
                PutProfiles(136, 72, 124);
                if (bad) Put("do", MiniKind.Gold, 12, 104, 144, 32, "以管理员重启", "以管理员身份重启", act.Restart);
                else Put("do", MiniKind.Plain, 12, 104, 144, 32, flip, flip, toggle).Short = s.On ? "暂停" : "开启";
                PutGame(164, 104, 144);
                PutTools(242, 6);
            }
            foreach (string id in parts.Keys.Where(k => !used.Contains(k)).ToList()) { MiniButton b = parts[id]; parts.Remove(id); Controls.Remove(b); b.Dispose(); }
            ClientSize = new Size(S(w), S(h));
            if (Ring && (Region == null || disc != Width)) using (var p = new GraphicsPath()) { p.AddEllipse(0, 0, Width, Height); Region = new Region(p); disc = Width; }
            else if (!Ring && Region != null) { Region old = Region; Region = null; old.Dispose(); }
            if (Style == "Bar") titleAt.Width = Math.Min(titleAt.Width, S(158) - titleAt.X);
            ResumeLayout(false);
        }

        /// <summary>换算四条边，不换算宽高：这样相邻的两块在任何缩放下都正好挨着，不会因为取整重叠。</summary>
        private Rectangle Box(int x, int y, int w, int h) { return Rectangle.FromLTRB(S(x), S(y), S(x + w), S(y + h)); }
        /// <summary>只放得下一个按钮时：先处理问题，再启动游戏，最后才是开关（点眼睛也能开关）。</summary>
        private void PutOne(int x, int y, int w, string restart, string flip, Action toggle)
        {
            if (state.Mood == Mood.Bad) Put("do", MiniKind.Gold, x, y, w, 28, restart, "以管理员身份重启", act.Restart);
            else if (!state.Running) Put("do", MiniKind.Gold, x, y, w, 28, "启动游戏", "启动游戏", Start, state.Free);
            else if (state.View == Health.Bad) Put("do", MiniKind.Gold, x, y, w, 28, "查看原因", "画面功能未生效，查看原因", act.Check, state.Free);
            else Put("do", MiniKind.Plain, x, y, w, 28, flip, flip, toggle).Short = state.On ? "暂停" : "开启";
        }

        private void Start() { if (!Pinned) Dismiss(); act.Start(); }

        /// <summary>白瓷风格里，方案不超过三个而且名称放得下时，直接全部摆出来。</summary>
        private bool Segments(PanelState s)
        {
            int room = S(264) / Math.Max(1, s.Profiles.Count) - S(8);
            return s.Profiles.Count > 1 && s.Profiles.Count <= 3 && s.Profiles.All(p => Ui.Measure(p.Key, F(Fonts.Body, true), int.MaxValue, TextFormatFlags.SingleLine).Width <= room);
        }

        private void PutTabs(int x, int y, int w, int h)
        {
            int n = state.Profiles.Count;
            for (int i = 0; i < n; i++)
            {
                string name = state.Profiles[i].Key;
                bool on = name == state.Active;
                Put("tab" + i, MiniKind.Tab, x + w * i / n, y, w * (i + 1) / n - w * i / n, h, name, "方案：" + name + (on ? "，正在使用" : ""), () => Pick(name), state.Free).On = on;
            }
        }

        /// <summary>左右箭头轮换，点名称展开全部方案。width 是名称的宽度。</summary>
        private void PutProfiles(int x, int y, int width)
        {
            bool many = state.Profiles.Count > 1;
            if (many) Put("prev", MiniKind.Prev, x, y, 24, 24, "", "上一个方案", () => Step(-1), state.Free);
            Put("name", MiniKind.Name, x + (many ? 24 : 0), y, width + (many ? 0 : 48), 24, state.Active, "方案：" + state.Active + (many ? "，点一下选择其他方案" : ""), many ? (Action)ShowProfiles : null, state.Free);
            if (many) Put("next", MiniKind.Next, x + 24 + width, y, 24, 24, "", "下一个方案", () => Step(1), state.Free);
        }

        private void PutGame(int x, int y, int w)
        {
            if (!state.Running) Put("game", MiniKind.Gold, x, y, w, 32, "启动游戏", "启动游戏", Start, state.Free);
            else if (state.Mood != Mood.Bad && state.View == Health.Bad) Put("game", MiniKind.Gold, x, y, w, 32, "画面功能异常", "画面功能未生效，查看原因", act.Check, state.Free);
            else Put("game", MiniKind.Note, x, y, w, 32, ViewText(state), ViewText(state), null).On = state.Mood != Mood.Bad && state.View == Health.Good;
        }

        private void PutTools(int x, int y)
        {
            Put("pin", MiniKind.Pin, x, y, 24, 24, "", Pinned ? "取消固定" : "固定在桌面上", act.Pin).On = Pinned;
            Put("expand", MiniKind.Expand, x + 24, y, 24, 24, "", "打开主窗口", () => { Dismiss(); act.Expand(); });
            Put("close", MiniKind.Close, x + 48, y, 24, 24, "", "收进托盘", Dismiss);
        }

        // ---------- 方案和菜单 ----------

        private void Pick(string name) { act.Pick(name); Reload(); }

        private void Step(int by)
        {
            int n = state.Profiles.Count, i = state.Profiles.FindIndex(p => p.Key == state.Active);
            Pick(state.Profiles[(i + by + n) % n].Key);
        }

        private static void Clear(ToolStrip m) { while (m.Items.Count > 0) m.Items[0].Dispose(); }

        private void ShowProfiles()
        {
            Clear(list);
            foreach (var p in state.Profiles)
            {
                string name = p.Key;
                list.Items.Add(new ToolStripMenuItem(name.Replace("&", "&&"), null, delegate { Pick(name); }) { Checked = name == state.Active, ShortcutKeyDisplayString = p.Value });
            }
            MiniButton b = parts["name"];
            list.Show(b, new Point(0, b.Height));
        }

        private void FillMenu()
        {
            Clear(menu);
            for (int i = 0; i < MiniStyle.Names.Length; i++)
            {
                string name = MiniStyle.Names[i];
                menu.Items.Add(new ToolStripMenuItem("风格：" + MiniStyle.Titles[i], null, delegate { act.Style(name); }) { Checked = name == Style, Enabled = !Ui.HighContrast });
            }
            menu.Items.Add(new ToolStripSeparator());
            foreach (string size in MiniSize.Names.Where(MiniSize.Fits))
            {
                string name = size;
                menu.Items.Add(new ToolStripMenuItem("大小：" + MiniSize.Title(name), null, delegate { act.Size(name); }) { Checked = name == SizeName });
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Pinned ? "取消固定" : "固定在桌面上", null, delegate { act.Pin(); });
            menu.Items.Add("打开主窗口", null, delegate { Dismiss(); act.Expand(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { act.Exit(); });
        }
        /// <summary>右键菜单，内容按现在的状态填好。</summary>
        internal ContextMenuStrip Choices { get { FillMenu(); return menu; } }

        /// <summary>固定时本程序不在前台，点到游戏上菜单不会自己收起，所以自己看鼠标。</summary>
        private void CloseMenuOutside()
        {
            if ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) >= 0) return;
            foreach (PopupMenu m in new[] { menu, list }) if (m.Visible && !m.Bounds.Contains(Cursor.Position)) m.Close();
        }

        // ---------- 位置 ----------

        /// <summary>从托盘弹出：放在鼠标旁边，不超出屏幕，也不盖住任务栏。</summary>
        public void OpenAt(Point at)
        {
            Location = Place(at, Size, Nearest(new Rectangle(at, new Size(1, 1)), Areas()));
            Show(); Activate();
        }

        /// <summary>固定显示：回到上次的位置；没有或已经看不见时放到右下角。</summary>
        public void OpenPinned(Point? at)
        {
            Rectangle[] areas = Areas();
            Location = at != null && areas.Any(a => a.IntersectsWith(new Rectangle(at.Value, Size))) ? Inside(new Rectangle(at.Value, Size), areas) : Inside(new Rectangle(new Point(areas[0].Right - Width - Ui.S(Space.Edge), areas[0].Bottom - Height - Ui.S(Space.Edge)), Size), areas);
            Show();
        }

        internal static Point Place(Point at, Size size, Rectangle area)
        {
            int gap = Ui.S(8);
            area.Inflate(-gap, -gap);
            return new Point(Math.Max(area.Left, Math.Min(at.X - size.Width / 2, area.Right - size.Width)), Math.Max(area.Top, Math.Min(at.Y - size.Height, area.Bottom - size.Height)));
        }

        /// <summary>重叠最多的显示器；都不重叠时取最近的。</summary>
        internal static Rectangle Nearest(Rectangle r, Rectangle[] areas)
        {
            Func<Rectangle, long> far = a => { long x = Math.Max(0, Math.Max(a.Left - r.Right, r.Left - a.Right)), y = Math.Max(0, Math.Max(a.Top - r.Bottom, r.Top - a.Bottom)); return x * x + y * y; };
            return areas.OrderByDescending(a => { Rectangle x = Rectangle.Intersect(a, r); return (long)x.Width * x.Height; }).ThenBy(far).First();
        }

        internal static Point Inside(Rectangle r, Rectangle[] areas)
        {
            Rectangle a = Nearest(r, areas);
            return new Point(Math.Max(a.Left, Math.Min(r.Left, a.Right - r.Width)), Math.Max(a.Top, Math.Min(r.Top, a.Bottom - r.Height)));
        }

        /// <summary>拖到屏幕边缘附近时贴齐。</summary>
        internal static Point Snap(Rectangle r, Rectangle[] areas)
        {
            Rectangle a = Nearest(r, areas);
            int near = Ui.S(Space.Group);
            int x = Math.Abs(r.Left - a.Left) <= near ? a.Left : Math.Abs(r.Right - a.Right) <= near ? a.Right - r.Width : r.Left;
            int y = Math.Abs(r.Top - a.Top) <= near ? a.Top : Math.Abs(r.Bottom - a.Bottom) <= near ? a.Bottom - r.Height : r.Top;
            return new Point(x, y);
        }

        /// <summary>换了大小之后放在哪里：原来靠右、靠下的，继续靠着那一边。</summary>
        internal static Point Keep(Rectangle was, Size size, Rectangle[] areas)
        {
            Rectangle a = Nearest(was, areas);
            bool right = a.Right - was.Right < was.Left - a.Left, bottom = a.Bottom - was.Bottom < was.Top - a.Top;
            return Inside(new Rectangle(right ? was.Right - size.Width : was.Left, bottom ? was.Bottom - size.Height : was.Top, size.Width, size.Height), areas);
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left ? ArcAt(e.Location) : -1; if (Pinned && e.Button == MouseButtons.Left) { grab = e.Location; dragged = false; } }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (grab == null) { Hover(ArcAt(e.Location)); return; }
            if (!dragged && Math.Abs(e.X - grab.Value.X) < SystemInformation.DragSize.Width && Math.Abs(e.Y - grab.Value.Y) < SystemInformation.DragSize.Height) return;
            dragged = true;
            Point p = PointToScreen(e.Location);
            Location = Snap(new Rectangle(p.X - grab.Value.X, p.Y - grab.Value.Y, Width, Height), Areas());
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool click = !dragged && e.Button == MouseButtons.Left && pressed >= 0 && pressed == ArcAt(e.Location) && state.Free;
            int i = pressed; pressed = -1;
            Drop();
            if (click) Pick(state.Profiles[i].Key);
        }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) Drop(); }

        private void Drop()
        {
            bool moved = grab != null && dragged;
            grab = null; dragged = false;
            if (moved) { Location = Inside(Bounds, Areas()); Moved(); }
        }

        // ---------- 窗口行为 ----------

        private void Dismiss() { if (leaving) return; leaving = true; Close(); }

        protected override bool ShowWithoutActivation { get { return Pinned; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80 | (Pinned ? 0x08000000 : 0); if (!Ring) p.ClassStyle |= 0x20000; return p; } // TOOLWINDOW（不进 Alt+Tab）、NOACTIVATE、DROPSHADOW（系统的阴影是方的，圆形不用）
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21 && Pinned) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE：不激活，焦点留在游戏
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Ui.HighContrast) return;
            int round = Ring ? 1 : 2, edge = Ring ? unchecked((int)0xFFFFFFFE) : ColorTranslator.ToWin32(Frame); // 圆形自己画边，不要系统的圆角和边框
            try { glass = DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0; if (glass) DwmSetWindowAttribute(Handle, 34, ref edge, 4); } // Windows 11：圆角和边框交给系统
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        private Color Frame { get { return Ui.HighContrast ? Ui.Ink : Style == "White" ? Ui.Edge : Color.FromArgb(0x2B, 0x64, 0x72); } }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!Pinned && !leaving && !remaking && IsHandleCreated) BeginInvoke((Action)Dismiss); }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k != Keys.Escape) return base.ProcessCmdKey(ref m, k); Dismiss(); return true; }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { motion.Dispose(); outside.Dispose(); tips.Dispose(); menu.Dispose(); list.Dispose(); }
            base.Dispose(disposing);
        }

        // ---------- 画 ----------

        /// <summary>底色和装饰。按钮也用它画自己的背景，这样渐变是连续的。</summary>
        internal void Back(Graphics g)
        {
            var r = ClientRectangle;
            if (Ring) { using (var b = new SolidBrush(Colors.Bottom)) g.FillRectangle(b, r); DrawRing(g); return; }
            if (Colors.Top == Colors.Bottom) using (var b = new SolidBrush(Colors.Top)) g.FillRectangle(b, r);
            else using (var b = new LinearGradientBrush(new Rectangle(-1, -1, r.Width + 2, r.Height + 2), Colors.Top, Colors.Bottom, Style == "Bar" ? 90F : 35F)) g.FillRectangle(b, r);
            if (Ui.HighContrast) return;
            if (Style == "Bar") using (var b = new LinearGradientBrush(new Rectangle(-1, 0, r.Width + 2, 4), MoodColor, Colors.Bottom, 0F)) g.FillRectangle(b, 0, r.Height - S(3), r.Width, S(3));
            if (Style != "White") return;
            using (var b = new SolidBrush(MoodColor)) g.FillRectangle(b, S(16), 0, S(56), S(4));
            if (parts.ContainsKey("tab0")) Block(g, Box(16, 66, 268, 32), Sizes.Round, Colors.Track, Color.Empty);
        }

        private void Draw(Graphics g)
        {
            Back(g);
            Ui.Text(g, state.Title, titleFont, titleAt, Colors.Ink, (Ring ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsTranslateTransform);
            if (!hintAt.IsEmpty) Ui.Text(g, state.Hint, Font, hintAt, Colors.Soft, TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsTranslateTransform);
            if (!glass && !Ring) using (var p = new Pen(Frame)) { g.SmoothingMode = SmoothingMode.Default; g.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics); }

        /// <summary>不显示窗口，直接画成图片，用来预览风格。</summary>
        internal Bitmap Picture()
        {
            var bmp = new Bitmap(Width, Height);
            // 直接往图片上写字，边缘会有毛刺；先画到和屏幕一样的缓冲里，再整个拷过来。
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            using (var context = new BufferedGraphicsContext())
            using (BufferedGraphics buffer = context.Allocate(screen, new Rectangle(Point.Empty, Size)))
            using (Graphics to = Graphics.FromImage(bmp))
            {
                Graphics g = buffer.Graphics;
                Draw(g);
                foreach (MiniButton b in parts.Values) { GraphicsState was = g.Save(); g.TranslateTransform(b.Left, b.Top); g.SetClip(new Rectangle(Point.Empty, b.Size)); b.Draw(g); g.Restore(was); }
                buffer.Render(to);
            }
            if (!Ring) return bmp;
            var round = new Bitmap(Width, Height); // 圆形以外是透明的
            using (bmp)
            using (var fill = new TextureBrush(bmp))
            using (Graphics g = Graphics.FromImage(round)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillEllipse(fill, 0, 0, Width - 1, Height - 1); }
            return round;
        }

        /// <summary>风格预览图：改键已开启、游戏运行中的样子。</summary>
        internal static Bitmap Sample(string style)
        {
            var s = new PanelState { Mood = Mood.On, On = true, Free = true, Running = true, View = Health.Good, Title = "改键已开启", Hint = "按 Home 暂停", Key = "Home", Active = "默认", Profiles = new[] { "默认", "方案二", "方案三" }.Select(n => new KeyValuePair<string, string>(n, "")).ToList() };
            using (var f = new MiniForm(style, MiniSize.Medium, false, () => s, new MiniActions { Pin = () => { } })) return f.Picture();
        }

        private static bool Animated() { bool on = true; return SystemInformation.TerminalServerSession || !SystemParametersInfo(0x1042, 0, ref on, 0) ? !SystemInformation.TerminalServerSession : on; } // SPI_GETCLIENTAREAANIMATION

        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(int action, int param, ref bool value, int ini);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
    }

    internal enum MiniKind { Plain, Gold, Note, Tab, Switch, Name, Eye, Prev, Next, Pin, Expand, Close }

    /// <summary>小窗口里的按钮。背景由窗口画，所以能放在渐变上。</summary>
    internal sealed class MiniButton : Button
    {
        private readonly MiniForm owner; private bool over, down;
        public MiniKind Kind; public Action Do;
        public bool On;       // 开关已打开、标签已选中、图钉已按下
        public string Short;  // 放不下时改用的文字

        public MiniButton(MiniForm owner, bool focusable)
        {
            this.owner = owner; AutoSize = false; UseMnemonic = false; Margin = new Padding(Space.None);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, focusable); TabStop = focusable; // 固定时点按钮不能抢焦点
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics); }

        private int S(int px) { return owner.S(px); }
        private Font F(float size, bool strong = false) { return owner.F(size, strong); }
        private void Block(Graphics g, Rectangle r, int radius, Color fill, Color border, int width = 1) { owner.Block(g, r, radius, fill, border, width); }
        private bool Acts { get { return Do != null && Enabled; } }

        /// <summary>现在显示的文字：放不下时用短的。</summary>
        internal string Shown { get { return Short != null && Ui.Measure(Text, Font, int.MaxValue, TextFormatFlags.SingleLine).Width > Width - S(12) ? Short : Text; } }

        internal void Draw(Graphics g)
        {
            MiniColors c = owner.Colors;
            GraphicsState was = g.Save();
            g.TranslateTransform(-Left, -Top); owner.Back(g); g.Restore(was);
            var r = new Rectangle(0, 0, Width, Height);
            Color ink = Acts || Do == null ? c.Ink : Ui.Mix(c.Ink, c.Bottom, 0.45F);
            Color wash = over && Acts ? Ui.Mix(c.Bottom, c.Ink, down ? 0.24F : 0.14F) : Color.Empty;
            const TextFormatFlags mid = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.PreserveGraphicsTranslateTransform;
            const TextFormatFlags side = TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsTranslateTransform;
            if (Kind == MiniKind.Plain) { Block(g, r, Sizes.Round, wash.IsEmpty ? Color.Transparent : wash, c.Edge); Ui.Text(g, Shown, Font, r, ink, mid); }
            else if (Kind == MiniKind.Gold)
            {
                Color fill = Enabled ? Ui.Gold : Ui.Mix(Ui.Gold, c.Bottom, 0.5F);
                Block(g, r, Sizes.Round, over && Enabled ? Ui.Mix(fill, Ui.OnGold, down ? 0.16F : 0.07F) : fill, Color.Empty);
                Ui.Text(g, Text, F(Fonts.Body, true), r, Ui.OnGold, mid);
            }
            else if (Kind == MiniKind.Note)
            {
                // 圆点加文字，整体居中；白瓷靠右，和上面的分段对齐。
                int dot = S(6), gap = S(6), wide = Math.Min(Ui.Measure(Text, Font, int.MaxValue, TextFormatFlags.SingleLine).Width, Width - dot - gap);
                int x = owner.Style == "White" ? Width - wide - dot - gap : (Width - wide - dot - gap) / 2;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(c.Moods[On ? 1 : 0])) g.FillEllipse(b, x, (Height - dot) / 2, dot, dot);
                Ui.Text(g, Text, Font, new Rectangle(x + dot + gap, 0, wide + 1, Height), c.Ink, side);
            }
            else if (Kind == MiniKind.Tab)
            {
                if (On) Block(g, r, Sizes.Round - 2, Ui.HighContrast ? Ui.Teal : Ui.Panel, Ui.HighContrast ? Color.Empty : Ui.CellEdge); else if (!wash.IsEmpty) Block(g, r, Sizes.Round - 2, wash, Color.Empty);
                Ui.Text(g, Text, F(Fonts.Body, On), Rectangle.Inflate(r, -S(4), 0), ink, mid);
            }
            else if (Kind == MiniKind.Switch)
            {
                var track = new Rectangle(0, (Height - S(22)) / 2, S(40), S(22));
                Block(g, track, 11, Ui.Mix(On ? Ui.Teal : Ui.Off, Ui.Ink, over ? 0.12F : 0), Color.Empty);
                int knob = S(16), pad = (track.Height - knob) / 2;
                using (var b = new SolidBrush(Ui.Panel)) g.FillEllipse(b, On ? track.Right - knob - pad - 1 : pad, track.Top + pad, knob - 1, knob - 1);
                Ui.Text(g, Text, Font, new Rectangle(S(48), 0, Width - S(48), Height), c.Ink, side);
            }
            else if (Kind == MiniKind.Name) { if (!wash.IsEmpty) Block(g, r, 6, wash, Color.Empty); Ui.Text(g, Text, Font, Rectangle.Inflate(r, -S(4), 0), ink, mid); }
            else if (Kind == MiniKind.Eye) DrawEye(g);
            else { if (!wash.IsEmpty) Block(g, r, 6, wash, Color.Empty); Glyph(g, !Acts ? Ui.Mix(c.Icon, c.Bottom, 0.5F) : over || On ? c.Ink : c.Icon); }
            if (Focused && ShowFocusCues) Block(g, r, Sizes.Round - 2, Color.Transparent, Kind == MiniKind.Gold ? Ui.OnGold : owner.Style == "White" ? Ui.Teal : Ui.HighContrast ? Ui.Ink : Ui.Gold, 2);
        }

        /// <summary>小图标，画在 12×12 的格子里。</summary>
        private void Glyph(Graphics g, Color color)
        {
            float k = S(12) / 12F;
            GraphicsState was = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform((Width - 12 * k) / 2, (Height - 12 * k) / 2); g.ScaleTransform(k, k);
            using (var p = new Pen(color, 1.4F))
            using (var b = new SolidBrush(color))
            {
                Action<float[]> line = v => g.DrawLines(p, Enumerable.Range(0, v.Length / 2).Select(i => new PointF(v[2 * i], v[2 * i + 1])).ToArray());
                if (Kind == MiniKind.Prev) line(new[] { 8F, 1, 3, 6, 8, 11 });
                else if (Kind == MiniKind.Next) line(new[] { 4F, 1, 9, 6, 4, 11 });
                else if (Kind == MiniKind.Close) { line(new[] { 2F, 2, 10, 10 }); line(new[] { 10F, 2, 2, 10 }); }
                else if (Kind == MiniKind.Expand) { line(new[] { 7F, 1, 11, 1, 11, 5 }); line(new[] { 5F, 11, 1, 11, 1, 7 }); line(new[] { 11F, 1, 7, 5 }); line(new[] { 1F, 11, 5, 7 }); }
                else
                {
                    var head = new[] { new PointF(4, 1), new PointF(8, 1), new PointF(7.4F, 5), new PointF(9.5F, 7), new PointF(2.5F, 7), new PointF(4.6F, 5) };
                    if (On) g.FillPolygon(b, head); // 实心表示已固定
                    g.DrawPolygon(p, head); line(new[] { 6F, 7, 6, 11.5F });
                }
            }
            g.Restore(was);
        }

        /// <summary>先知之眼：睁开多少和颜色都表示状态。画在 150×100 的格子里。</summary>
        private void DrawEye(Graphics g)
        {
            float k = Math.Min(Width / 150F, Height / 100F), o = owner.Lid, up = 50 - 58 * o, low = 50 + 46 * o;
            Color c = owner.MoodColor; bool plain = Ui.HighContrast, on = owner.State.Mood == Mood.On;
            Color deep = plain ? Ui.Panel : Color.FromArgb(3, 26, 33), rim = plain ? Ui.Ink : owner.Colors.Ink;
            GraphicsState was = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform((Width - 150 * k) / 2, (Height - 100 * k) / 2); g.ScaleTransform(k, k);
            using (var lid = new GraphicsPath())
            using (var dark = new SolidBrush(deep))
            {
                lid.AddBezier(10, 50, 42, up, 108, up, 140, 50); lid.AddBezier(140, 50, 108, low, 42, low, 10, 50); lid.CloseFigure();
                if (!plain) Glow(g, new RectangleF(1, 1, 148, 98), Color.FromArgb(on ? 130 : 60, c), Color.FromArgb(0, c));
                g.FillPath(dark, lid);
                GraphicsState clip = g.Save();
                g.SetClip(lid, CombineMode.Intersect);
                var iris = new RectangleF(50, 25, 50, 50);
                if (plain) using (var b = new SolidBrush(c)) g.FillEllipse(b, iris); else Glow(g, iris, c, Ui.Mix(deep, c, 0.35F));
                using (var p = new Pen(c, 2)) g.DrawEllipse(p, iris);
                if (Width > S(60)) using (var p = new Pen(deep, 1.5F) { DashPattern = new[] { 2F, 2.7F } }) g.DrawEllipse(p, 58, 33, 34, 34); // 太小时看不清，不画
                using (var pupil = new GraphicsPath())
                {
                    pupil.AddBezier(75, 33, 81, 45, 81, 55, 75, 67); pupil.AddBezier(75, 67, 69, 55, 69, 45, 75, 33);
                    g.FillPath(dark, pupil);
                }
                if (!plain) g.FillEllipse(Brushes.White, 80, 37.5F, 7, 7);
                g.Restore(clip);
                using (var p = new Pen(over && Acts ? c : rim, Math.Max(3, 1.3F / k)) { LineJoin = LineJoin.Round }) g.DrawPath(p, lid);
            }
            g.Restore(was);
        }

        internal static void Glow(Graphics g, RectangleF r, Color center, Color edge)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(r);
                using (var b = new PathGradientBrush(p) { CenterColor = center, SurroundColors = new[] { edge } }) g.FillPath(b, p);
            }
        }
    }

    /// <summary>选择小窗口的风格和大小。点一款立即生效。</summary>
    internal sealed class MiniStyleForm : Dialog
    {
        public MiniStyleForm(string current, string size, Func<string, bool> choose, Func<string, bool> resize) : base("小窗口外观")
        {
            var all = new OptionCard[MiniStyle.Names.Length];
            for (int i = 0; i < all.Length; i++)
            {
                string name = MiniStyle.Names[i];
                Bitmap image = Shrink(MiniForm.Sample(name), Ui.S(200), Ui.S(104));
                all[i] = new OptionCard(MiniStyle.Titles[i] + "：" + MiniStyle.Hints[i], "", image) { Size = new Size(224, 156), Checked = name == MiniStyle.Valid(current) };
                all[i].Click += delegate { if (!choose(name)) Close(); };
                all[i].Disposed += delegate { image.Dispose(); };
            }
            var sizes = new List<Control>();
            foreach (string s in MiniSize.Names)
            {
                string name = s;
                var card = new OptionCard(MiniSize.Title(name), MiniSize.Fits(name) ? Math.Round(MiniSize.Zoom(name) * 100) + "%" : "现在的屏幕上看不清") { Checked = name == MiniSize.Valid(size), Enabled = MiniSize.Fits(name) };
                card.Click += delegate { if (!resize(name)) Close(); };
                sizes.Add(card);
            }
            Label note = Blocks.Words("点一款立即生效。在小窗口上点右键也能换。" + (Ui.HighContrast ? "\n高对比度模式下，小窗口统一用系统颜色的简单样式。" : ""), Ui.Soft);
            FlatButton close = CloseButton();
            Fill(new Control[] { Blocks.Grid(2, Space.Near, all), Blocks.Stack(Space.Near, Blocks.Words("大小", null, Fonts.Title, true), Blocks.Grid(3, Space.Near, sizes.ToArray())), note }, new FlatButton[0], close);
            AcceptButton = close; CancelButton = close;
            ActiveControl = Array.Find(all, b => b.Checked); // 没选中的一得到焦点就会被选中
        }

        /// <summary>缩小到放得下，在 w×h 的透明底上居中。</summary>
        private static Bitmap Shrink(Bitmap from, int w, int h)
        {
            var to = new Bitmap(w, h);
            float k = Math.Min(1, Math.Min((float)w / from.Width, (float)h / from.Height));
            using (from)
            using (Graphics g = Graphics.FromImage(to))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(from, (w - from.Width * k) / 2, (h - from.Height * k) / 2, from.Width * k, from.Height * k);
            }
            return to;
        }
    }
}

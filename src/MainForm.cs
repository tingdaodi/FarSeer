using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FarSeer
{
    internal sealed class MainForm : Form
    {
        private const string SaveText = "保存并应用", LaunchText = "启动游戏", RunningText = "游戏运行中";
        private const string GameplayKey = @"Software\Blizzard Entertainment\Warcraft III\Gameplay";

        private readonly Runtime runtime;
        private readonly GameView view;
        private readonly string configPath;
        private Config config;

        private readonly KeyBox[] grid = new KeyBox[12], items = new KeyBox[6];
        private readonly KeyBox toggle = new KeyBox(), ally = new KeyBox(), enemy = new KeyBox(), nextProfile = new KeyBox(), cheat = new KeyBox(), direct = new KeyBox(); // direct：直达当前方案
        private readonly Pill[] smartGrid = new Pill[12], smartItems = new Pill[6];
        private readonly List<KeyCell> cells = new List<KeyCell>();
        private readonly Select profiles = new Select { Width = 190 };
        private readonly Switch holdAlly = new Switch("始终显示友军血条", "");
        private readonly Switch holdEnemy = new Switch("始终显示敌军血条", "");
        private readonly Switch nativeBars = new Switch("游戏自带的常显血条", "重启游戏生效");
        private readonly Switch blockWin = new Switch("游戏中屏蔽 Win 键", "防止误按后切出游戏，只在游戏里有效");
        private readonly Switch lockMouse = new Switch("鼠标锁定在游戏画面内", "多显示器或窗口模式下不会移出");
        private readonly Switch learn = new Switch("学习技能联动", "按学习技能后，下排键改点上排");
        private readonly Switch startPaused = new Switch("新开游戏时先暂停改键", "推荐开启。进入地图后再按总开关开启，在大厅打字不受影响");
        private readonly Switch sound = new Switch("切换时播放提示音", "开启、暂停和切换方案时响一声");
        private readonly Switch revealMap = new Switch("开全图", "只用于单人，每张新地图开局生效");
        private readonly Switch fixText = new Switch("修复文字重叠和错字", "推荐开启，4K 下更需要");
        private readonly NumberBox viewHeight = new NumberBox("视野高度", ViewPatch.MinHeight, ViewPatch.MaxHeight, 50);
        private readonly Switch viewOn;
        private readonly Switch viewWheel = new Switch("游戏里用 Ctrl+滚轮调节", "向前拉近，向后拉远，每格 100");
        private readonly Switch wideFix = new Switch("宽屏修正", "人物不再被横向拉宽。底部操作面板仍按原样拉伸");
        private readonly Switch windowed = new Switch("窗口模式", "用“启动游戏”打开时有效", null, new[] { "全屏", "窗口" });
        private readonly Tile resolution, font, iconTile, miniTile, aboutTile;
        private readonly Label viewStatus = Blocks.Words("");
        private int activeTicks; // 游戏连续处于前台的时间，单位为 timer 的间隔
        private readonly NumberBox delay = new NumberBox("点击延迟（毫秒）", 5, 100, 1);
        private readonly PictureBox logo = new PictureBox { Size = new Size(32, 32), SizeMode = PictureBoxSizeMode.Zoom };
        private readonly Label stateDot = Blocks.Words("●"), stateTitle = Blocks.Words("", null, Fonts.Row, true), stateHint = Blocks.Words("", Ui.Soft);
        private FlatButton launch; private int launchTicks;
        private Card stateCard; // 底色跟着改键状态变
        private readonly FlatButton flip = new FlatButton(""), admin = new FlatButton("以管理员身份重启");
        private readonly FlatButton calibrate = new FlatButton("校准"), save = new FlatButton(SaveText, Look.Primary);
        private readonly FlatButton preview = new FlatButton("键盘预览");
        private readonly Label tipLine = Blocks.Words("", Ui.HighContrast ? Ui.Ink : Ui.Dark), savedLine = Blocks.Words("");
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly Timer timer = new Timer { Interval = 250 };
        private readonly Timer wheelTimer = new Timer { Interval = 120 }; // 连续滚动时合并成一次写入
        private int wheelHeight;
        private readonly Label gameTitle = Blocks.Words("", Ui.OnDark, Fonts.Title, true);
        private readonly Label gamePath = new TextLabel { AutoSize = false, ForeColor = Ui.DarkSoft, Height = 18, MaximumSize = new Size(0, 18), Dock = DockStyle.Fill, Margin = new Padding(Space.None) };
        private readonly Dictionary<Color, Icon> icons = new Dictionary<Color, Icon>(); // 当前图标在各状态下的托盘图标
        private Color stateColor = Ui.Off; private Mood mood; private string miniHint = "";
        private string stateText; // 状态的完整一句话，也是托盘图标的提示
        private Icon windowIcon;
        private readonly Timer savedTimer = new Timer { Interval = 2000 }; // 保存成功后按钮上的提示显示多久

        public static readonly string[] PageNames = { "键位", "画面", "功能", "工具" };
        private const int PageWidth = 760, ViewPage = 1, ToolPage = 3;
        private readonly List<TableLayoutPanel> pages = new List<TableLayoutPanel>();
        private readonly List<FlatButton> nav = new List<FlatButton>();
        private readonly Panel host = new Panel { Width = PageWidth, Margin = new Padding(Space.None, Space.None, Space.None, Space.Group) };
        private int page;
        private bool loading;      // 正在把设置填进窗口，不用逐格刷新
        private KeyCell editing;   // 正在修改的格子
        private string selectedKey = ""; // 最近选中的格子上的按键，键盘预览里会标出来
        private KeyboardForm keyboard;
        private MiniForm mini;
        private readonly PopupMenu moreMenu = new PopupMenu();
        private readonly ToolTip longKey = new ToolTip(); // 组合键太长、格子里写不下时，悬停显示全名
        private int miniOpened;    // 小窗口上次从托盘打开的时刻
        private int miniClosed;    // 小窗口上次收起的时刻
        private TableLayoutPanel root;
        private double firstX, firstY;
        private int calibrationStep; // 0 没在校准；1、2 是技能栏的左上、右下格；3、4 是包裹栏的
        private bool savedBars;      // “游戏自带的常显血条”上次读到或写入的值，它存在注册表，不在 config 里
        private bool closing;        // 已经问过要不要保存

        /// <summary>有未保存的修改时询问是否保存。测试时替换，以免弹窗。</summary>
        internal Func<DialogResult> AskSave;
        /// <summary>询问方案名称：标题、原来的名称、是否让用户选择复制键位。取消时返回 null。测试时替换。</summary>
        internal Func<string, string, bool, NameAnswer> AskName;
        /// <summary>游戏是否在运行。测试时替换。</summary>
        internal Func<bool> GameRunning = () => false;
        /// <summary>确认删除方案，参数是方案名。测试时替换。</summary>
        internal Func<string, bool> AskDelete;
        internal sealed class NameAnswer { public string Name; public bool CopyKeys; }

        public MainForm(Runtime runtime, GameView view, Config config, string configPath)
        {
            this.runtime = runtime; this.view = view; this.config = config; this.configPath = configPath;
            Text = "FarSeer 先知 " + AppInfo.Version + " - 魔兽争霸3 单机改键与画面助手";
            Font = Fonts.Get(Fonts.Body);
            SuspendLayout(); // 控件都放好之后再统一缩放
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            StartPosition = FormStartPosition.CenterScreen;

            if (string.IsNullOrEmpty(config.GamePath)) config.GamePath = Launcher.Detect();
            AskSave = ShowSaveDialog;
            AskName = ShowNameDialog; AskDelete = ShowDeleteDialog; GameRunning = FindGame;
            viewOn = new Switch("视野高度", "游戏默认 1650。改数字并保存后，回到游戏一两秒镜头会移过去", viewHeight);
            resolution = new Tile("分辨率", new FlatButton("修改", Look.Plain, EditResolution));
            font = new Tile("游戏字体", new FlatButton("更换", Look.Plain, EditFont));
            iconTile = new Tile("程序图标", new FlatButton("更换", Look.Plain, () => { using (var f = new IconForm(config.Icon, ChangeIcon)) f.ShowDialog(this); }));
            miniTile = new Tile("小窗口外观", new FlatButton("更换", Look.Plain, () => { using (var f = new MiniStyleForm(config.MiniStyle, config.MiniSize, ChooseMiniStyle, ChooseMiniSize)) f.ShowDialog(this); }));
            aboutTile = new Tile("关于", new FlatButton("查看", Look.Plain, ShowAbout));
            aboutTile.Show(AppInfo.Version, "使用说明和反馈地址");
            BuildLayout(); ShowLooks();
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi; // 必须放在装好控件之后，否则有的控件会被放大两次
            ResumeLayout(true);
            ShowGame(); ShowCurrent();
            savedBars = ReadNativeBars();
            LoadToUi(config);
            RefreshIcon();

            runtime.Calibrated += (x, y) => Post(() => OnCalibrated(x, y));
            runtime.ProfileRequested += name => Post(() => SwitchFromGame(name));
            runtime.HeightRequested += n => Post(() => OnWheel(n));
            wheelTimer.Tick += delegate { wheelTimer.Stop(); ApplyWheel(); };
            savedTimer.Tick += delegate { savedTimer.Stop(); save.Text = SaveText; };
            timer.Tick += delegate { UpdateStatus(); };
            timer.Start();
            UpdateStatus();
        }

        /// <summary>转到界面线程执行。窗口还没建好或正在关闭时忽略。</summary>
        private void Post(Action action)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { } // 检查之后刚好关闭
        }

        private void BuildLayout()
        {
            var tip = new ToolTip();
            BackColor = Ui.Back; ForeColor = Ui.Ink;
            pages.Add(Page(ProfileBar(tip), KeyCards(tip), ProfileCard(tip), HotkeyCard(tip)));
            pages.Add(Page(MemoryCard(), NextLaunchCard()));
            pages.Add(Page(new Card(Blocks.Head("改键"), startPaused, new ActionRow("点击延迟（毫秒）", "点不准或智能施法没反应时调大", delay), sound),
                Blocks.Grid(2, Space.Group, new Card(Blocks.Head("血条"), nativeBars, holdAlly, holdEnemy), new Card(Blocks.Head("防误触"), blockWin, lockMouse))));
            pages.Add(ToolPages());
            foreach (Control p in pages) host.Controls.Add(p);

            TableLayoutPanel right = Blocks.Table(1);
            right.Padding = new Padding(Space.Near, Space.Group, Space.Edge, Space.Edge);
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, PageWidth));
            right.Controls.Add(GameCard()); right.Controls.Add(host); right.Controls.Add(Footer());
            root = Blocks.Table(2);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 172)); root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.Controls.Add(Side(), 0, 0); root.Controls.Add(right, 1, 0);
            Controls.Add(root);
            ShowPage(0);

            tray.ContextMenuStrip = TrayMenu();
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleMini(); };
            tray.DoubleClick += delegate { LeaveMini(); };
            tray.Visible = true;
        }

        // ---------- 左侧：导航和状态 ----------

        private Control Side()
        {
            var side = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, Margin = new Padding(Space.None), Padding = new Padding(Space.Group, Space.Edge, Space.Near, Space.Edge), Size = new Size(172, 300) };
            // 切换的是整个窗口，所以和程序名放在一起，不放进下面的状态里。
            var mini = new FlatButton("小窗口", Look.Text, GoMini) { Anchor = AnchorStyles.Right, AccessibleDescription = "收起主窗口，只在桌面上显示状态和常用按钮" };
            TableLayoutPanel brand = Blocks.Table(2);
            brand.Dock = DockStyle.Fill;
            brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); brand.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            brand.Controls.Add(Blocks.Line(Space.Group, logo, Blocks.Words("先知", null, Fonts.Hero, true)), 0, 0); brand.Controls.Add(mini, 1, 0);
            brand.Margin = new Padding(Space.Tight, Space.None, Space.None, Space.Edge);
            side.Controls.Add(brand);
            for (int i = 0; i < PageNames.Length; i++)
            {
                int n = i;
                var b = new FlatButton(PageNames[i], Look.Nav, () => ShowPage(n)) { Dock = DockStyle.Fill, Margin = new Padding(Space.None, Space.None, Space.None, Space.Tight), AccessibleRole = AccessibleRole.PageTab };
                nav.Add(b); side.Controls.Add(b);
            }
            flip.Click += delegate { FlipRemap(); };
            admin.Click += delegate { RestartAsAdmin(); };
            admin.Visible = false;
            admin.Margin = new Padding(Space.None, Space.Near, Space.None, Space.None);
            stateHint.MaximumSize = new Size(128, 0); stateHint.Margin = new Padding(Space.None, Space.Tight, Space.None, Space.Near);
            stateCard = new Card(Ui.Panel, Blocks.Line(Space.Tight, stateDot, stateTitle), stateHint, flip, admin) { Dock = DockStyle.None, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, Margin = new Padding(Space.None), Padding = new Padding(Space.Group) };
            side.Controls.Add(stateCard);
            for (int i = 0; i <= PageNames.Length; i++) side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            side.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // 状态卡片占满剩余高度，靠下放
            return side;
        }

        private void FlipRemap() { runtime.Engine.ToggleBypassed(runtime.Engine.ToggleVk, false); UpdateStatus(); }

        internal int CurrentPage { get { return page; } }
        internal IList<TableLayoutPanel> Pages { get { return pages; } }

        internal void ShowPage(int n)
        {
            page = n;
            for (int i = 0; i < pages.Count; i++) { pages[i].Visible = i == n; nav[i].Selected = i == n; }
            tipLine.Visible = n == 0;
            if (n == ViewPage) ShowCurrent();
            if (IsHandleCreated) ShowSaved();
            UpdatePreview();
        }

        private static TableLayoutPanel Page(params Control[] parts)
        {
            TableLayoutPanel p = Blocks.Table(1);
            p.MinimumSize = p.MaximumSize = new Size(PageWidth, 0);
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (Control c in parts) p.Controls.Add(c);
            parts[parts.Length - 1].Margin = new Padding(Space.None); // 下面的空由页面外层留
            return p;
        }

        /// <summary>按最高的一页留高度，换页时窗口大小不变。</summary>
        private void SizePages()
        {
            int height = 0;
            foreach (TableLayoutPanel p in pages) height = Math.Max(height, p.GetPreferredSize(new Size(p.MinimumSize.Width, 0)).Height);
            host.Size = new Size(pages[0].MinimumSize.Width, height);
        }

        private Control GameCard()
        {
            var words = Blocks.Table(1);
            words.Dock = DockStyle.Fill;
            words.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            words.Controls.Add(gameTitle); words.Controls.Add(gamePath);
            launch = new FlatButton(LaunchText, Look.Launch, LaunchGame) { MinimumSize = new Size(104, Sizes.Control) }; // 换成“游戏运行中”时宽度不变
            var line = Blocks.Table(2);
            line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            line.Controls.Add(words, 0, 0); line.Controls.Add(Blocks.Line(Space.Near, new FlatButton("选择游戏目录", Look.OnDark, () => ChooseGame()), launch), 1, 0);
            return new Card(Ui.Dark, line);
        }

        private Control Footer()
        {
            save.Click += delegate { SaveFromUi(); };
            save.Padding = new Padding(Space.Edge, Space.None, Space.Edge, Space.None); save.Anchor = AnchorStyles.Right;
            tipLine.MaximumSize = new Size(340, 0); tipLine.Anchor = AnchorStyles.Left;
            savedLine.MaximumSize = new Size(290, 0); savedLine.Anchor = AnchorStyles.Right; savedLine.Margin = new Padding(Space.None, Space.None, Space.Group, Space.None);
            var f = Blocks.Table(3);
            f.RowCount = 1; f.Dock = DockStyle.Fill;
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            f.RowStyles.Add(new RowStyle(SizeType.Absolute, 34)); // 提示有两行时也不改变窗口高度
            f.Controls.Add(tipLine, 0, 0); f.Controls.Add(savedLine, 1, 0); f.Controls.Add(save, 2, 0);
            return f;
        }

        // ---------- 各页内容 ----------

        private Control ProfileBar(ToolTip tip)
        {
            profiles.SelectionChangeCommitted += delegate { SwitchFromUi((string)profiles.SelectedItem); };
            profiles.AccessibleName = "方案";
            preview.Click += delegate { SetPreview(!config.KeyboardOn); };
            tip.SetToolTip(profiles, "每张地图可以存一套键位。");
            tip.SetToolTip(preview, "打开一张键盘图，看每个键的用途和哪些键还空着。改键位时会跟着变。");
            moreMenu.Items.Add("导入方案…", null, delegate { ImportProfile(); });
            moreMenu.Items.Add("导出方案…", null, delegate { ExportProfile(); });
            moreMenu.Items.Add(new ToolStripSeparator());
            moreMenu.Items.Add("删除这个方案…", null, delegate { DeleteProfile(); });
            FlatButton more = new FlatButton("更多") { Arrow = true };
            more.Click += delegate { moreMenu.Show(more, new Point(0, more.Height + Ui.S(Space.Tight))); };
            tip.SetToolTip(more, "导入、导出或删除方案");
            TableLayoutPanel bar = Blocks.Table(2);
            bar.Dock = DockStyle.Fill; bar.Margin = new Padding(Space.None, Space.None, Space.None, Space.Group);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.Controls.Add(Blocks.Line(Space.Near, Blocks.Words("方案", null, Fonts.Row, true), profiles, new FlatButton("新建", Look.Plain, NewProfile), new FlatButton("改名", Look.Plain, RenameProfile), more), 0, 0);
            bar.Controls.Add(preview, 1, 0);
            return bar;
        }

        private void RestoreDefaultKeys()
        {
            var d = new Config(); // 只取键位，其他设置保持界面上现在的样子
            for (int i = 0; i < 12; i++) grid[i].Text = d.Grid[i];
            for (int i = 0; i < 6; i++) items[i].Text = d.Items[i];
            toggle.Text = d.ToggleKey; ally.Text = d.AllyBarKey; enemy.Text = d.EnemyBarKey;
            nextProfile.Text = d.NextProfileKey; cheat.Text = d.CheatKey;
        }

        private Control KeyCards(ToolTip tip)
        {
            for (int i = 0; i < 18; i++)
            {
                var c = new Pill();
                tip.SetToolTip(c, "智能施法：触发后自动在鼠标位置点左键。\n只给需要选目标的技能或物品开启；按住 Ctrl 再按可临时普通施法。");
                if (i < 12) smartGrid[i] = c; else smartItems[i - 12] = c;
            }
            var g = new Control[12]; var it = new Control[6];
            for (int i = 0; i < 12; i++) g[i] = NewCell(Config.GridNames[i], grid[i] = new KeyBox(), smartGrid[i], true);
            for (int i = 0; i < 6; i++) it[i] = NewCell("第 " + (i + 1) + " 格", items[i] = new KeyBox(), smartItems[i], true);

            TableLayoutPanel both = Blocks.Grid(new[] { 64F, 36F }, Space.Group,
                new Card(Blocks.Head("技能栏", "", Blocks.Words("点亮“智能”：按键后自动在鼠标位置施法", Ui.Soft)), Blocks.Grid(4, Space.Near, g)),
                new Card(Blocks.Head("包裹栏"), Blocks.Grid(2, Space.Near, it)));
            both.Margin = new Padding(Space.None, Space.None, Space.None, Space.Group);
            return both;
        }

        /// <summary>除了格子以外，跟着方案走的设置。</summary>
        private Control ProfileCard(ToolTip tip)
        {
            KeyCell cell = NewCell("直达本方案", direct, null, false);
            cell.Anchor = AnchorStyles.None; cell.Size = new Size(110, Sizes.Control);
            tip.SetToolTip(direct, "在游戏里按这个键，直接切到现在选中的这个方案。\n每个方案各设一个；留空表示不用。");
            return new Card(Blocks.Grid(2, 2 * Space.Edge, learn, new ActionRow("直达键", "在游戏里按它，直接切到本方案", cell))) { Padding = new Padding(Space.Edge, Space.Tight, Space.Edge, Space.Tight) };
        }

        private Control HotkeyCard(ToolTip tip)
        {
            string[] names = { "总开关", "友军血条", "敌军血条", "全图秘籍(单人)", "下一个方案" };
            KeyBox[] boxes = { toggle, ally, enemy, cheat, nextProfile };
            var keys = new Control[boxes.Length];
            for (int i = 0; i < boxes.Length; i++) keys[i] = Blocks.Stack(Space.Tight, Blocks.Words(names[i], Ui.Soft), NewCell(names[i], boxes[i], null, false));
            var defaults = new FlatButton("恢复默认键位", Look.Text, RestoreDefaultKeys) { MinimumSize = new Size(0, 24) };
            tip.SetToolTip(defaults, "只恢复技能栏、包裹栏和热键的按键，其他设置不变。\n点“保存并应用”后才生效。");
            return new Card(Blocks.Head("热键", "所有方案共用", defaults), Blocks.Grid(keys.Length, Space.Near, keys));
        }

        private KeyCell NewCell(string title, KeyBox box, Pill smart, bool inside)
        {
            var cell = new KeyCell(title, box, smart, inside) { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            cells.Add(cell);
            box.TextChanged += delegate { longKey.SetToolTip(box, box.Text.Length > 14 ? box.Text : ""); };
            box.TextChanged += delegate { if (editing == cell) selectedKey = box.Text; RefreshKeys(); };
            box.Enter += delegate { editing = cell; selectedKey = box.Text; ShowTip(); UpdatePreview(); };
            box.Leave += delegate { if (editing == cell) editing = null; ShowTip(); };
            return cell;
        }

        private Control MemoryCard()
        {
            viewOn.CheckedChanged += delegate { viewWheel.Enabled = viewOn.Checked; };
            viewWheel.Enabled = false;
            viewStatus.MaximumSize = new Size(PageWidth - 2 * Space.Edge, 0); viewStatus.Margin = new Padding(Space.None, Space.None, Space.None, Space.Tight);
            viewWheel.Margin = new Padding(Space.Edge, Space.None, Space.None, Space.None); // 依赖上面的“视野高度”，所以缩进
            return new Card(Blocks.Head("游戏画面", "用“启动游戏”进入才生效，关闭本工具时还原"), viewStatus, viewOn, viewWheel, wideFix, revealMap, fixText);
        }

        private Control NextLaunchCard()
        {
            TableLayoutPanel tiles = Blocks.Grid(3, Space.Group, resolution, font, windowed);
            tiles.Margin = new Padding(Space.None, Space.Tight, Space.None, Space.None);
            return new Card(Blocks.Head("启动设置", "下次启动游戏生效，修改前先退出游戏"), tiles);
        }

        /// <summary>在小卡片上写出现在的图标和小窗口风格。</summary>
        private void ShowLooks()
        {
            iconTile.Show(AppIcon.Titles[Array.IndexOf(AppIcon.Names, AppIcon.Valid(config.Icon))], "窗口、任务栏和托盘");
            string style = MiniStyle.Valid(config.MiniStyle);
            miniTile.Show(MiniStyle.Titles[Array.IndexOf(MiniStyle.Names, style)], "大小：" + MiniSize.Title(MiniSize.Valid(config.MiniSize)));
        }

        /// <summary>在小卡片上写出现在的分辨率和字体。</summary>
        internal void ShowCurrent()
        {
            Size now = GameSettings.ReadResolution(GameSettings.VideoKey), was = new Size(config.OriginalWidth, config.OriginalHeight);
            if (now.IsEmpty) resolution.Show("未找到", "先启动一次游戏，或直接选一个");
            else
            {
                string ratio = GameSettings.Ratio(now), old = was.IsEmpty || was == now ? "" : "原来是 " + GameSettings.Show(was);
                resolution.Show(GameSettings.Show(now), ratio + (ratio.Length > 0 && old.Length > 0 ? "，" : "") + old);
            }

            string name = "未知", more = "可以换成已安装的字体";
            if (!System.IO.File.Exists(config.GamePath)) more = "先选择游戏目录";
            else
                try { name = GameFont.Read(System.IO.Path.GetDirectoryName(config.GamePath)).Caption; }
                catch (System.IO.IOException) { more = "读取失败，可能没有权限"; }
                catch (UnauthorizedAccessException) { more = "读取失败，可能没有权限"; }
            font.Show(name, more);
        }

        private TableLayoutPanel ToolPages()
        {
            calibrate.Click += delegate { ToggleCalibration(); if (calibrationStep == 1) ShowCalibrationHelp(); };
            FlatButton copy = new FlatButton("复制");
            copy.Click += delegate { if (CopyReport("")) copy.Flash("已复制 ✓"); };
            return Page(
                new Card(new ActionRow("功能没生效？先做一键自检", "逐项检查游戏、改键和画面功能，并说明该怎么办", new FlatButton("开始自检", Look.Primary, ShowSelfCheck), true)) { Padding = new Padding(Space.Wide, Space.Edge, Space.Wide, Space.Edge) },
                new Card(Blocks.Head("排查问题"), new ActionRow("校准格子位置", "按键点错格子时，在游戏里重新记录技能栏和包裹栏的位置", calibrate),
                    new ActionRow("诊断信息", "反馈问题时附上。不含聊天、其他按键和文件路径", copy)),
                new Card(Blocks.Head("程序"), Blocks.Grid(3, Space.Group, iconTile, miniTile, aboutTile)));
        }

        // ---------- 键位的即时提示和键盘预览 ----------

        private void ShowTip()
        {
            tipLine.Text = editing == null ? "点一个格子，再按新的按键" : "正在修改“" + editing.Title + "”：直接按新的按键，Backspace 清除" + (editing.Smart ? "。已开智能施法，按住 Ctrl 再按可以临时普通施法" : "");
        }

        /// <summary>按键改动后：标出重复的格子，更新底部提示和键盘预览。</summary>
        private void RefreshKeys()
        {
            if (loading) return;
            var map = new KeyMap(FromUi());
            foreach (KeyCell c in cells) c.Clash = map.Clash(c.Box.Text);
            holdAlly.Hint = BarHint("[", ally.Text); holdEnemy.Hint = BarHint("]", enemy.Text);
            ShowSaved();
            UpdatePreview();
        }

        private static string BarHint(string gameKey, string hotkey) { return "替你按住 " + gameKey + " 键。" + (hotkey.Length > 0 ? "游戏里按 " + hotkey + " 临时开关" : "没有设热键，不能临时开关"); }

        private void ShowSaved()
        {
            Config c = FromUi();
            List<string> errors = c.Validate(null);
            bool dirty = nativeBars.Checked != savedBars || c.ToJson() != config.ToJson();
            string text = errors.Count > 0 ? errors[0] : dirty ? "● 有未保存的修改" : "已全部保存";
            if (savedLine.Text != text) savedLine.Text = text;
            savedLine.ForeColor = errors.Count > 0 ? Ui.Red : dirty ? Ui.Orange : Ui.Soft;
            save.Visible = savedLine.Visible = page != ToolPage || dirty || errors.Count > 0 || savedTimer.Enabled; // “工具”页没有要保存的内容
            save.Look = dirty || errors.Count > 0 ? Look.Primary : Look.Plain; // 没有修改时只是变淡，仍然能点：画面功能写入失败后，重新保存可以再试
        }

        internal KeyboardForm Keyboard { get { return keyboard; } }

        internal void SetPreview(bool on)
        {
            if (config.KeyboardOn != on)
            {
                Config c = config.Clone();
                c.KeyboardOn = on;
                if (!Apply(c)) return;
            }
            UpdatePreview(true);
        }

        private Rectangle boundTo; // 键盘预览最近一次是按主窗口的哪个位置摆的；空表示还没摆好
        private Point dragFrom;

        /// <summary>键盘预览只在键位页、主窗口看得见时显示，内容跟着窗口里的按键变，不用先保存。</summary>
        /// <param name="makeRoom">是用户要打开预览：两边放不下时可以挪动主窗口。</param>
        private void UpdatePreview(bool makeRoom = false)
        {
            if (loading) return;
            preview.Selected = config.KeyboardOn;
            bool show = config.KeyboardOn && page == 0 && Visible && IsHandleCreated && WindowState == FormWindowState.Normal;
            if (!show) { boundTo = Rectangle.Empty; if (keyboard != null) keyboard.Hide(); return; }
            bool first = keyboard == null;
            if (first)
            {
                keyboard = new KeyboardForm { Icon = Icon };
                keyboard.Dismissed += () => SetPreview(false);
                keyboard.ResizeBegin += delegate { dragFrom = keyboard.Location; };
                keyboard.ResizeEnd += delegate { if (keyboard.Location != dragFrom) DropPreview(); };
            }
            keyboard.Show(new KeyMap(FromUi()), selectedKey, config.ActiveProfile);
            if (keyboard.Visible) return;
            if (first) { keyboard.Location = new Point(-32000, -32000); keyboard.Show(this); } // 显示之后才知道缩放后的大小
            if ((first || makeRoom) && config.KeyboardOffsetX == null) Left = MakeRoom(Bounds, keyboard.Width, Screen.FromControl(this).WorkingArea);
            PlacePreview();
            keyboard.Visible = true;
        }

        private void PlacePreview()
        {
            Point? want = null;
            if (config.KeyboardOffsetX != null && config.KeyboardOffsetY != null) want = new Point(Left + config.KeyboardOffsetX.Value, Top + config.KeyboardOffsetY.Value);
            keyboard.Location = PlaceBeside(Bounds, keyboard.Size, want, Screen.FromControl(this).WorkingArea, Screen.AllScreens.Select(s => s.WorkingArea));
            boundTo = Bounds;
        }

        /// <summary>用户选的位置基本看得全就用它，否则（主窗口太靠边、拔掉了显示器）贴到主窗口旁边放得下的一侧。</summary>
        internal static Point PlaceBeside(Rectangle main, Size size, Point? want, Rectangle area, IEnumerable<Rectangle> screens)
        {
            if (want != null)
            {
                var r = new Rectangle(want.Value, size);
                long seen = screens.Select(s => Rectangle.Intersect(s, r)).Sum(x => (long)x.Width * x.Height);
                if (seen >= 0.9 * r.Width * r.Height) return want.Value;
            }
            return Beside(main, size, area);
        }

        /// <summary>主窗口从 was 变到 now 时，预览跟到哪里：在右侧的跟着右边缘，其余跟着左边缘。</summary>
        internal static Point Follow(Rectangle was, Rectangle now, Point at)
        {
            return new Point(at.X + (at.X >= was.Right ? now.Right - was.Right : now.Left - was.Left), at.Y + now.Top - was.Top);
        }

        /// <summary>预览拖到主窗口左右两侧附近时吸附上去，顶边或底边接近时也对齐。</summary>
        internal static Point Snap(Rectangle main, Rectangle r)
        {
            int gap = Ui.S(8), near = Ui.S(24);
            if (r.Bottom <= main.Top || r.Top >= main.Bottom) return r.Location;
            int x = Math.Abs(r.Left - main.Right - gap) <= near ? main.Right + gap : Math.Abs(main.Left - gap - r.Right) <= near ? main.Left - gap - r.Width : r.X;
            if (x == r.X && r.Left != main.Right + gap && r.Right != main.Left - gap) return r.Location;
            int y = Math.Abs(r.Top - main.Top) <= near ? main.Top : Math.Abs(r.Bottom - main.Bottom) <= near ? main.Bottom - r.Height : r.Y;
            return new Point(x, y);
        }

        private void FollowMain()
        {
            if (keyboard == null || !keyboard.Visible || boundTo.IsEmpty || WindowState != FormWindowState.Normal || Bounds == boundTo) return;
            keyboard.Location = Follow(boundTo, Bounds, keyboard.Location);
            boundTo = Bounds;
        }

        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); FollowMain(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); FollowMain(); }

        /// <summary>主窗口拖完后重新摆一次：拖动中跟出屏幕的预览换到放得下的一侧，有地方了再回到原来的位置。</summary>
        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (keyboard != null && keyboard.Visible && !boundTo.IsEmpty) PlacePreview();
        }

        /// <summary>两边都放不下、但并排放得下时，主窗口要左移到哪里；其他情况不动。</summary>
        internal static int MakeRoom(Rectangle main, int width, Rectangle area)
        {
            int gap = Ui.S(8), left = area.Right - width - gap - main.Width;
            bool beside = main.Right + gap + width <= area.Right || main.Left - gap - width >= area.Left;
            return beside || left < area.Left || !area.IntersectsWith(main) ? main.Left : left;
        }

        /// <summary>放在主窗口右边；放不下就放左边；都放不下就靠屏幕右下角，少挡住格子。</summary>
        internal static Point Beside(Rectangle main, Size size, Rectangle area)
        {
            int gap = Ui.S(8), top = Math.Max(area.Top, Math.Min(main.Top, area.Bottom - size.Height));
            if (main.Right + gap + size.Width <= area.Right) return new Point(main.Right + gap, top);
            if (main.Left - gap - size.Width >= area.Left) return new Point(main.Left - gap - size.Width, top);
            return new Point(Math.Max(area.Left, area.Right - size.Width), Math.Max(area.Top, area.Bottom - size.Height));
        }

        /// <summary>用户拖完预览：吸附，并记住它和主窗口的相对位置。</summary>
        internal void DropPreview()
        {
            keyboard.Location = Snap(Bounds, keyboard.Bounds);
            int x = keyboard.Left - Left, y = keyboard.Top - Top;
            if (config.KeyboardOffsetX == x && config.KeyboardOffsetY == y) return;
            Config c = config.Clone();
            c.KeyboardOffsetX = x; c.KeyboardOffsetY = y;
            Apply(c);
        }

        // ---------- 托盘 ----------

        private PanelState ReadPanel()
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var d in config.DirectKeys()) list.Add(new KeyValuePair<string, string>(d.Key, d.Value ?? ""));
            return new PanelState
            {
                Mood = mood, Title = stateTitle.Text, Hint = miniHint, Key = config.ToggleKey, On = runtime.Engine.On && !runtime.Engine.Chat,
                Active = config.ActiveProfile, Profiles = list, Free = IsWindowEnabled(Handle), Running = GameRunning(), View = view.NeedsAdmin ? Health.Bad : view.Health
            };
        }

        internal MiniForm Mini { get { return mini; } }

        internal MiniForm NewMini(bool pinned)
        {
            var made = new MiniForm(config.MiniStyle, config.MiniSize, pinned, ReadPanel, new MiniActions
            {
                Flip = FlipRemap, Start = LaunchGame, Restart = RestartAsAdmin, Check = () => { ShowWindow(); ShowSelfCheck(); }, Expand = ShowWindow,
                Pin = () => PinMini(!mini.Pinned), Exit = Close, Pick = SwitchFromUi, Style = name => ChooseMiniStyle(name), Size = name => ChooseMiniSize(name)
            });
            made.Moved += () => RememberMini(true, made.Location);
            made.FormClosed += (s, e) =>
            {
                if (mini != made) return; // 换成了另一个，或者程序正在退出
                mini = null; miniClosed = Environment.TickCount;
                if (made.Pinned && e.CloseReason == CloseReason.UserClosing) RememberMini(false, null);
            };
            return made;
        }

        private bool RememberMini(bool pinned, Point? at)
        {
            if (config.MiniPinned == pinned && (at == null || config.MiniX == at.Value.X && config.MiniY == at.Value.Y)) return true;
            Config c = config.Clone();
            c.MiniPinned = pinned;
            if (at != null) { c.MiniX = at.Value.X; c.MiniY = at.Value.Y; }
            return Apply(c);
        }

        /// <summary>固定或取消固定。是否抢焦点在窗口创建时就定了，所以换一个新的放在原处。</summary>
        internal void PinMini(bool on)
        {
            MiniForm old = mini;
            Point at = old.Location;
            if (config.MiniKeep != on) { Config c = config.Clone(); c.MiniKeep = on; if (!Apply(c)) return; }
            if (!RememberMini(on, on ? at : (Point?)null)) return;
            mini = NewMini(on);
            old.Close();
            if (on) mini.OpenPinned(at); else { mini.Location = at; mini.Show(); mini.Activate(); }
        }

        private void OpenMini()
        {
            mini = NewMini(true);
            mini.OpenPinned(config.MiniX == null || config.MiniY == null ? (Point?)null : new Point(config.MiniX.Value, config.MiniY.Value));
        }

        /// <summary>从主窗口换到小窗口。没保存的修改还留在主窗口里。</summary>
        internal void GoMini()
        {
            if (mini != null && !mini.Pinned) mini.Close();
            if (mini == null) { if (!RememberMini(true, null)) return; OpenMini(); }
            Hide();
        }

        internal bool ChooseMiniStyle(string name) { return ChangeMini(name, config.MiniSize); }
        internal bool ChooseMiniSize(string name) { return ChangeMini(config.MiniStyle, name); }

        private bool ChangeMini(string style, string size)
        {
            Config c = config.Clone();
            c.MiniStyle = style; c.MiniSize = size;
            if (!Apply(c)) return false;
            ShowLooks();
            if (mini != null) { mini.SetLook(style, size); if (mini.Pinned) RememberMini(true, mini.Location); }
            return true;
        }

        /// <summary>双击托盘图标：换到主窗口。第一下点击刚打开的小窗口要收回去。</summary>
        internal void LeaveMini()
        {
            if (mini != null && unchecked(Environment.TickCount - miniOpened) < SystemInformation.DoubleClickTime + 250) mini.Close();
            ShowWindow();
        }

        /// <summary>左键点托盘图标：没有小窗口就打开，有就收起。默认是固定的；用户取消过固定，就弹出点别处会收起的那种。</summary>
        internal void ToggleMini()
        {
            if (mini != null) { mini.Close(); return; }
            if (unchecked(Environment.TickCount - miniClosed) < 300) return; // 弹出的窗口刚因为点图标失去焦点而收起，不能再打开
            miniOpened = Environment.TickCount;
            if (config.MiniKeep) { if (RememberMini(true, null)) OpenMini(); return; }
            mini = NewMini(false);
            mini.OpenAt(Cursor.Position);
        }

        private bool started;
        /// <summary>上次退出时固定着小窗口的，启动后直接显示小窗口，主窗口留在托盘里。</summary>
        protected override void SetVisibleCore(bool value)
        {
            if (!started && value)
            {
                started = true;
                if (config.MiniPinned) { if (!IsHandleCreated) CreateHandle(); base.SetVisibleCore(false); OpenMini(); return; }
            }
            base.SetVisibleCore(value);
        }
        private void ShowAbout() { using (var f = new AboutForm(config.Icon)) f.ShowDialog(this); }

        private void ShowSelfCheck() { using (var f = new CheckForm(Examine, CopyReport)) f.ShowDialog(this); }

        internal List<CheckItem> Examine()
        {
            return SelfCheck.Run(config, configPath, new Situation
            {
                GameRunning = GameRunning(), InputBlocked = runtime.NeedsAdmin, ViewNeedsAdmin = view.NeedsAdmin, HooksReady = runtime.HooksReady,
                RemapOn = runtime.Engine.On, Chat = runtime.Engine.Chat, Unsaved = Dirty, View = view.Health, ViewStatus = view.Status,
                Resolution = GameSettings.ReadResolution(GameSettings.VideoKey)
            });
        }

        /// <summary>复制诊断信息；first 放在最前面。</summary>
        private bool CopyReport(string first)
        {
            string text = (first.Length > 0 ? first + "\r\n" : "") + Report.Build(config, view.Status, runtime.NeedsAdmin, runtime.Diagnostics());
            Form owner = ActiveForm ?? this; // 可能是从自检窗口点的
            try { Clipboard.SetText(text); }
            catch (ExternalException ex) { Dialog.Tell(owner, "复制失败", "请再试一次：" + ex.Message, true); return false; }
            return true;
        }

        /// <summary>托盘右键菜单。每次打开前按当前状态更新。</summary>
        internal ContextMenuStrip TrayMenu()
        {
            var menu = new PopupMenu();
            var open = menu.Items.Add("打开设置", null, delegate { ShowWindow(); });
            open.Font = Fonts.Get(Fonts.Body, true); // 与双击托盘图标相同
            var launch = menu.Items.Add("启动游戏", null, delegate { LaunchGame(); });
            menu.Items.Add(new ToolStripSeparator());
            var pause = new ToolStripMenuItem("暂停改键", null, delegate { FlipRemap(); });
            var profile = new ToolStripMenuItem("切换方案");
            menu.Items.Add(pause);
            menu.Items.Add(profile);
            menu.Items.Add(new ToolStripSeparator());
            var about = menu.Items.Add("关于 FarSeer 先知", null, delegate { ShowAbout(); });
            menu.Items.Add("退出", null, delegate { Close(); });

            menu.Opening += delegate
            {
                bool free = IsWindowEnabled(Handle); // 正开着别的对话框时，只留下不会冲突的几项
                launch.Enabled = free && !GameRunning();
                about.Enabled = free;
                pause.Text = runtime.Engine.On && !runtime.Engine.Chat ? "暂停改键" : "开启改键";
                pause.ShortcutKeyDisplayString = config.ToggleKey;
                profile.Visible = config.Profiles.Count > 1;
                profile.Enabled = free;
                while (profile.DropDownItems.Count > 0) profile.DropDownItems[0].Dispose();
                foreach (Profile p in config.Profiles)
                {
                    string name = p.Name;
                    profile.DropDownItems.Add(new ToolStripMenuItem(name.Replace("&", "&&"), null, delegate { SwitchFromUi(name); }) { Checked = name == config.ActiveProfile, ShortcutKeyDisplayString = name == config.ActiveProfile ? config.DirectKey : p.DirectKey });
                }
            };
            return menu;
        }

        private void LoadToUi(Config c)
        {
            loading = true;
            nativeBars.Checked = savedBars;
            for (int i = 0; i < 12; i++) { grid[i].Text = c.Grid[i]; smartGrid[i].Checked = c.SmartGrid[i]; }
            for (int i = 0; i < 6; i++) { items[i].Text = c.Items[i]; smartItems[i].Checked = c.SmartItems[i]; }
            nextProfile.Text = c.NextProfileKey; cheat.Text = c.CheatKey;
            direct.Text = c.DirectKey;
            ListProfiles();
            toggle.Text = c.ToggleKey; ally.Text = c.AllyBarKey; enemy.Text = c.EnemyBarKey;
            holdAlly.Checked = c.HoldAllyBar; holdEnemy.Checked = c.HoldEnemyBar;
            blockWin.Checked = c.BlockWin; lockMouse.Checked = c.LockMouse;
            learn.Checked = c.LearnRemap; startPaused.Checked = c.StartPaused; sound.Checked = c.Sound;
            delay.Value = c.ClickDelayMs;
            viewOn.Checked = c.ViewHeightOn; viewHeight.Value = c.ViewHeight; viewWheel.Checked = c.ViewWheel; wideFix.Checked = c.WideFix; revealMap.Checked = c.RevealMap; fixText.Checked = c.FixText;
            windowed.Checked = c.GameWindowed;
            loading = false;
            selectedKey = editing == null ? "" : editing.Box.Text;
            ShowTip(); RefreshKeys();
        }

        private void ListProfiles()
        {
            profiles.Items.Clear();
            foreach (Profile p in config.Profiles) profiles.Items.Add(p.Name);
            profiles.SelectedItem = config.ActiveProfile;
        }

        internal Config FromUi()
        {
            Config c = config.Clone();
            for (int i = 0; i < 12; i++) { c.Grid[i] = grid[i].Text; c.SmartGrid[i] = smartGrid[i].Checked; }
            for (int i = 0; i < 6; i++) { c.Items[i] = items[i].Text; c.SmartItems[i] = smartItems[i].Checked; }
            c.DirectKey = direct.Text; c.NextProfileKey = nextProfile.Text; c.CheatKey = cheat.Text;
            c.ToggleKey = toggle.Text; c.AllyBarKey = ally.Text; c.EnemyBarKey = enemy.Text;
            c.HoldAllyBar = holdAlly.Checked; c.HoldEnemyBar = holdEnemy.Checked;
            c.BlockWin = blockWin.Checked; c.LockMouse = lockMouse.Checked;
            c.LearnRemap = learn.Checked; c.StartPaused = startPaused.Checked; c.Sound = sound.Checked;
            c.ClickDelayMs = delay.Value;
            c.ViewHeightOn = viewOn.Checked; c.ViewHeight = viewHeight.Value; c.ViewWheel = viewWheel.Checked; c.WideFix = wideFix.Checked; c.RevealMap = revealMap.Checked; c.FixText = fixText.Checked;
            c.GameWindowed = windowed.Checked;
            c.StoreActive();
            return c;
        }

        internal bool Dirty { get { return nativeBars.Checked != savedBars || FromUi().ToJson() != config.ToJson(); } }

        private bool SaveFromUi()
        {
            Config c = FromUi();
            var warnings = new List<string>();
            var errors = c.Validate(warnings);
            if (errors.Count > 0)
            {
                ShowPage(0); // 出错的都是键位，翻到那一页
                Dialog.Tell(this, "无法保存", string.Join("\n", errors), true);
                return false;
            }
            if (!Apply(c)) return false;
            try { if (nativeBars.Checked != savedBars) { WriteNativeBars(nativeBars.Checked); savedBars = nativeBars.Checked; } }
            catch (Exception ex) { warnings.Add("游戏自带血条设置写入失败：" + ex.Message); }
            save.MinimumSize = save.Size; // 换成短文字时按钮不缩小
            save.Text = "已保存 ✓";
            savedTimer.Stop(); savedTimer.Start();
            ShowSaved();
            if (warnings.Count > 0)
                Dialog.Tell(this, "FarSeer 先知", "已保存并生效。\n\n提醒：\n" + string.Join("\n", warnings));
            return true;
        }

        // ---------- 视野滚轮与启动游戏 ----------

        private void OnWheel(int notches)
        {
            int from = wheelTimer.Enabled ? wheelHeight : config.ViewHeight;
            wheelHeight = Math.Max(ViewPatch.MinHeight, Math.Min(ViewPatch.MaxHeight, from - notches * 100)); // 向前拉近
            wheelTimer.Stop(); wheelTimer.Start();
        }

        private void ApplyWheel()
        {
            if (!config.ViewHeightOn || !config.ViewWheel) return;
            if (wheelHeight != config.ViewHeight)
            {
                Config c = config.Clone();
                c.ViewHeight = wheelHeight;
                if (!Apply(c)) return;
                viewHeight.Value = wheelHeight;
            }
            view.ApplyNow();
            if (view.TakeHeightChanged()) runtime.NudgeZoom();
        }

        private void ShowGame()
        {
            bool found = System.IO.File.Exists(config.GamePath);
            string version = null, dll = found ? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(config.GamePath), "Game.dll") : null;
            if (dll != null && System.IO.File.Exists(dll)) { version = Report.DllVersion(dll); version = ViewPatch.NameOf(version) ?? version; }
            gameTitle.Text = !found ? "没有找到游戏" : "魔兽争霸3 " + (version ?? "");
            gamePath.Text = found ? config.GamePath : config.GamePath.Length > 0 ? config.GamePath + "（文件不存在）" : "请点右边的“选择游戏目录”，选中 War3.exe";
        }

        private bool ChooseGame()
        {
            using (var d = new OpenFileDialog { Title = "选择游戏目录里的 War3.exe", Filter = "魔兽争霸3|War3.exe;Frozen Throne.exe|程序|*.exe" })
            {
                if (System.IO.File.Exists(config.GamePath)) d.InitialDirectory = System.IO.Path.GetDirectoryName(config.GamePath);
                if (d.ShowDialog(this) != DialogResult.OK) return false;
                Config c = config.Clone();
                c.GamePath = d.FileName;
                if (!Apply(c)) return false;
                ShowGame(); ShowCurrent();
                return true;
            }
        }

        private void LaunchGame()
        {
            if (GameRunning()) { Dialog.Tell(this, "启动游戏", "游戏已经在运行。"); return; }
            if (Dirty && !SaveFromUi()) return; // 勾了没保存就启动，会以为已经生效
            if (!System.IO.File.Exists(config.GamePath) && !ChooseGame()) return;
            try { view.GameStarting(Launcher.Start(config.GamePath, config.GameWindowed)); }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) // 1223：用户在系统提示中选择了“否”
                    Dialog.Tell(this, "启动游戏", "启动失败：" + ex.Message + "\n" + config.GamePath, true);
            }
        }

        /// <summary>游戏在运行时不能再启动，按钮变灰并写明原因。</summary>
        internal void UpdateLaunch()
        {
            bool running = GameRunning();
            launch.Enabled = !running; launch.Text = running ? RunningText : LaunchText;
        }

        private bool FindGame()
        {
            foreach (string n in config.ProcessNames)
            {
                var ps = Process.GetProcessesByName(n);
                foreach (var p in ps) p.Dispose();
                if (ps.Length > 0) return true;
            }
            return false;
        }

        // ---------- 方案 ----------

        /// <summary>离开当前方案或关闭窗口前处理未保存的修改。返回 false 表示用户取消，或者保存没成功。</summary>
        private bool ResolveUnsaved()
        {
            if (!Dirty) return true;
            if (!Visible) ShowWindow(); // 从托盘操作时，先让人看到改了什么
            DialogResult r = AskSave();
            if (r == DialogResult.Yes) return SaveFromUi();
            return r == DialogResult.No;
        }

        private void SwitchFromUi(string name)
        {
            if (name != config.ActiveProfile && ResolveUnsaved())
            {
                string error = UseProfile(name);
                if (error != null) Dialog.Tell(this, "无法切换方案", error, true);
            }
            profiles.SelectedItem = config.ActiveProfile;
        }

        /// <summary>切换并保存。成功返回 null，否则返回原因。</summary>
        private string UseProfile(string name)
        {
            Config c = config.Clone();
            try { c.Use(name); }
            catch (System.IO.InvalidDataException ex) { return ex.Message; }
            var errors = c.Validate(null);
            if (errors.Count > 0) return string.Join("\n", errors);
            if (!Apply(c)) return "设置没有保存，方案没有切换。";
            LoadToUi(c);
            return null;
        }

        /// <summary>游戏里按热键切换方案，name 为 null 表示下一个：第几个方案就响几声。不弹窗，以免打断游戏。</summary>
        internal void SwitchFromGame(string name)
        {
            int i = config.Profiles.FindIndex(p => p.Name == config.ActiveProfile);
            int next = name == null ? (i + 1) % config.Profiles.Count : config.Profiles.FindIndex(p => p.Name == name);
            if (next < 0) return; // 按键之后刚好被删掉或改名
            bool ok = !Dirty && (next == i || UseProfile(config.Profiles[next].Name) == null);
            if (!config.Sound) return;
            Safety.Background(delegate
            {
                if (!ok) { Console.Beep(300, 400); return; }
                for (int n = 0; n <= next; n++) { Console.Beep(1600, 70); System.Threading.Thread.Sleep(70); }
            });
        }

        private void AddProfile(Profile p)
        {
            Config c = config.Clone();
            string name = p.Name;
            for (int n = 2; c.Find(name) != null; n++) name = p.Name + " " + n;
            p.Name = name;
            c.Profiles.Add(p);
            string error = null;
            try { c.Use(name); error = string.Join("\n", c.Validate(null)); }
            catch (System.IO.InvalidDataException ex) { error = ex.Message; }
            if (error.Length > 0) { Dialog.Tell(this, "无法添加方案", error, true); return; }
            if (Apply(c)) LoadToUi(c);
        }

        internal void NewProfile()
        {
            if (!ResolveUnsaved()) return;
            NameAnswer answer = AskName("新建方案", "", true);
            if (answer == null) return;
            Profile p = (answer.CopyKeys ? config : new Config()).Capture(answer.Name);
            p.DirectKey = ""; // 直达键不能两个方案共用
            AddProfile(p);
        }

        /// <summary>改名立即保存，不影响窗口里其他未保存的修改。</summary>
        internal void RenameProfile()
        {
            string old = config.ActiveProfile;
            NameAnswer answer = AskName("方案改名", old, false);
            if (answer == null || answer.Name == old) return;
            Config c = config.Clone();
            if (!c.Rename(old, answer.Name)) { Dialog.Tell(this, "方案改名", "已经有名为“" + answer.Name + "”的方案，请换一个名称。", true); return; }
            if (Apply(c)) { ListProfiles(); RefreshKeys(); }
        }

        private NameAnswer ShowNameDialog(string title, string name, bool offerCopy)
        {
            TextField field; Check copy;
            using (Dialog f = NameDialog(title, name, offerCopy, config.ActiveProfile, out field, out copy))
                return f.Ask(this) == DialogResult.OK ? new NameAnswer { Name = field.Box.Text.Trim(), CopyKeys = copy.Checked } : null;
        }

        internal static Dialog NameDialog(string title, string name, bool offerCopy, string from, out TextField field, out Check copy)
        {
            var f = new Dialog(title);
            TextBox box = (field = new TextField("方案名称", name, "例如：五虎将后传")).Box;
            box.MaxLength = 40;
            copy = new Check("复制“" + from + "”的键位（不勾选则用默认键位）") { Checked = true };
            FlatButton ok = new FlatButton(offerCopy ? "创建" : "改名", Look.Primary) { DialogResult = DialogResult.OK }, cancel = Dialog.CloseButton("取消");
            Control input = Blocks.Stack(Space.Tight, Blocks.Words("方案名称"), field);
            input.MinimumSize = new Size(300, 0);
            f.Fill(offerCopy ? new[] { input, copy } : new[] { input }, new FlatButton[0], cancel, ok);
            f.AcceptButton = ok; f.CancelButton = cancel; f.ActiveControl = box;
            box.TextChanged += delegate { ok.Enabled = box.Text.Trim().Length > 0; };
            ok.Enabled = name.Length > 0;
            return f;
        }

        private DialogResult ShowSaveDialog()
        {
            FlatButton yes = new FlatButton("保存", Look.Primary) { DialogResult = DialogResult.Yes }, no = new FlatButton("不保存") { DialogResult = DialogResult.No }, cancel = Dialog.CloseButton("取消");
            using (Dialog f = Dialog.Message("有未保存的修改", "方案“" + config.ActiveProfile + "”或其他设置有未保存的修改，要保存吗？", false, no, cancel, yes)) { f.CancelButton = cancel; return f.Ask(this); }
        }

        /// <summary>按钮直接写“删除”。默认选中“取消”，以免误按回车。</summary>
        private bool ShowDeleteDialog(string name)
        {
            FlatButton delete = new FlatButton("删除", Look.Danger) { DialogResult = DialogResult.OK }, cancel = Dialog.CloseButton("取消");
            using (Dialog f = Dialog.Message("删除方案", "删除方案“" + name + "”？此操作不能撤销。", false, cancel, delete))
            {
                f.AcceptButton = null; f.CancelButton = cancel; f.ActiveControl = cancel;
                return f.Ask(this) == DialogResult.OK;
            }
        }

        internal void DeleteProfile()
        {
            if (config.Profiles.Count == 1) { Dialog.Tell(this, "删除方案", "至少要保留一个方案。"); return; }
            if (!AskDelete(config.ActiveProfile)) return;
            Config c = config.Clone();
            c.Profiles.RemoveAll(p => p.Name == c.ActiveProfile);
            try { c.Use(c.Profiles[0].Name); }
            catch (System.IO.InvalidDataException ex) { Dialog.Tell(this, "删除方案", ex.Message, true); return; }
            var errors = c.Validate(null);
            if (errors.Count > 0) { Dialog.Tell(this, "删除方案", string.Join("\n", errors), true); return; }
            if (Apply(c)) LoadToUi(c);
        }

        private void ExportProfile()
        {
            if (!ResolveUnsaved()) return;
            using (var d = new SaveFileDialog { Filter = "改键方案|*.json", FileName = string.Join("_", config.ActiveProfile.Split(System.IO.Path.GetInvalidFileNameChars())) + ".json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Config.ExportProfile(config.Find(config.ActiveProfile), d.FileName); }
                catch (Exception ex) { Dialog.Tell(this, "导出方案", "导出失败：" + ex.Message, true); }
            }
        }

        private void ImportProfile()
        {
            if (!ResolveUnsaved()) return;
            using (var d = new OpenFileDialog { Filter = "改键方案|*.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Profile p;
                try { p = Config.ImportProfile(d.FileName); }
                catch (Exception ex) { Dialog.Tell(this, "导入方案", "导入失败：" + ex.Message, true); return; }
                AddProfile(p);
            }
        }

        private void EditResolution()
        {
            Action<Size> remember = s =>
            {
                Config c = config.Clone();
                c.OriginalWidth = s.Width; c.OriginalHeight = s.Height;
                if (!Apply(c)) throw new System.IO.IOException("无法保存原始分辨率，已取消修改");
            };
            using (var f = new ResolutionForm(new Size(config.OriginalWidth, config.OriginalHeight), GameRunning, remember)) f.ShowDialog(this);
            ShowCurrent();
        }

        private void EditFont()
        {
            if (!System.IO.File.Exists(config.GamePath) && !ChooseGame()) return;
            string directory = System.IO.Path.GetDirectoryName(config.GamePath);
            Cursor = Cursors.WaitCursor; // 要逐个检查已安装的字体
            try
            {
                string problem = GameFont.Unsupported(directory);
                if (problem != null) { Dialog.Tell(this, "更换游戏字体", "不能更换字体：" + problem + "。\n" + directory, true); return; }
                using (var f = new FontForm(directory, GameRunning)) { Cursor = Cursors.Default; f.ShowDialog(this); }
                ShowCurrent();
            }
            catch (System.IO.IOException ex) { Dialog.Tell(this, "更换游戏字体", "读取游戏目录失败：" + ex.Message, true); }
            catch (UnauthorizedAccessException ex) { Dialog.Tell(this, "更换游戏字体", "读取游戏目录失败：" + ex.Message, true); }
            finally { Cursor = Cursors.Default; }
        }

        private bool Apply(Config c)
        {
            try { c.Save(configPath); }
            catch (Exception ex)
            {
                Dialog.Tell(this, "无法保存", "设置没有保存：" + ex.Message + "\n\n请检查程序所在的文件夹能否写入。", true);
                return false;
            }
            config = c;
            runtime.Engine.SetConfig(c);
            view.SetConfig(c);
            return true;
        }

        private static bool ReadNativeBars()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(GameplayKey))
                return k != null && Equals(k.GetValue("healthbars"), 1);
        }

        private static void WriteNativeBars(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(GameplayKey))
                k.SetValue("healthbars", on ? 1 : 0, RegistryValueKind.DWord);
        }

        internal void ToggleCalibration()
        {
            calibrationStep = calibrationStep == 0 ? 1 : 0;
            runtime.Engine.Calibrating = calibrationStep != 0;
            calibrate.Text = calibrationStep == 0 ? "校准" : "取消校准";
        }

        private void ShowCalibrationHelp()
        {
            Dialog.Tell(this, "校准格子位置", "切回游戏并选中一个带包裹的英雄，然后依次用鼠标指向下面四格的正中，每指好一格按一次 Insert：\n\n"
                + "1. 技能栏【左上角】那一格\n"
                + "2. 技能栏【右下角】那一格\n"
                + "3. 包裹栏【左上角】那一格\n"
                + "4. 包裹栏【右下角】那一格\n\n"
                + "每次记录都会响一声。第 2 步后技能栏已经保存，不需要校准包裹栏时，可以回到这里点“取消校准”。\n"
                + "位置不合理时会响警告音，请从这一栏的左上角重新开始。\n\n"
                + "完成后开启改键，按 Ctrl+Insert 可让鼠标依次走过 12 个技能格和 6 个包裹格来检查（不会点击）。");
        }

        internal void OnCalibrated(double x, double y)
        {
            if (calibrationStep == 0) return;
            if (calibrationStep == 1 || calibrationStep == 3)
            {
                firstX = x; firstY = y; calibrationStep++;
                System.Media.SystemSounds.Beep.Play();
                return;
            }
            bool bag = calibrationStep == 4;
            Config c = config.Clone();
            if (bag) { c.ItemLeft = firstX; c.ItemTop = firstY; c.ItemRight = x; c.ItemBottom = y; }
            else { c.GridLeft = firstX; c.GridTop = firstY; c.GridRight = x; c.GridBottom = y; }
            // 包裹栏实际约为 0.05 × 0.13；差得太小说明两次指的是同一列或同一行。
            if (c.Validate(null).Count > 0 || bag && (x - firstX < 0.02 || y - firstY < 0.05))
            {
                calibrationStep = bag ? 3 : 1; // 位置不合理，这一栏重来
                System.Media.SystemSounds.Hand.Play();
                return;
            }
            bool ok = Apply(c);
            if (ok) System.Media.SystemSounds.Asterisk.Play();
            if (ok && !bag) calibrationStep = 3;
            else ToggleCalibration();
        }

        private void UpdateStatus()
        {
            // 刚切回游戏时它还不接收滚轮，稳定约 1.5 秒后再让镜头移到设定高度。
            activeTicks = runtime.GameActive ? activeTicks + 1 : 0;
            if (activeTicks >= 6 && !runtime.Engine.Chat && view.TakeHeightChanged()) runtime.NudgeZoom();
            if (launchTicks++ % 4 == 0 && Visible) UpdateLaunch(); // 约每秒查一次
            if (launchTicks % 4 == 0 && mini != null) mini.Reload();
            string title, hint; Color color;
            bool on = runtime.Engine.On;
            if (runtime.NeedsAdmin) { title = "改键无法生效"; hint = "游戏以管理员身份运行，请点“以管理员身份重启”"; color = Ui.Red; mood = Mood.Bad; miniHint = "游戏以管理员身份运行"; }
            else if (calibrationStep > 0) { title = "校准中"; hint = "在游戏里指向" + (calibrationStep < 3 ? "技能栏" : "包裹栏") + (calibrationStep % 2 == 1 ? "左上角" : "右下角") + "的格子，按 Insert"; color = Ui.Amber; mood = Mood.Wait; miniHint = "指向" + (calibrationStep < 3 ? "技能栏" : "包裹栏") + (calibrationStep % 2 == 1 ? "左上角" : "右下角") + "，按 Insert"; }
            else if (!on) { title = "改键已暂停"; hint = "进图后按 " + config.ToggleKey + " 开启"; color = Ui.Off; mood = Mood.Off; miniHint = hint; }
            else if (runtime.Engine.Chat) { title = "聊天中，已暂停"; hint = "误判时按 " + config.ToggleKey + " 恢复"; color = Ui.Amber; mood = Mood.Wait; miniHint = hint; }
            else { title = "改键已开启"; hint = "方案：" + config.ActiveProfile; color = Ui.Green; mood = Mood.On; miniHint = "按 " + config.ToggleKey + " 暂停"; }

            admin.Visible = runtime.NeedsAdmin || view.NeedsAdmin;
            viewStatus.Text = "● " + view.Status;
            viewStatus.ForeColor = view.NeedsAdmin ? Ui.Red : tipLine.ForeColor;
            if (Visible && WindowState == FormWindowState.Normal) ShowSaved();
            string text = title + "：" + hint;
            if (stateText == text) return;
            stateText = text; stateTitle.Text = title; stateHint.Text = hint; stateDot.ForeColor = color;
            flip.Text = (on && !runtime.Engine.Chat ? "暂停" : "开启") + "（" + config.ToggleKey + "）";
            stateColor = color;
            stateCard.BackColor = Ui.HighContrast ? Ui.Panel : Ui.Mix(Ui.Panel, color, 0.18F);
            // 下一步该点的按钮用主色：需要管理员时是重启，改键没开时是开启。
            admin.Look = runtime.NeedsAdmin ? Look.Primary : Look.Plain;
            flip.Look = !runtime.NeedsAdmin && calibrationStep == 0 && (!on || runtime.Engine.Chat) ? Look.Primary : Look.Plain;
            tray.Icon = StateIcon(color);
            tray.Text = text.Length > 60 ? text.Substring(0, 60) : text;
            if (mini != null) mini.Reload();
        }
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr h);

        private bool ChangeIcon(string name)
        {
            Config c = config.Clone();
            c.Icon = name;
            if (!Apply(c)) return false;
            RefreshIcon(); ShowLooks();
            return true;
        }

        /// <summary>按设置更换窗口和托盘图标。</summary>
        private void RefreshIcon()
        {
            Icon oldWindow = windowIcon;
            var oldTray = new List<Icon>(icons.Values);
            icons.Clear();
            Icon = windowIcon = AppIcon.Load(config.Icon);
            tray.Icon = StateIcon(stateColor);
            Image oldLogo = logo.Image;
            logo.Image = AppIcon.Draw(config.Icon, Ui.S(32));
            if (oldLogo != null) oldLogo.Dispose();
            if (keyboard != null) keyboard.Icon = Icon;
            if (oldWindow != null) oldWindow.Dispose();
            foreach (Icon i in oldTray) i.Dispose();
        }

        /// <summary>托盘图标：当前图标，右下角的圆点表示改键状态。</summary>
        private Icon StateIcon(Color color)
        {
            Icon icon;
            if (icons.TryGetValue(color, out icon)) return icon;
            int n = SystemInformation.SmallIconSize.Width;
            using (var bmp = AppIcon.Draw(config.Icon, n))
            {
                using (var gr = Graphics.FromImage(bmp))
                using (var b = new SolidBrush(color))
                {
                    gr.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    float d = n * 0.5f, edge = n / 16f;
                    gr.FillEllipse(Brushes.White, n - d, n - d, d, d);
                    gr.FillEllipse(b, n - d + edge, n - d + edge, d - 2 * edge, d - 2 * edge);
                }
                IntPtr h = bmp.GetHicon();
                using (var tmp = Icon.FromHandle(h)) icon = (Icon)tmp.Clone();
                DestroyIcon(h);
            }
            icons[color] = icon;
            return icon;
        }

        private void RestartAsAdmin()
        {
            if (!ResolveUnsaved()) return; // 先问，否则新旧两个实例会同时开着
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--wait " + Process.GetCurrentProcess().Id)
                { Verb = "runas", UseShellExecute = true });
                closing = true;
                Close();
            }
            catch (System.ComponentModel.Win32Exception) { } // 用户在系统提示中选择了“否”
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (page == ViewPage) ShowCurrent(); } // 可能刚在游戏里改过分辨率

        private void ShowWindow() { Show(); WindowState = FormWindowState.Normal; UpdatePreview(); Activate(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) Hide();
        }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdatePreview(); }

        /// <summary>内容比屏幕高时固定窗口大小并出现滚动条，否则窗口大小跟随内容。</summary>
        internal void FitTo(Rectangle area)
        {
            if (WindowState != FormWindowState.Normal) return;
            Size want = SizeFromClientSize(root.Size);
            bool tall = want.Height > area.Height;
            if (!tall && AutoSize) return;
            AutoSize = !tall; AutoScroll = tall;
            if (tall) Size = new Size(Math.Min(want.Width + SystemInformation.VerticalScrollBarWidth, area.Width), area.Height);
            Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)), Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            SizePages();
            FitTo(Screen.FromControl(this).WorkingArea);
            root.SizeChanged += delegate { FitTo(Screen.FromControl(this).WorkingArea); };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closing && e.CloseReason == CloseReason.UserClosing && Dirty) // 关机时不问，以免挡住关机
            {
                if (!ResolveUnsaved()) e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop(); wheelTimer.Stop(); savedTimer.Stop();
            MiniForm last = mini; mini = null; // 先清空，这样不会记成“取消固定”
            if (last != null) last.Close();
            tray.Visible = false;
            tray.Dispose(); moreMenu.Dispose();
            base.OnFormClosed(e);
        }
    }
}

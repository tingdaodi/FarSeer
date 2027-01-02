using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FarSeer
{
    /// <summary>点一下再按键即可录入的输入框；Backspace 清除。</summary>
    internal sealed class KeyBox : TextBox
    {
        public KeyBox()
        {
            ReadOnly = true; BackColor = SystemColors.Window; TextAlign = HorizontalAlignment.Center;
            ShortcutsEnabled = false; Dock = DockStyle.Fill;
        }

        protected override void OnEnter(EventArgs e) { base.OnEnter(e); BackColor = Color.LightYellow; }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); BackColor = SystemColors.Window; }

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

    internal sealed class MainForm : Form
    {
        private const string SaveText = "保存并应用";
        private const string GameplayKey = @"Software\Blizzard Entertainment\Warcraft III\Gameplay";

        private readonly Runtime runtime;
        private readonly GameView view;
        private readonly string configPath;
        private Config config;

        private readonly KeyBox[] grid = new KeyBox[12], items = new KeyBox[6];
        private readonly KeyBox toggle = new KeyBox(), ally = new KeyBox(), enemy = new KeyBox(), nextProfile = new KeyBox(), cheat = new KeyBox(), direct = new KeyBox(); // direct：直达当前方案
        private readonly CheckBox[] smartGrid = new CheckBox[12], smartItems = new CheckBox[6];
        private readonly ComboBox profiles = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Anchor = AnchorStyles.Left };
        private readonly CheckBox holdAlly = Check("自动按住友军血条键 [");
        private readonly CheckBox holdEnemy = Check("自动按住敌军血条键 ]");
        private readonly CheckBox nativeBars = Check("游戏自带的常显血条（重启游戏生效）");
        private readonly CheckBox blockWin = Check("游戏中屏蔽 Win 键");
        private readonly CheckBox lockMouse = Check("鼠标锁定在游戏画面内");
        private readonly CheckBox learn = Check("按学习技能后，下排键改点上排");
        private readonly CheckBox startPaused = Check("新开游戏时先暂停改键（推荐）");
        private readonly CheckBox sound = Check("切换时播放提示音");
        private readonly CheckBox revealMap = Check("开全图（单人，进新地图时自动生效）");
        private readonly CheckBox fixText = Check("修复文字重叠和错字（推荐，4K 下更需要）");
        private readonly CheckBox viewOn = Check("视野高度（游戏默认 1650）");
        private readonly NumericUpDown viewHeight = new NumericUpDown { Minimum = ViewPatch.MinHeight, Maximum = ViewPatch.MaxHeight, Increment = 50, Width = 80 };
        private readonly CheckBox viewWheel = Check("游戏里用 Ctrl+滚轮调节");
        private readonly CheckBox wideFix = Check("宽屏修正");
        private readonly Label viewStatus = new Label { AutoSize = true, MaximumSize = new Size(860, 0), Margin = new Padding(3, 8, 3, 3) };
        private int activeTicks; // 游戏连续处于前台的时间，单位为 timer 的间隔
        private readonly NumericUpDown delay = new NumericUpDown { Minimum = 5, Maximum = 100, Width = 80 };
        private readonly Label status = new Label { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8) };
        private readonly Button admin = MakeButton("以管理员身份重启");
        private readonly Button calibrate = MakeButton("校准格子位置"), save = MakeButton(SaveText);
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly Timer timer = new Timer { Interval = 250 };
        private readonly Timer wheelTimer = new Timer { Interval = 120 }; // 连续滚动时合并成一次写入
        private int wheelHeight;
        private readonly TextBox gamePath = new TextBox { ReadOnly = true, Width = 600, Anchor = AnchorStyles.Left };
        private readonly CheckBox windowed = Check("窗口模式");
        private readonly Dictionary<Color, Icon> icons = new Dictionary<Color, Icon>(); // 当前图标在各状态下的托盘图标
        private Color stateColor = Color.Gray;
        private Icon windowIcon;
        private readonly Timer savedTimer = new Timer { Interval = 2000 }; // 保存成功后按钮上的提示显示多久
        private readonly TabControl tabs = new TabControl { Padding = new Point(14, 5) };
        private bool sizing;
        private TableLayoutPanel root;
        private double firstX, firstY;
        private int calibrationStep; // 0 没在校准；1、2 是技能栏的左上、右下格；3、4 是包裹栏的
        private bool savedBars;      // “游戏自带的常显血条”上次读到或写入的值，它存在注册表，不在 config 里
        private bool closing;        // 已经问过要不要保存

        /// <summary>有未保存的修改时询问是否保存。测试时替换，以免弹窗。</summary>
        internal Func<DialogResult> AskSave;
        /// <summary>询问方案名称：标题、原来的名称、是否让用户选择复制键位。取消时返回 null。测试时替换。</summary>
        internal Func<string, string, bool, NameAnswer> AskName;
        internal sealed class NameAnswer { public string Name; public bool CopyKeys; }

        public MainForm(Runtime runtime, GameView view, Config config, string configPath)
        {
            this.runtime = runtime; this.view = view; this.config = config; this.configPath = configPath;
            Text = "FarSeer 先知 " + AppInfo.Version + " - 魔兽争霸3 单机改键与画面助手";
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            StartPosition = FormStartPosition.CenterScreen;

            if (string.IsNullOrEmpty(config.GamePath)) config.GamePath = Launcher.Detect();
            AskSave = () => MessageBox.Show(this, "有未保存的修改，要保存吗？", "FarSeer 先知", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            AskName = ShowNameDialog;
            BuildLayout();
            ShowGame();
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

        private static CheckBox Check(string text) { return new CheckBox { Text = text, AutoSize = true }; }
        private static Button MakeButton(string text, Action click = null)
        {
            var b = new Button { Text = text, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
            if (click != null) b.Click += delegate { click(); };
            return b;
        }

        private void BuildLayout()
        {
            var tip = new ToolTip();
            root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(10) };
            root.Controls.Add(status);

            var launch = MakeButton("启动游戏", LaunchGame);
            windowed.Click += delegate { Config c = config.Clone(); c.GameWindowed = windowed.Checked; Apply(c); };
            root.Controls.Add(Row(launch, gamePath, MakeButton("选择游戏目录", () => ChooseGame()), windowed));

            AddPage("键位", ProfileBar(tip), KeyGroups(tip), HotkeyGroup(tip));
            AddPage("画面", MemoryGroup(tip), NextLaunchGroup());
            AddPage("功能", OptionGroups());
            AddPage("工具", ToolGroup());
            root.Controls.Add(tabs);

            var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
            save.Click += delegate { SaveFromUi(); };
            admin.Click += delegate { RestartAsAdmin(); };
            admin.Visible = false;
            buttons.Controls.AddRange(new Control[] { admin, save });
            root.Controls.Add(buttons);
            Controls.Add(root);

            tray.ContextMenuStrip = TrayMenu();
            tray.DoubleClick += delegate { ShowWindow(); };
            tray.Visible = true;
        }

        // ---------- 各页内容 ----------

        private void AddPage(string title, params Control[] groups)
        {
            var content = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Location = new Point(6, 6), Margin = new Padding(0) };
            foreach (Control g in groups) content.Controls.Add(g);
            content.SizeChanged += delegate { SizeTabs(); };
            var page = new TabPage(title) { UseVisualStyleBackColor = true };
            page.Controls.Add(content);
            tabs.TabPages.Add(page);
        }

        /// <summary>页签控件不会自己适应内容：取各页里最大的一页，换页时窗口大小不变。</summary>
        private void SizeTabs()
        {
            if (!tabs.IsHandleCreated || sizing) return;
            sizing = true;
            try
            {
                Size need = Size.Empty;
                foreach (TabPage page in tabs.TabPages)
                {
                    Size s = page.Controls[0].GetPreferredSize(Size.Empty);
                    need = new Size(Math.Max(need.Width, s.Width), Math.Max(need.Height, s.Height));
                }
                int edge = 2 * tabs.TabPages[0].Controls[0].Left;
                tabs.Size = new Size(need.Width + edge, need.Height + edge) + (tabs.Size - tabs.DisplayRectangle.Size);
                foreach (TabPage page in tabs.TabPages) page.Controls[0].MinimumSize = new Size(need.Width, 0); // 各页的分组一样宽
            }
            finally { sizing = false; }
        }

        private Control ProfileBar(ToolTip tip)
        {
            profiles.SelectionChangeCommitted += delegate { SwitchFromUi((string)profiles.SelectedItem); };
            Button defaults = MakeButton("恢复默认键位", RestoreDefaultKeys);
            tip.SetToolTip(defaults, "只恢复技能栏、包裹栏和热键的按键，其他设置不变。\n点“保存并应用”后才生效。");
            return Row(new Label { Text = "方案（每张地图一套）", AutoSize = true }, profiles, MakeButton("新建", NewProfile), MakeButton("改名", RenameProfile),
                MakeButton("删除", DeleteProfile), MakeButton("导入", ImportProfile), MakeButton("导出", ExportProfile), defaults);
        }

        private void RestoreDefaultKeys()
        {
            var d = new Config(); // 只取键位，其他设置保持界面上现在的样子
            for (int i = 0; i < 12; i++) grid[i].Text = d.Grid[i];
            for (int i = 0; i < 6; i++) items[i].Text = d.Items[i];
            toggle.Text = d.ToggleKey; ally.Text = d.AllyBarKey; enemy.Text = d.EnemyBarKey;
            nextProfile.Text = d.NextProfileKey; cheat.Text = d.CheatKey;
        }

        private Control KeyGroups(ToolTip tip)
        {
            for (int i = 0; i < 18; i++)
            {
                var c = Check("智能");
                c.Margin = new Padding(0);
                tip.SetToolTip(c, "智能施法：触发后自动在鼠标位置点左键。\n只给需要选目标的技能或物品开启；按住 Ctrl 再按可临时普通施法。");
                if (i < 12) smartGrid[i] = c; else smartItems[i - 12] = c;
            }
            var g = Cells(4, 3, 160); // “学习技能”后面还要放下“智能”
            for (int i = 0; i < 12; i++) { grid[i] = new KeyBox(); g.Controls.Add(Cell(Config.GridNames[i], grid[i], smartGrid[i]), i % 4, i / 4); }
            var it = Cells(2, 3, 152);
            for (int i = 0; i < 6; i++) { items[i] = new KeyBox(); it.Controls.Add(Cell("第 " + (i + 1) + " 格", items[i], smartItems[i]), i % 2, i / 2); }

            var both = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0) };
            both.Controls.Add(Group("技能栏（点一格再按键，Backspace 清除）", g), 0, 0);
            both.Controls.Add(Group("包裹栏", it), 1, 0);
            return both;
        }

        private Control HotkeyGroup(ToolTip tip)
        {
            var keys = Cells(6, 1, 152);
            keys.Controls.Add(Cell("总开关", toggle));
            keys.Controls.Add(Cell("友军血条", ally));
            keys.Controls.Add(Cell("敌军血条", enemy));
            keys.Controls.Add(Cell("全图秘籍(单人)", cheat));
            keys.Controls.Add(Cell("下一个方案", nextProfile));
            keys.Controls.Add(Cell("直达本方案", direct));
            tip.SetToolTip(direct, "在游戏里按这个键，直接切到现在选中的这个方案。\n每个方案各设一个；留空表示不用。");
            return Group("热键", keys);
        }

        private Control MemoryGroup(ToolTip tip)
        {
            tip.SetToolTip(fixText, "文字看多了以后，会叠在一起或变成别的字，这是游戏自身的错误：字库缓存太小。\n必须用“启动游戏”进入才完整生效。\n会修改运行中的游戏内存，其中扩大字库的部分到退出游戏为止，不随本工具关闭还原。");
            tip.SetToolTip(revealMap, "勾选并保存后，用“启动游戏”进入，每张新地图开局就是全图，不用输入秘籍。\n正在玩的这一局不会变，可以按全图秘籍热键；读取旧存档时以存档为准。\n只用于单人：联机时会和其他玩家不同步而掉线。");
            tip.SetToolTip(viewOn, "用“启动游戏”进入后自动生效，不受右边的滚轮开关影响。\n在这里改数字并保存后，回到游戏一两秒镜头会自动移过去。\n地图自己设定镜头时以地图为准。");
            tip.SetToolTip(viewWheel, "勾选后，在游戏里按住 Ctrl 滚动滚轮可直接调节：向前拉近，向后拉远，每格 100。\n不勾选时，按住 Ctrl 滚动滚轮不起作用，防止误触。");
            tip.SetToolTip(wideFix, "人物不再被横向拉宽。\n只修正战场和模型；底部操作面板仍按原样拉伸。");
            viewOn.CheckedChanged += delegate { viewWheel.Enabled = viewOn.Checked; };
            viewWheel.Enabled = false;
            return Group("游戏内生效（会修改运行中的游戏内存；关闭本工具时还原）", Column(Row(viewOn, viewHeight, viewWheel), wideFix, revealMap, fixText, viewStatus));
        }

        private Control NextLaunchGroup()
        {
            return Group("下次启动游戏生效（需要先退出游戏）", Tools(
                MakeButton("分辨率", EditResolution), "选择游戏的分辨率，可以还原成修改前的值。",
                MakeButton("更换字体", EditFont), "把游戏里的中文换成电脑上已安装的字体，可以一键恢复。"));
        }

        private Control[] OptionGroups()
        {
            return new[]
            {
                Group("改键", Column(startPaused, learn, sound, Row(new Label { Text = "点击延迟（毫秒）：点不准或智能施法没反应时调大", AutoSize = true }, delay))),
                Group("血条", Column(nativeBars, holdAlly, holdEnemy)),
                Group("键盘和鼠标", Column(blockWin, lockMouse))
            };
        }

        private Control ToolGroup()
        {
            calibrate.Click += delegate { ToggleCalibration(); if (calibrationStep == 1) ShowCalibrationHelp(); };
            return Group("工具", Tools(
                MakeButton("一键自检", ShowSelfCheck), "功能没生效时先点这里：逐项检查，并说明该怎么办。",
                calibrate, "按键点错格子时，在游戏里重新记录技能栏和包裹栏的位置。",
                MakeButton("复制诊断信息", () => CopyReport("")), "反馈问题时附上。不含聊天、其他按键和文件路径。",
                MakeButton("更换图标", () => { using (var f = new IconForm(config.Icon, ChangeIcon)) f.ShowDialog(this); }), "窗口、任务栏和托盘的图标，共 5 款。",
                MakeButton("关于", ShowAbout), "版本号、使用说明和反馈地址。"));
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
        private void CopyReport(string first)
        {
            string text = (first.Length > 0 ? first + "\r\n" : "") + Report.Build(config, view.Status, runtime.NeedsAdmin, runtime.Diagnostics());
            Form owner = ActiveForm ?? this; // 可能是从自检窗口点的
            try { Clipboard.SetText(text); }
            catch (ExternalException ex) { MessageBox.Show(owner, "复制失败，请再试一次：" + ex.Message, "FarSeer 先知"); return; }
            MessageBox.Show(owner, "已复制，可以直接粘贴。\n内容是工具、系统和游戏的版本，功能开关，以及最近改键动作的执行结果。\n不包含聊天、其他按键和文件路径。", "FarSeer 先知");
        }
        /// <summary>托盘右键菜单。每次打开前按当前状态更新。</summary>
        internal ContextMenuStrip TrayMenu()
        {
            var menu = new ContextMenuStrip();
            var open = menu.Items.Add("打开设置", null, delegate { ShowWindow(); });
            open.Font = new Font(open.Font, FontStyle.Bold); // 与双击托盘图标相同
            var launch = menu.Items.Add("启动游戏", null, delegate { LaunchGame(); });
            menu.Items.Add(new ToolStripSeparator());
            var pause = new ToolStripMenuItem("暂停改键", null, delegate { runtime.Engine.ToggleBypassed(runtime.Engine.ToggleVk, false); UpdateStatus(); });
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

        private static Control Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
            foreach (Control c in controls) { c.Anchor = AnchorStyles.Left; row.Controls.Add(c); }
            return row;
        }

        private static TableLayoutPanel Cells(int cols, int rows, int width)
        {
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = cols, RowCount = rows };
            for (int i = 0; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            return t;
        }

        private static Control Column(params Control[] controls)
        {
            var column = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            column.Controls.AddRange(controls);
            return column;
        }

        /// <summary>每行一个按钮和一句说明，依次传入。</summary>
        private static Control Tools(params object[] buttonsAndHints)
        {
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
            for (int i = 0; i < buttonsAndHints.Length; i += 2)
            {
                var b = (Button)buttonsAndHints[i];
                b.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                t.Controls.Add(b, 0, i / 2);
                t.Controls.Add(new Label { Text = (string)buttonsAndHints[i + 1], AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText, Margin = new Padding(8, 0, 3, 0) }, 1, i / 2);
            }
            return t;
        }

        private static Control Cell(string label, Control input, CheckBox smart = null)
        {
            var t = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            head.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 1, 4, 0) });
            if (smart != null) head.Controls.Add(smart);
            t.Controls.Add(head, 0, 0);
            t.Controls.Add(input, 0, 1);
            return t;
        }

        private static GroupBox Group(string title, Control content)
        {
            var g = new GroupBox { Text = title, AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(8) };
            content.Dock = DockStyle.Fill;
            g.Controls.Add(content);
            return g;
        }

        private void LoadToUi(Config c)
        {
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
            c.ClickDelayMs = (int)delay.Value;
            c.ViewHeightOn = viewOn.Checked; c.ViewHeight = (int)viewHeight.Value; c.ViewWheel = viewWheel.Checked; c.WideFix = wideFix.Checked; c.RevealMap = revealMap.Checked; c.FixText = fixText.Checked;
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
                tabs.SelectedIndex = 0; // 出错的都是键位，翻到那一页
                MessageBox.Show(this, string.Join("\n", errors), "无法保存", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!Apply(c)) return false;
            try { if (nativeBars.Checked != savedBars) { WriteNativeBars(nativeBars.Checked); savedBars = nativeBars.Checked; } }
            catch (Exception ex) { warnings.Add("游戏自带血条设置写入失败：" + ex.Message); }
            save.MinimumSize = save.Size; // 换成短文字时按钮不缩小
            save.Text = "已保存 ✓";
            savedTimer.Stop(); savedTimer.Start();
            if (warnings.Count > 0)
                MessageBox.Show(this, "已保存并生效。\n\n提醒：\n" + string.Join("\n", warnings), "FarSeer 先知", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            gamePath.Text = config.GamePath.Length > 0 ? config.GamePath : "（未找到，请选择 War3.exe）";
            windowed.Checked = config.GameWindowed;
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
                ShowGame();
                return true;
            }
        }

        private void LaunchGame()
        {
            if (GameRunning()) { MessageBox.Show(this, "游戏已经在运行。", "启动游戏"); return; }
            if (Dirty && !SaveFromUi()) return; // 勾了没保存就启动，会以为已经生效
            if (!System.IO.File.Exists(config.GamePath) && !ChooseGame()) return;
            try { view.GameStarting(Launcher.Start(config.GamePath, config.GameWindowed)); }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) // 1223：用户在系统提示中选择了“否”
                    MessageBox.Show(this, "启动失败：" + ex.Message + "\n" + config.GamePath, "启动游戏", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private bool GameRunning()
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
            DialogResult r = AskSave();
            if (r == DialogResult.Yes) return SaveFromUi();
            return r == DialogResult.No;
        }

        private void SwitchFromUi(string name)
        {
            if (name != config.ActiveProfile && ResolveUnsaved())
            {
                string error = UseProfile(name);
                if (error != null) MessageBox.Show(this, error, "无法切换方案", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            if (!Apply(c)) return "配置写入失败";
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
            if (error.Length > 0) { MessageBox.Show(this, error, "无法添加方案", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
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
            if (!c.Rename(old, answer.Name)) { MessageBox.Show(this, "已经有名为“" + answer.Name + "”的方案，请换一个名称。", "方案改名", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (Apply(c)) ListProfiles();
        }

        private NameAnswer ShowNameDialog(string title, string name, bool offerCopy)
        {
            using (var f = new Form { Text = title, Font = Font, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink })
            {
                var box = new TextBox { Width = 260, MaxLength = 40, Text = name };
                var copy = new CheckBox { Text = "复制“" + config.ActiveProfile + "”的键位（不勾选则用默认键位）", AutoSize = true, Checked = true, Visible = offerCopy };
                var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
                var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12) };
                p.Controls.AddRange(new Control[] { new Label { Text = "方案名称（例如：五虎将后传）", AutoSize = true }, box, copy, Row(ok, cancel) });
                f.Controls.Add(p); f.AcceptButton = ok; f.CancelButton = cancel;
                box.TextChanged += delegate { ok.Enabled = box.Text.Trim().Length > 0; };
                ok.Enabled = name.Length > 0;
                return f.ShowDialog(this) == DialogResult.OK ? new NameAnswer { Name = box.Text.Trim(), CopyKeys = copy.Checked } : null;
            }
        }
        private void DeleteProfile()
        {
            if (config.Profiles.Count == 1) { MessageBox.Show(this, "至少要保留一个方案。", "删除方案"); return; }
            if (MessageBox.Show(this, "删除方案“" + config.ActiveProfile + "”？此操作不能撤销。", "删除方案", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            Config c = config.Clone();
            c.Profiles.RemoveAll(p => p.Name == c.ActiveProfile);
            try { c.Use(c.Profiles[0].Name); }
            catch (System.IO.InvalidDataException ex) { MessageBox.Show(this, ex.Message, "删除方案"); return; }
            var errors = c.Validate(null);
            if (errors.Count > 0) { MessageBox.Show(this, string.Join("\n", errors), "删除方案"); return; }
            if (Apply(c)) LoadToUi(c);
        }

        private void ExportProfile()
        {
            if (!ResolveUnsaved()) return;
            using (var d = new SaveFileDialog { Filter = "改键方案|*.json", FileName = string.Join("_", config.ActiveProfile.Split(System.IO.Path.GetInvalidFileNameChars())) + ".json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Config.ExportProfile(config.Find(config.ActiveProfile), d.FileName); }
                catch (Exception ex) { MessageBox.Show(this, "导出失败：" + ex.Message, "导出方案"); }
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
                catch (Exception ex) { MessageBox.Show(this, "导入失败：" + ex.Message, "导入方案"); return; }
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
        }

        private void EditFont()
        {
            if (!System.IO.File.Exists(config.GamePath) && !ChooseGame()) return;
            string directory = System.IO.Path.GetDirectoryName(config.GamePath);
            Cursor = Cursors.WaitCursor; // 要逐个检查已安装的字体
            try
            {
                string problem = GameFont.Unsupported(directory);
                if (problem != null) { MessageBox.Show(this, "不能更换字体：" + problem + "。\n" + directory, "更换游戏字体"); return; }
                using (var f = new FontForm(directory, GameRunning)) { Cursor = Cursors.Default; f.ShowDialog(this); }
            }
            catch (System.IO.IOException ex) { MessageBox.Show(this, "读取游戏目录失败：" + ex.Message, "更换游戏字体"); }
            catch (UnauthorizedAccessException ex) { MessageBox.Show(this, "读取游戏目录失败：" + ex.Message, "更换游戏字体"); }
            finally { Cursor = Cursors.Default; }
        }

        private bool Apply(Config c)
        {
            try { c.Save(configPath); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "配置写入失败：" + ex.Message, "无法保存", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
            calibrate.Text = calibrationStep == 0 ? "校准格子位置" : "取消校准";
        }

        private void ShowCalibrationHelp()
        {
            MessageBox.Show(this, "切回游戏并选中一个带包裹的英雄，然后依次用鼠标指向下面四格的正中，每指好一格按一次 Insert：\n\n"
                + "1. 技能栏【左上角】那一格\n"
                + "2. 技能栏【右下角】那一格\n"
                + "3. 包裹栏【左上角】那一格\n"
                + "4. 包裹栏【右下角】那一格\n\n"
                + "每次记录都会响一声。第 2 步后技能栏已经保存，不需要校准包裹栏时，可以回到这里点“取消校准”。\n"
                + "位置不合理时会响警告音，请从这一栏的左上角重新开始。\n\n"
                + "完成后开启改键，按 Ctrl+Insert 可让鼠标依次走过 12 个技能格和 6 个包裹格来检查（不会点击）。",
                "校准格子位置");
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
            string text; Color color;
            bool on = runtime.Engine.On;
            if (runtime.NeedsAdmin) { text = "游戏以管理员身份运行，改键无法生效，请点“以管理员身份重启”"; color = Color.Firebrick; }
            else if (calibrationStep > 0) { text = "校准中：请在游戏里指向" + (calibrationStep < 3 ? "技能栏" : "包裹栏") + (calibrationStep % 2 == 1 ? "左上角" : "右下角") + "格子按 Insert"; color = Color.DarkOrange; }
            else if (!on) { text = "改键已暂停，进入游戏地图后按 " + config.ToggleKey + " 开启"; color = Color.Gray; }
            else if (runtime.Engine.Chat) { text = "聊天中，改键暂停（误判时按 " + config.ToggleKey + " 恢复）"; color = Color.DarkOrange; }
            else { text = "改键已开启（" + config.ActiveProfile + "），按 " + config.ToggleKey + " 暂停"; color = Color.ForestGreen; }

            admin.Visible = runtime.NeedsAdmin || view.NeedsAdmin;
            viewStatus.Text = view.Status;
            viewStatus.ForeColor = view.NeedsAdmin ? Color.Firebrick : Color.Gray;
            if (status.Text == text) return;
            status.Text = text; status.ForeColor = color;
            stateColor = color;
            tray.Icon = StateIcon(color);
            tray.Text = text.Length > 60 ? text.Substring(0, 60) : text;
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
            RefreshIcon();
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

        private void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) Hide();
        }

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
            SizeTabs();
            FitTo(Screen.FromControl(this).WorkingArea);
            root.SizeChanged += delegate { FitTo(Screen.FromControl(this).WorkingArea); };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closing && e.CloseReason == CloseReason.UserClosing && Dirty) // 关机时不问，以免挡住关机
            {
                if (!Visible) ShowWindow(); // 从托盘退出时，先让人看到改了什么
                if (!ResolveUnsaved()) e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop(); wheelTimer.Stop(); savedTimer.Stop();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }
    }
}

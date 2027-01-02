using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>设置窗口：未保存提示、恢复默认键位、校准、小屏幕和诊断信息。窗口放在屏幕外，不写游戏的注册表项。</summary>
    internal static class FormTests
    {
        public static void Run(Action<object, object, string> eq)
        {
            Exception failure = null;
            var t = new Thread(() => { try { Saving(eq); ManageProfiles(eq); Pages(eq); Preview(eq); Panel(eq); Check(eq); Dialogs(eq); Inputs(eq); Colors(eq); Calibration(eq); Fit(eq); Diagnostics(eq); } catch (Exception ex) { failure = ex; } });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
            eq(null, failure == null ? null : failure.ToString(), "settings form works");
        }

        private static Config Sample()
        {
            var c = new Config { Version = 3, Sound = false, BlockWin = false, ClickDelayMs = 50, ToggleKey = "F9", GamePath = @"C:\none\War3.exe" };
            c.Grid[0] = "P"; c.SmartGrid[8] = true;
            c.Normalize();
            return c;
        }

        private static void With(Action<MainForm, Runtime, string> body)
        {
            string path = Path.Combine(Path.GetTempPath(), "FarSeer.form." + Guid.NewGuid().ToString("N") + ".json");
            Config c = Sample();
            try
            {
                using (var runtime = new Runtime(c))
                using (var view = new GameView(c, () => IntPtr.Zero))
                using (var form = new MainForm(runtime, view, c, path) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false })
                {
                    form.AskSave = () => { throw new InvalidOperationException("unexpected save prompt"); };
                    form.Show();
                    body(form, runtime, path);
                }
            }
            finally { File.Delete(path); }
        }

        private static Config Saved(string path) { string problem; return Config.Load(path, out problem); }
        private static T Find<T>(Control c, string text) where T : Control { return All(c).OfType<T>().Single(x => x.Text.StartsWith(text)); }
        private static System.Collections.Generic.IEnumerable<Control> All(Control c) { return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x))); }

        private static void Saving(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                eq(false, form.Dirty, "clean after opening");
                eq("Plain,1", Find<FlatButton>(form, "保存并应用").Look + "," + All(form).OfType<Label>().Count(l => l.Text == "已全部保存"), "save button quiet when clean");
                FlatButton flip = All(form).OfType<FlatButton>().Single(b => b.Text.StartsWith("开启（") || b.Text.StartsWith("暂停（"));
                for (int i = 0; i < 2; i++)
                {
                    flip.PerformClick();
                    eq(runtime.Engine.On ? "暂停,Plain" : "开启,Primary", flip.Text.Substring(0, 2) + "," + flip.Look, "turning on is the main action only while paused");
                }
                var bars = Find<CheckBox>(form, "游戏自带的常显血条");
                bars.Checked = !bars.Checked; eq(true, form.Dirty, "native bars count as unsaved");
                bars.Checked = !bars.Checked; eq(false, form.Dirty, "native bars back to saved");

                Find<Button>(form, "恢复默认键位").PerformClick();
                eq(true, All(form).OfType<KeyBox>().Any(k => k.Text == "M") && All(form).OfType<KeyBox>().Any(k => k.Text == "Home"), "default keys restored");
                eq(false, Find<CheckBox>(form, "游戏中屏蔽 Win 键").Checked || Find<CheckBox>(form, "切换时播放提示音").Checked, "options kept by default keys");
                eq(true, All(form).OfType<NumberBox>().Any(n => n.Value == 50), "delay kept by default keys");
                eq(1, All(form).OfType<CheckBox>().Count(b => b.Text == "智能" && b.Checked), "smart cast kept by default keys");
                eq("Primary,1", Find<FlatButton>(form, "保存并应用").Look + "," + All(form).OfType<Label>().Count(l => l.Text == "● 有未保存的修改"), "unsaved edits stand out");

                int asked = 0;
                form.AskSave = () => { asked++; return DialogResult.Cancel; };
                form.Close();
                eq("1,False,False", asked + "," + form.IsDisposed + "," + File.Exists(path), "cancel keeps window open");

                Find<Button>(form, "保存并应用").PerformClick();
                eq(false, form.Dirty, "saved"); eq("Home", runtime.Engine.Config.ToggleKey, "saved keys applied");
                eq(1, All(form).OfType<Button>().Count(b => b.Text.StartsWith("已保存")), "saved shown on button");
                form.Close();
                eq("1,True", asked + "," + form.IsDisposed, "no question when nothing changed");
            });
            foreach (DialogResult answer in new[] { DialogResult.Yes, DialogResult.No })
                With((form, runtime, path) =>
                {
                    Find<Button>(form, "恢复默认键位").PerformClick();
                    form.AskSave = () => answer;
                    form.Close();
                    eq(true, form.IsDisposed, "closed after " + answer);
                    eq(answer == DialogResult.Yes, File.Exists(path), "saved on close only after yes: " + answer);
                });
        }

        private static void ManageProfiles(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                Func<string> names = () => string.Join(",", runtime.Engine.Config.Profiles.Select(p => p.Name)) + ">" + runtime.Engine.Config.ActiveProfile;
                Find<CheckBox>(form, "鼠标锁定").Checked = false; // 一处未保存的修改
                form.AskName = (title, old, copy) => new MainForm.NameAnswer { Name = "甲" };
                form.RenameProfile();
                eq("甲>甲", names(), "renamed"); eq(true, form.Dirty, "other unsaved edits survive renaming");
                form.AskSave = () => DialogResult.Yes;
                form.AskName = (title, old, copy) => new MainForm.NameAnswer { Name = "乙", CopyKeys = true }; form.NewProfile();
                eq("甲,乙>乙", names(), "new profile active"); eq("P", runtime.Engine.Config.Grid[0], "keys copied"); eq(false, runtime.Engine.Config.LockMouse, "edit saved first");
                form.AskName = (title, old, copy) => new MainForm.NameAnswer { Name = "丙" }; form.NewProfile();
                eq("M", runtime.Engine.Config.Grid[0], "default keys when not copying");
                form.AskName = (title, old, copy) => null; form.NewProfile(); form.RenameProfile();
                eq("甲,乙,丙>丙", names(), "cancel changes nothing");

                form.SwitchFromGame("乙"); eq("甲,乙,丙>乙", names(), "direct switch");
                form.SwitchFromGame(null); form.SwitchFromGame(null); eq("甲,乙,丙>甲", names(), "next wraps around");
                form.SwitchFromGame("没有"); eq("甲,乙,丙>甲", names(), "unknown profile ignored"); eq(false, form.Dirty, "nothing unsaved after switching");

                string asked = null;
                form.AskDelete = name => { asked = name; return false; }; form.DeleteProfile();
                eq("甲|甲,乙,丙>甲", asked + "|" + names(), "delete asks first, cancel keeps it");
                form.AskDelete = name => true; form.DeleteProfile();
                eq("乙,丙>乙", names(), "deleted after confirming");
            });
        }

        private static void Pages(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                Func<string, FlatButton> nav = name => All(form).OfType<FlatButton>().Single(b => b.Look == Look.Nav && b.Text == name);
                eq("键位,画面,功能,工具", string.Join(",", All(form).OfType<FlatButton>().Where(b => b.Look == Look.Nav).Select(b => b.Text)), "pages");
                Size size = form.Size;
                for (int i = 0; i < form.Pages.Count; i++)
                {
                    string name = MainForm.PageNames[i];
                    nav(name).PerformClick(); Application.DoEvents();
                    Control page = form.Pages[i];
                    eq(name, string.Join(",", form.Pages.Where(p => p.Visible).Select(p => MainForm.PageNames[form.Pages.IndexOf(p)])), "only one page shown: " + name);
                    eq(true, nav(name).Selected, "chosen page marked: " + name);
                    eq(true, page.Right <= page.Parent.Width && page.Bottom <= page.Parent.Height, "page fits: " + name + " " + page.Bounds + " in " + page.Parent.Size);
                    foreach (Control c in All(page)) eq(true, c.Left >= 0 && c.Top >= 0 && c.Right <= c.Parent.Width && c.Bottom <= c.Parent.Height, "inside its card: " + name + " " + c.GetType().Name + " " + c.Text + " " + c.Bounds + " in " + c.Parent.Size);
                    eq(size, form.Size, "window keeps its size on " + name);
                }
                eq(false, form.Dirty, "turning pages changes nothing");
                Styled(eq, form); // 包括四页
                foreach (Control p in form.Pages) eq(true, All(p).OfType<FlatButton>().Count(b => b.Look == Look.Primary) <= 1, "at most one main action per page");
                eq("分辨率,游戏字体", string.Join(",", All(form.Pages[1]).OfType<Tile>().Select(x => x.Text)), "current values shown on the picture page");
                eq(true, All(form.Pages[1]).OfType<Tile>().All(x => x.Value.Length > 0 && x.Detail.Length > 0), "tiles are filled in");

                var save = Find<FlatButton>(form, "保存并应用"); var sound = Find<CheckBox>(form, "切换时播放提示音");
                form.ShowPage(3); eq(false, save.Visible, "nothing to save on the tools page");
                sound.Checked = !sound.Checked; form.ShowPage(3); eq(true, save.Visible, "save stays while there are unsaved edits");
                sound.Checked = !sound.Checked; form.ShowPage(2); eq(true, save.Visible, "save back on other pages");

                var launch = All(form).OfType<FlatButton>().Single(b => b.Look == Look.Launch); Size size0 = launch.Size;
                form.GameRunning = () => true; form.UpdateLaunch();
                eq("False,游戏运行中," + size0, launch.Enabled + "," + launch.Text + "," + launch.Size, "cannot start the game twice");
                form.GameRunning = () => false; form.UpdateLaunch(); eq("True,启动游戏", launch.Enabled + "," + launch.Text, "start again after the game exits");
            });
        }

        /// <summary>键盘预览：跟着没保存的按键变，只在键位页显示，开关和位置会记住，不算未保存的修改。</summary>
        private static void Preview(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                Func<string, KeyBox> box = title => All(form).OfType<KeyCell>().Single(c => c.Title == title).Box;
                Func<string, KeyCell> cell = title => All(form).OfType<KeyCell>().Single(c => c.Title == title);
                eq(null, form.Keyboard, "preview closed by default");
                form.SetPreview(true);
                KeyboardView v = form.Keyboard.View;
                Styled(eq, form.Keyboard);
                eq("True,True,True", form.Keyboard.Visible + "," + runtime.Engine.Config.KeyboardOn + "," + Saved(path).KeyboardOn, "preview open and remembered");
                eq("移动,停止,编队,", v.UseOf("P") + "," + v.UseOf("S") + "," + v.UseOf("1") + "," + v.UseOf("Z"), "uses shown");
                eq(false, form.Dirty, "opening the preview is not an edit");

                form.ActiveControl = box("停止"); box("停止").Text = "P";
                eq("冲突,", v.UseOf("P") + "," + v.UseOf("S"), "unsaved edit shown at once");
                eq("True,True,False", cell("移动").Clash + "," + cell("停止").Clash + "," + cell("攻击").Clash, "clashing cells marked");
                eq(true, form.Keyboard.Note.Contains("P（移动、停止）"), "clash explained: " + form.Keyboard.Note);
                box("停止").Text = "Alt+1"; eq("1,停止", v.Layer + "," + v.UseOf("1"), "follows the edited cell to the Alt layer");
                eq("False,False", cell("移动").Clash + "," + cell("停止").Clash, "marks cleared");
                box("停止").Text = "Ctrl+Alt+S"; eq(true, form.Keyboard.Note.Contains("不在图上：Ctrl+Alt+S"), "keys off the picture listed: " + form.Keyboard.Note);
                var bar = Find<CheckBox>(form, "始终显示友军血条"); eq(true, bar.AccessibleDescription.Contains("Ctrl+["), "health bar hint names its hotkey");
                string was = box("友军血条").Text; box("友军血条").Text = "F7"; eq(true, bar.AccessibleDescription.Contains("按 F7 "), "hint follows the hotkey");
                box("友军血条").Text = ""; eq(true, bar.AccessibleDescription.Contains("没有设热键"), "hint without a hotkey"); box("友军血条").Text = was;
                Func<Control, int> pageOf = c => form.Pages.ToList().FindIndex(p => All(p).Contains(c));
                eq("0,0,2,2", pageOf(Find<CheckBox>(form, "学习技能联动")) + "," + pageOf(box("直达本方案")) + "," + pageOf(bar) + "," + pageOf(Find<CheckBox>(form, "游戏自带的常显血条")), "profile settings with the keys, health bars together");
                box("停止").Text = "S"; eq("0,False", v.Layer + "," + form.Dirty, "back to saved");

                // 和主窗口绑定：一起移动；自己被拖动后记住相对位置
                Point k0 = form.Keyboard.Location; form.Location = new Point(form.Left + 37, form.Top - 21);
                eq(new Point(k0.X + 37, k0.Y - 21), form.Keyboard.Location, "preview moves with the window");
                form.Keyboard.Location = new Point(form.Left + 50, form.Top + 400); form.DropPreview();
                eq("50,400,False", Saved(path).KeyboardOffsetX + "," + Saved(path).KeyboardOffsetY + "," + form.Dirty, "place relative to the window is remembered");
                form.Location = new Point(form.Left - 300, form.Top + 10);
                eq(new Point(form.Left + 50, form.Top + 400), form.Keyboard.Location, "moves with the window after being dragged");

                form.ShowPage(1); eq(false, form.Keyboard.Visible, "hidden on other pages");
                form.Location = new Point(form.Left + 5, form.Top);
                form.ShowPage(0); eq(true, form.Keyboard.Visible, "shown again on the keys page");
                form.Keyboard.Close();
                eq("False,False,False", form.Keyboard.Visible + "," + Saved(path).KeyboardOn + "," + form.Dirty, "closing is remembered");
            });

            var area = new Rectangle(0, 0, 2000, 1000); var size = new Size(700, 400);
            eq(true, MainForm.Beside(new Rectangle(100, 50, 900, 700), size, area).X > 1000, "preview right of the window");
            eq(true, MainForm.Beside(new Rectangle(1050, 50, 900, 700), size, area).X < 350, "preview left when the right is full");
            eq(new Point(1300, 600), MainForm.Beside(new Rectangle(500, 50, 1000, 700), size, area), "preview in the corner when neither fits");
            eq("100,300", MainForm.MakeRoom(new Rectangle(100, 50, 900, 700), 700, area) + "," + MainForm.MakeRoom(new Rectangle(300, 50, 1400, 700), 700, area), "window stays when the preview fits or never can");
            eq(2000 - 700 - Ui.S(8) - 1100, MainForm.MakeRoom(new Rectangle(450, 50, 1100, 700), 700, area), "window makes room for the preview");
            var win = new Rectangle(100, 50, 900, 700); var all = new[] { area };
            eq(new Point(1200, 90), MainForm.PlaceBeside(win, size, new Point(1200, 90), area, all), "chosen place used while visible");
            eq(MainForm.Beside(win, size, area), MainForm.PlaceBeside(win, size, new Point(1500, 90), area, all), "docked beside when the chosen place is off the screen");
            eq(new Point(2100, 90), MainForm.PlaceBeside(win, size, new Point(2100, 90), area, new[] { area, new Rectangle(2000, 0, 2000, 1000) }), "chosen place may be on another screen");
            eq(new Point(1060, 80), MainForm.Follow(win, new Rectangle(110, 60, 940, 700), new Point(1010, 70)), "right side follows the right edge");
            eq(new Point(20, 80), MainForm.Follow(win, new Rectangle(110, 60, 940, 700), new Point(10, 70)), "other places follow the left edge");
            int g = Ui.S(8);
            eq(new Point(1000 + g, 50), MainForm.Snap(win, new Rectangle(1000 + g + 10, 60, 700, 400)), "snaps to the right side and top");
            eq(new Point(100 - g - 700, 350), MainForm.Snap(win, new Rectangle(100 - g - 690, 340, 700, 400)), "snaps to the left side and bottom");
            eq(new Point(1200, 60), MainForm.Snap(win, new Rectangle(1200, 60, 700, 400)), "stays where it is when far away");
            eq("0,1,2,3,-1,-1,-1", string.Join(",", new[] { "Q", "Alt+Q", "Ctrl+Q", "Shift+Q", "Ctrl+Alt+Q", "Num1", "" }.Select(k => KeyboardView.LayerOf(k))), "layers");

            // 图上标的冲突必须和保存时的检查一致。
            Config c2 = Sample();
            eq(0, new KeyMap(c2).Clashes.Count(), "no clash in the sample"); eq(0, c2.Validate(null).Count, "sample is valid");
            c2.ToggleKey = "Alt+Q"; c2.Items[0] = "Alt+Q";
            eq(c2.Validate(null).Count > 0, new KeyMap(c2).Clash("Alt+Q"), "clash agrees with the check before saving");
        }

        private static void Panel(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                form.AskName = (title, old, copy) => new MainForm.NameAnswer { Name = "乙" }; form.NewProfile();
                using (TrayPanel p = form.NewPanel())
                {
                    p.StartPosition = FormStartPosition.Manual; p.Location = new Point(-5000, -5000); p.Show();
                    Styled(eq, p);
                    Func<string, FlatButton> row = name => All(p).OfType<FlatButton>().Single(b => b.Look == Look.Nav && b.Text == name);
                    string first = runtime.Engine.Config.Profiles[0].Name;
                    eq("False,True", row(first).Selected + "," + row("乙").Selected, "panel marks the current profile");
                    row(first).PerformClick();
                    eq(first, runtime.Engine.Config.ActiveProfile, "profile switched from panel"); eq("True,False", row(first).Selected + "," + row("乙").Selected, "mark follows");

                    bool on = runtime.Engine.On;
                    Find<Button>(p, on ? "暂停（" : "开启（").PerformClick(); eq(!on, runtime.Engine.On, "remapping flipped from panel");
                    eq(1, All(p).OfType<Button>().Count(b => b.Text.StartsWith(on ? "开启（" : "暂停（")), "panel button follows");

                    // 有未保存的修改：先叫回主窗口再问，选“取消”就不切换。
                    Find<CheckBox>(form, "鼠标锁定").Checked = false; form.Hide();
                    bool seen = false; form.AskSave = () => { seen = form.Visible; return DialogResult.Cancel; };
                    row("乙").PerformClick();
                    eq("True," + first, seen + "," + runtime.Engine.Config.ActiveProfile, "asks in the main window before switching");
                    form.AskSave = () => DialogResult.No;
                }
                form.Close();
            });
            var screen = new Rectangle(0, 0, 1920, 1040); var panel = new Size(300, 400);
            eq(true, screen.Contains(new Rectangle(TrayPanel.Place(new Point(1915, 1075), panel, screen), panel)), "panel stays above the taskbar");
            eq(true, screen.Contains(new Rectangle(TrayPanel.Place(new Point(3, 2), panel, screen), panel)), "panel stays on screen at the top left");
        }
        private static void Check(Action<object, object, string> eq)
        {
            string dir = Path.Combine(Path.GetTempPath(), "farseer-check-" + Guid.NewGuid().ToString("N")), config = Path.Combine(dir, "config.json"), key = @"Software\FarSeer.Tests." + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(dir);
            try
            {
                Config c = Sample();
                var s = new Situation { HooksReady = true, RemapOn = true, GameRunning = true, FontKey = key };
                Func<string, string> mark = title => { CheckItem i = SelfCheck.Run(c, config, s).SingleOrDefault(x => x.Title == title); return i == null ? "none" : i.Level.ToString(); };
                eq("Bad,none", mark("游戏目录") + "," + mark("游戏版本"), "check: no game");
                c.GamePath = Path.Combine(dir, "War3.exe"); File.WriteAllText(c.GamePath, ""); eq("Bad", mark("游戏目录"), "check: no Game.dll");
                File.WriteAllText(Path.Combine(dir, "Game.dll"), "x"); eq("Good,Info,none", mark("游戏目录") + "," + mark("游戏版本") + "," + mark("游戏字体"), "check: unknown version is fine for keys only");
                eq("Info", mark("画面功能"), "check: memory features off");
                c.WideFix = true; eq("Bad", mark("游戏版本"), "check: unknown version matters for memory features");
                eq("1.27a,1.24e,", ViewPatch.NameOf("1.27.0.52240") + "," + ViewPatch.NameOf("1.24.4.6387") + "," + ViewPatch.NameOf("1.26.0.6401"), "check: supported versions");

                eq("Info", mark("画面功能"), "check: waiting"); s.View = Health.Good; eq("Good", mark("画面功能"), "check: working"); s.View = Health.Bad; eq("Bad", mark("画面功能"), "check: not working");
                s.View = Health.Good; s.ViewNeedsAdmin = true; eq("Bad", mark("画面功能"), "check: needs admin"); s.ViewNeedsAdmin = false; s.GameRunning = false; eq("Info", mark("画面功能"), "check: game not running");

                eq("Good,Good", mark("改键") + "," + mark("键位设置"), "check: keys fine");
                s.Chat = true; eq("Info", mark("改键"), "check: chat"); s.RemapOn = false; eq("Info", mark("改键"), "check: paused"); s.InputBlocked = true; eq("Bad", mark("改键"), "check: blocked"); s.InputBlocked = false; s.HooksReady = false; eq("Bad", mark("改键"), "check: no hooks");
                s.Unsaved = true; eq("Warn", mark("键位设置"), "check: unsaved"); c.Grid[1] = "Q"; eq("Bad", mark("键位设置"), "check: conflict"); c.Grid[1] = "S";

                s.Resolution = new Size(1920, 1080); eq("none", mark("画面比例"), "check: wide fixed"); c.WideFix = false; eq("Info", mark("画面比例"), "check: wide not fixed"); s.Resolution = new Size(1024, 768); eq("none", mark("画面比例"), "check: 4:3");

                File.WriteAllText(Path.Combine(dir, "t.mpq"), "someone else"); eq("Info", mark("游戏字体"), "check: foreign font archive");
                byte[] note = new byte[256]; System.Text.Encoding.UTF8.GetBytes("FarSeer font\n-1\n黑体\n").CopyTo(note, 0);
                Mpq.Write(Path.Combine(dir, "t.mpq"), note, GameFont.Entry, new byte[] { 1 }); eq("Warn", mark("游戏字体"), "check: font will not load");
                File.WriteAllText(Path.Combine(dir, "(teen)"), "1"); using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key)) k.SetValue("Allow Local Files", 1); eq("Good", mark("游戏字体"), "check: font loads");

                int files = Directory.GetFiles(dir).Length; eq("Good", mark("保存设置"), "check: folder writable"); eq(files, Directory.GetFiles(dir).Length, "check leaves no files");
                config = Path.Combine(dir, "missing", "config.json"); eq("Bad", mark("保存设置"), "check: folder not writable");
                string text = SelfCheck.Text(SelfCheck.Run(c, config, s));
                eq(true, text.StartsWith("自检：发现 ") && !text.Contains(dir), "check text has a summary and no paths: " + text);
            }
            finally { Directory.Delete(dir, true); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, false); }

            With((form, runtime, path) =>
            {
                string copied = null;
                using (var f = new CheckForm(form.Examine, t => { copied = t; return true; }) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000) })
                {
                    f.Show(); Styled(eq, f);
                    int rows = All(f).Count(x => x is Label); Size full = f.Size; int card = All(f).OfType<Card>().Single().Height;
                    Find<Button>(f, "重新检查").PerformClick(); eq(rows, All(f).Count(x => x is Label), "check again replaces the list"); eq(full + " " + card, f.Size + " " + All(f).OfType<Card>().Single().Height, "check again keeps the layout");
                    Find<Button>(f, "复制结果").PerformClick(); eq(true, copied != null && copied.Contains("游戏目录") && All(f).OfType<Button>().Any(b => b.Text == "已复制 ✓"), "check result copied");
                }
            });
        }

        /// <summary>弹窗和主窗口同一种样式，内容都放得下。</summary>
        private static void Dialogs(Action<object, object, string> eq)
        {
            string dir = Path.Combine(Path.GetTempPath(), "farseer-dialogs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                TextField field; Check copy;
                foreach (Dialog d in new[] { new AboutForm("Eye"), new IconForm("Eye", n => true), new FontForm(dir, () => false), new ResolutionForm(new Size(1024, 768), () => false, s => { }),
                    new ResolutionForm(Size.Empty, () => true, s => { }), MainForm.NameDialog("新建方案", "", true, "甲", out field, out copy), MainForm.NameDialog("改名", "甲", false, "甲", out field, out copy),
                    Dialog.Message("消息", new string('长', 200), true, Dialog.CloseButton("取消"), new FlatButton("保存", Look.Primary)) })
                    using (d)
                    {
                        d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-5000, -5000); d.Show(); Application.DoEvents();
                        Styled(eq, d);
                        if (d.Text != "消息") eq(true, d.CancelButton != null, "Esc closes: " + d.Text);
                        foreach (Control c in All(d)) eq(true, c.Left >= 0 && c.Top >= 0 && c.Right <= c.Parent.ClientSize.Width && c.Bottom <= c.Parent.ClientSize.Height, "inside the dialog: " + d.Text + " " + c.GetType().Name + " " + c.Text + " " + c.Bounds + " in " + c.Parent.ClientSize);
                    }
            }
            finally { Directory.Delete(dir, true); }
        }

        /// <summary>界面只用统一的控件、间距和字号。以后新加的内容不符合时，在这里就会失败。</summary>
        private static void Styled(Action<object, object, string> eq, Form f)
        {
            // 用来排版和显示文字的系统控件可以直接用；能操作的要用包装过的。
            Type[] plain = { typeof(Label), typeof(Panel), typeof(PictureBox), typeof(TableLayoutPanel), typeof(FlowLayoutPanel) };
            foreach (Control c in All(f))
            {
                string name = f.Text + ": " + c.GetType().Name + " \"" + c.Text + "\"";
                if (c is ScrollBar) continue;
                eq(true, c.GetType().Namespace == "FarSeer" || plain.Contains(c.GetType()) || c.Parent is IFrame, "shared control: " + name);
                eq(true, OnScale(c.Margin) && OnScale(c.Padding), "shared spacing: " + name + " margin " + c.Margin + " padding " + c.Padding);
                if (!(c is KeyBox) && c.Text.Length > 0) eq(true, Fonts.All.Any(s => Math.Abs(s - c.Font.SizeInPoints) < 0.05), "shared font size: " + name + " " + c.Font.SizeInPoints);
            }
        }

        private static bool OnScale(Padding p) { return new[] { p.Left, p.Top, p.Right, p.Bottom }.All(n => Space.All.Any(s => Math.Abs(Ui.S(s) - n) <= (s == 0 ? 0 : 1))); } // 缩放时取整可能差 1

        /// <summary>自己画的输入控件。</summary>
        private static void Inputs(Action<object, object, string> eq)
        {
            using (var n = new NumberBox("测试", 5, 100, 10))
            {
                n.Value = 50; n.Step(1); eq(60, n.Value, "number steps up"); n.Step(-1); n.Step(-1); eq(40, n.Value, "number steps down");
                n.Value = 1000; eq(100, n.Value, "number kept below the limit"); n.Step(1); eq(100, n.Value, "number stops at the limit");
                TextBox box = All(n).OfType<TextBox>().Single();
                box.Text = "2"; eq("5,2", n.Value + "," + box.Text, "half-typed number is clamped but not rewritten"); box.Text = ""; eq(100, n.Value, "empty number keeps the last value");
            }
            eq("16:9,16:9,4:3,16:10,21:9,5:4,", string.Join(",", new[] { new Size(1920, 1080), new Size(1366, 768), new Size(1024, 768), new Size(1920, 1200), new Size(3440, 1440), new Size(1280, 1024), new Size(1000, 1000) }.Select(GameSettings.Ratio)), "aspect ratios");

            var old = new Size(1024, 768);
            using (var f = new ResolutionForm(old, () => false, s => { }) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000) })
            {
                f.Show();
                FlatButton save = Find<FlatButton>(f, "保存"); Select list = All(f).OfType<Select>().Single(); OptionCard[] cards = All(f).OfType<OptionCard>().ToArray();
                eq("1,True", cards.Count(c => c.Checked) + "," + (cards.Select(c => c.Text).Distinct().Count() == cards.Length), "one resolution chosen, none offered twice");
                bool same = GameSettings.ReadResolution(GameSettings.VideoKey) == old;
                cards.Single(c => c.Text == GameSettings.Show(old)).Checked = true;
                eq(!same + ",1,True", save.Enabled + "," + cards.Count(c => c.Checked) + "," + list.Text.StartsWith("1024 × 768"), "card chosen, list follows");
                int other = Enumerable.Range(0, list.Items.Count).Where(i => !cards.Any(c => list.Items[i].ToString().StartsWith(c.Text + "（") || list.Items[i].ToString() == c.Text)).DefaultIfEmpty(-1).First();
                if (other >= 0) { list.SelectedIndex = other; eq("True,0", save.Enabled + "," + cards.Count(c => c.Checked), "list chosen, no card marked"); }
            }
            using (var f = new ResolutionForm(old, () => true, s => { }) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000) })
            {
                f.Show(); All(f).OfType<Select>().Single().SelectedIndex = 0;
                eq("False,False,1", Find<FlatButton>(f, "保存").Enabled + "," + Find<FlatButton>(f, "恢复原来的分辨率").Enabled + "," + All(f).OfType<Label>().Count(l => l.Text.StartsWith("请先退出游戏")), "nothing to save while the game runs");
            }
        }

        /// <summary>文字和底色的对比度，以及高对比度模式。</summary>
        private static void Colors(Action<object, object, string> eq)
        {
            Func<Color, double> light = c => { double[] v = new[] { c.R, c.G, c.B }.Select(x => x / 255.0).Select(x => x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4)).ToArray(); return 0.2126 * v[0] + 0.7152 * v[1] + 0.0722 * v[2]; };
            Action<Color, Color, double, string> check = (a, b, need, name) => { double x = light(a), y = light(b), r = (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); eq(true, r >= need, "contrast of " + name + ": " + r.ToString("0.00") + ", needs " + need); };
            bool was = Ui.HighContrast;
            try
            {
                Ui.Load(false);
                check(Ui.Ink, Ui.Back, 4.5, "text"); check(Ui.Soft, Ui.Back, 4.5, "hints"); check(Ui.Soft, Ui.Quiet, 4.5, "smart cast off"); check(Ui.OnTeal, Ui.Teal, 4.5, "main button"); check(Ui.Teal, Ui.Back, 4.5, "text button");
                check(Ui.OnGold, Ui.Gold, 4.5, "start button"); check(Ui.DarkSoft, Ui.Dark, 4.5, "game path"); check(Ui.Orange, Ui.Back, 4.5, "warning"); check(Ui.Red, Ui.Panel, 4.5, "error"); check(Ui.OnChosen, Ui.Chosen, 4.5, "chosen item");
                check(Ui.Edge, Ui.Panel, 3, "input border"); check(Ui.Off, Ui.Panel, 3, "switch off"); check(Ui.Teal, Ui.Panel, 3, "focus");
                Ui.Load(true);
                eq(SystemColors.Window + "," + SystemColors.WindowText + "," + SystemColors.HighlightText, Ui.Panel + "," + Ui.Ink + "," + Ui.OnTeal, "high contrast uses the system colors");
            }
            finally { Ui.Load(was); }
        }

        private static void Calibration(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                form.OnCalibrated(0.1, 0.1);
                eq(false, File.Exists(path), "ignored when not calibrating");
                form.ToggleCalibration();
                form.OnCalibrated(0.90, 0.90); form.OnCalibrated(0.80, 0.80); // 顺序反了：重来
                eq(0.798, runtime.Engine.Config.GridLeft, "bad skill corners rejected");
                form.OnCalibrated(0.80, 0.82); form.OnCalibrated(0.95, 0.95);
                Config c = runtime.Engine.Config;
                eq("0.8,0.82,0.95,0.95", c.GridLeft + "," + c.GridTop + "," + c.GridRight + "," + c.GridBottom, "skill grid calibrated");
                eq(true, runtime.Engine.Calibrating, "continues with inventory");
                form.OnCalibrated(0.66, 0.84); form.OnCalibrated(0.661, 0.97); // 同一列：重来
                eq(0.667, runtime.Engine.Config.ItemLeft, "same column rejected");
                form.OnCalibrated(0.66, 0.84); form.OnCalibrated(0.71, 0.97);
                c = runtime.Engine.Config;
                eq("0.66,0.84,0.71,0.97", c.ItemLeft + "," + c.ItemTop + "," + c.ItemRight + "," + c.ItemBottom, "inventory calibrated");
                eq("0.8,False", c.GridLeft + "," + runtime.Engine.Calibrating, "skill grid kept, calibration finished");
                eq(false, form.Dirty, "calibration leaves nothing unsaved");
            });
        }

        private static void Fit(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                Size full = form.Size;
                form.FitTo(new Rectangle(0, 0, 4000, full.Height - 200));
                eq("True,True", (form.Height <= full.Height - 200) + "," + form.VerticalScroll.Visible, "scrolls on a small screen");
                int need = full.Width + SystemInformation.VerticalScrollBarWidth, most = SystemInformation.MaxWindowTrackSize.Width; // 系统不让窗口比屏幕宽
                if (need > most) Console.WriteLine("SKIP 横向滚动条：屏幕放不下整个窗口，需要 " + need + "，最多 " + most);
                else eq(false, form.HorizontalScroll.Visible, "no sideways scrolling");
                form.FitTo(new Rectangle(0, 0, 4000, 4000));
                eq(full, form.Size, "full size again on a large screen");
            });
        }

        private static void Diagnostics(Action<object, object, string> eq)
        {
            Config c = Sample();
            c.Profiles[0].Name = c.ActiveProfile = "秘密方案"; c.GamePath = @"C:\Users\someone\War3.exe"; c.WideFix = true;
            string r = Report.Build(c, "测试状态", false, "1ms 点击第 3 格");
            foreach (string part in new[] { AppInfo.Version, "Windows ", "测试状态", "宽屏修正", "总开关 F9", "点击第 3 格" }) eq(true, r.Contains(part), "report has " + part);
            eq(false, r.Contains("someone") || r.Contains("秘密方案") || r.Contains(Environment.UserName + "\\"), "report has no paths or names");
            eq(true, Report.Build(c, "", false, "").Contains("还没有记录"), "empty report explained");
        }
    }
}
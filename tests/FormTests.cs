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
            var t = new Thread(() => { try { Saving(eq); ManageProfiles(eq); Pages(eq); Check(eq); Calibration(eq); Fit(eq); Diagnostics(eq); } catch (Exception ex) { failure = ex; } });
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

        private static T Find<T>(Control c, string text) where T : Control { return All(c).OfType<T>().Single(x => x.Text.StartsWith(text)); }
        private static System.Collections.Generic.IEnumerable<Control> All(Control c) { return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x))); }

        private static void Saving(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                eq(false, form.Dirty, "clean after opening");
                var bars = Find<CheckBox>(form, "游戏自带的常显血条");
                bars.Checked = !bars.Checked; eq(true, form.Dirty, "native bars count as unsaved");
                bars.Checked = !bars.Checked; eq(false, form.Dirty, "native bars back to saved");

                Find<Button>(form, "恢复默认键位").PerformClick();
                eq(true, All(form).OfType<KeyBox>().Any(k => k.Text == "M") && All(form).OfType<KeyBox>().Any(k => k.Text == "Home"), "default keys restored");
                eq(false, Find<CheckBox>(form, "游戏中屏蔽 Win 键").Checked || Find<CheckBox>(form, "切换时播放提示音").Checked, "options kept by default keys");
                eq(true, All(form).OfType<NumericUpDown>().Any(n => n.Value == 50), "delay kept by default keys");
                eq(1, All(form).OfType<CheckBox>().Count(b => b.Text == "智能" && b.Checked), "smart cast kept by default keys");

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
            });
        }

        private static void Pages(Action<object, object, string> eq)
        {
            With((form, runtime, path) =>
            {
                TabControl tabs = All(form).OfType<TabControl>().Single();
                eq("键位,画面,功能,工具", string.Join(",", tabs.TabPages.Cast<TabPage>().Select(p => p.Text)), "pages");
                Size size = form.Size;
                foreach (TabPage p in tabs.TabPages)
                {
                    tabs.SelectedTab = p; Application.DoEvents();
                    Control content = p.Controls[0];
                    eq(true, content.Right <= p.ClientSize.Width && content.Bottom <= p.ClientSize.Height, "page fits: " + p.Text + " " + content.Bounds + " in " + p.ClientSize);
                    eq(size, form.Size, "window keeps its size on " + p.Text);
                }
                eq(false, form.Dirty, "turning pages changes nothing");
            });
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
                using (var f = new CheckForm(form.Examine, t => copied = t) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000) })
                {
                    f.Show();
                    int rows = All(f).Count(x => x is Label);
                    Find<Button>(f, "重新检查").PerformClick(); eq(rows, All(f).Count(x => x is Label), "check again replaces the list");
                    Find<Button>(f, "复制结果").PerformClick(); eq(true, copied != null && copied.Contains("游戏目录"), "check result copied");
                }
            });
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
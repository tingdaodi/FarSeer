using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>托盘右键菜单和版本号。</summary>
    internal static class TrayTests
    {
        public static void Run(Action<object, object, string> eq)
        {
            Exception failure = null;
            var t = new Thread(() => { try { Menu(eq); } catch (Exception ex) { failure = ex; } });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
            eq(null, failure == null ? null : failure.ToString(), "tray menu works");
        }

        private static void Menu(Action<object, object, string> eq)
        {
            var v = typeof(AppInfo).Assembly.GetName().Version;
            eq(v.ToString(3), AppInfo.Full.Split((char)45)[0], "full version matches the assembly version");
            eq(true, System.Text.RegularExpressions.Regex.IsMatch(AppInfo.Full, @"^\d+\.\d+\.\d+(-(alpha|beta|rc)\.[1-9]\d*)?$"), "version follows docs/versioning.md: " + AppInfo.Full);
            eq("V3.16,V3.16.1,V4.0,V4.10,V4.0.0-rc.1,V4.0.0-beta.10", string.Join(",", new[] { "3.16.0", "3.16.1", "4.0.0", "4.10.0", "4.0.0-rc.1", "4.0.0-beta.10" }.Select(AppInfo.Show)), "version text");

            string path = Path.Combine(Path.GetTempPath(), "FarSeer.tray." + Guid.NewGuid().ToString("N") + ".json");
            var c = new Config { Version = 3, Sound = false, StartPaused = true, GamePath = @"C:\none\War3.exe" };
            c.ProcessNames = new[] { "farseer-no-such-game" };
            c.Normalize();
            c.Profiles.Add(c.Capture("A & B"));
            try
            {
                using (var runtime = new Runtime(c))
                using (var view = new GameView(c, () => IntPtr.Zero))
                using (var form = new MainForm(runtime, view, c, path))
                using (var menu = form.TrayMenu())
                {
                    form.AskSave = () => { throw new InvalidOperationException("unexpected save prompt; saved: " + runtime.Engine.Config.ToJson() + " shown: " + form.FromUi().ToJson()); };
                    eq(true, form.Text.Contains(AppInfo.Version + " "), "version in title");
                    Open(menu);
                    Func<string, ToolStripMenuItem> item = s => menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text.StartsWith(s));
                    eq(true, item("启动游戏").Enabled && item("关于").Enabled, "launch and about available");
                    eq(c.ToggleKey, item("开启改键").ShortcutKeyDisplayString, "hotkey shown");
                    item("开启改键").PerformClick(); eq(true, runtime.Engine.On, "switched on from tray");
                    Open(menu); item("暂停改键").PerformClick(); eq(false, runtime.Engine.On, "switched off from tray");

                    Open(menu); Open(menu);
                    var list = item("切换方案").DropDownItems.OfType<ToolStripMenuItem>().ToArray();
                    eq(2, list.Length, "profiles listed once"); eq("True,False", list[0].Checked + "," + list[1].Checked, "current profile ticked"); eq("A && B", list[1].Text, "ampersand kept");
                    list[1].PerformClick();
                    eq("A & B", runtime.Engine.Config.ActiveProfile, "profile switched from tray");
                    Open(menu);
                    list = item("切换方案").DropDownItems.OfType<ToolStripMenuItem>().ToArray();
                    eq("False,True", list[0].Checked + "," + list[1].Checked, "tick follows profile");
                }
                using (var about = new AboutForm("Eye")) eq(true, All(about).Any(x => x.Text.EndsWith(AppInfo.Version)), "version in about");
            }
            finally { File.Delete(path); }
        }

        private static System.Collections.Generic.IEnumerable<Control> All(Control c) { return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x))); }
        private static void Open(ContextMenuStrip m) { m.Show(-3000, -3000); Application.DoEvents(); m.Close(); }
    }
}

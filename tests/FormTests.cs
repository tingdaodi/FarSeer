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
            var t = new Thread(() => { try { Saving(eq); Calibration(eq); Fit(eq); Diagnostics(eq); } catch (Exception ex) { failure = ex; } });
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
                eq(false, form.HorizontalScroll.Visible, "no sideways scrolling");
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
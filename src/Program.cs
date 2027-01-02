using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // “以管理员身份重启”时，先等旧实例退出。
            int oldPid;
            if (args.Length == 2 && args[0] == "--wait" && int.TryParse(args[1], out oldPid))
            {
                try { using (var p = Process.GetProcessById(oldPid)) p.WaitForExit(5000); }
                catch (ArgumentException) { } // 已经退出
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            GameView openView = null;
            Runtime openRuntime = null;
            Safety.Install(() =>
            {
                try { if (openView != null) openView.Dispose(); }         // 还原游戏内存
                finally { if (openRuntime != null) openRuntime.Dispose(); } // 松开按键和鼠标
            });

            using (Mutex only = Safety.FirstInstance("FarSeer.SingleInstance"))
            {
                if (only == null)
                {
                    MessageBox.Show("FarSeer 先知已经在运行，请查看右下角托盘图标。", "FarSeer 先知");
                    return;
                }
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
                string problem;
                Config config = Config.Load(path, out problem);
                if (problem != null) MessageBox.Show(problem, "FarSeer 先知", MessageBoxButtons.OK, MessageBoxIcon.Warning);

                using (var runtime = new Runtime(config))
                {
                    openRuntime = runtime;
                    try { runtime.Start(); }
                    catch (Exception ex)
                    {
                        MessageBox.Show("无法安装键盘/鼠标钩子：" + ex.Message, "FarSeer 先知", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    using (var view = new GameView(config, () => runtime.GameWindow))
                    {
                        openView = view;
                        runtime.HeightReady = () => view.HeightReady;
                        view.Start();
                        Application.Run(new MainForm(runtime, view, config, path));
                    }
                }
            }
        }
    }
}

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>出错时的表现：功能互不影响、自动重试、记录错误、善后、重复打开。</summary>
    internal static class StabilityTests
    {
        private sealed class FakeGame : IGame
        {
            private readonly FakeMemory memory; private readonly uint at;
            public FakeGame(FakeMemory memory, uint at) { this.memory = memory; this.at = at; }
            public uint FindGameDll() { return at; }
            public bool SuspendOutside(Func<uint, bool> inCode) { return true; }
            public byte[] Read(uint a, int n) { return memory.Read(a, n); }
            public void Write(uint a, byte[] d) { memory.Write(a, d); }
            public void Dispose() { }
        }

        private static bool Contains(string s, params string[] parts) { return parts.All(s.Contains); }

        /// <param name="m">未改过的 1.27a 映像；用完会恢复原样。</param>
        public static void View(Action<object, object, string> eq, FakeMemory m, uint at)
        {
            byte[] original = (byte[])m.Data.Clone();

            // 每次弄坏一项的一个字节：这一项不写，其余三项照常
            foreach (var x in new[] { new { name = "视野高度", rva = 0x3434D8 }, new { name = "宽屏修正", rva = 0xD3270 }, new { name = "开全图", rva = 0x1E0BAB }, new { name = "文字修复", rva = 0xE09D0 } })
            {
                m.Data[x.rva] ^= 0x80;
                byte[] before = (byte[])m.Data.Clone();
                var patch = new ViewPatch(m, at);
                PatchResult r = patch.Apply(2000, 1.5f, true, true);
                eq("1,0", r.Problems.Count + "," + r.Errors.Count, "only one feature refused: " + x.name);
                eq(true, r.Problems[0].StartsWith(x.name + "不可用"), "refused feature named: " + r.Problems[0]);
                eq(3, new[] { r.Height, r.Wide, r.Reveal, r.Text }.Count(ok => ok), "other three still work without " + x.name);
                r = patch.Apply(1650, 1);
                eq(0, r.Problems.Count, "no complaint when off: " + x.name);
                eq(true, m.Data.SequenceEqual(before), "restored around the odd byte: " + x.name);
                m.Data[x.rva] ^= 0x80;
            }

            using (var window = new Form())
            {
                IntPtr handle = window.Handle;
                int opened = 0;
                Func<Config, GameView> make = c => { opened = 0; return new GameView(c, () => handle) { Open = id => { opened++; return new FakeGame(m, at); } }; };
                var both = new Config { ViewHeightOn = true, ViewHeight = 2000, RevealMap = true };

                // 暂时写不进去：其他项先生效，之后自动补上
                using (GameView v = make(both))
                {
                    eq(false, v.HeightReady, "height not adjustable before writing");
                    m.Broken = rva => rva == 0x9714D0;
                    v.Refresh();
                    eq(true, Contains(v.Status, "已生效", "新图开全图", "视野高度写入失败", "稍后自动重试"), "partial failure shown: " + v.Status);
                    eq("False,False", v.HeightReady + "," + v.TakeHeightChanged(), "height not ready while failing");
                    m.Broken = rva => false;
                    v.Refresh();
                    eq("已生效（1.27a）：高度 2000，新图开全图", v.Status, "retry succeeds");
                    eq("True,True", v.HeightReady + "," + v.TakeHeightChanged(), "height ready after retry");
                    int n = opened; v.Refresh(); eq(n, opened, "nothing more to do once it worked");
                }
                eq(true, m.Data.SequenceEqual(original), "restored on close");

                // 一直失败：试几次就停，重新保存设置后再试
                using (GameView v = make(both))
                {
                    v.Open = id => { opened++; throw new Win32Exception(299); };
                    for (int i = 0; i < GameView.MaxTries + 5; i++) v.Refresh();
                    eq(GameView.MaxTries, opened, "gives up after a few tries");
                    eq(true, v.Status.Contains("重新保存设置可再试"), "giving up explained: " + v.Status);
                    v.SetConfig(both); v.Refresh(); eq(GameView.MaxTries + 1, opened, "saving tries again");
                    v.Open = id => { throw new NotSupportedException("surprise"); };
                    Quiet(() => { v.SetConfig(both); v.Refresh(); });
                    eq(true, v.Status.Contains("意外错误"), "unexpected error does not escape: " + v.Status);
                }

                // 内容不符：不反复尝试，Ctrl+滚轮交还给游戏
                m.Data[0x3434D8] ^= 0x80;
                using (GameView v = make(both))
                {
                    v.Refresh(); v.Refresh();
                    eq("1,False", opened + "," + v.HeightReady, "unusable height: tried once, wheel left to the game");
                    eq(true, Contains(v.Status, "新图开全图", "视野高度不可用"), "unusable height explained: " + v.Status);
                }
                m.Data[0x3434D8] ^= 0x80;
                eq(true, m.Data.SequenceEqual(original), "restored after all");
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr h, int how);

        /// <summary>游戏最小化后系统仍说它在前台：不能算在游戏里。窗口放在屏幕外，不抢焦点。</summary>
        private static void Minimized(Action<object, object, string> eq)
        {
            var window = new NativeWindow();
            window.CreateHandle(new CreateParams { Caption = "FarSeer test", Style = 0x00CF0000, X = -5000, Y = -5000, Width = 400, Height = 300 });
            try
            {
                Config c = Normal(); c.StartPaused = false; c.ProcessNames = new[] { Process.GetCurrentProcess().ProcessName };
                using (var rt = new Runtime(c) { Foreground = () => window.Handle })
                {
                    var refresh = typeof(Runtime).GetMethod("RefreshActive", BindingFlags.NonPublic | BindingFlags.Instance);
                    var seen = new System.Collections.Generic.List<bool>();
                    foreach (int how in new[] { 4, 7, 4 }) { ShowWindow(window.Handle, how); refresh.Invoke(rt, null); seen.Add(rt.GameActive); } // 显示、最小化、再显示，都不激活
                    eq("True,False,True", string.Join(",", seen), "minimized game is not in front");
                    eq(true, rt.Engine.On && rt.GameWindow == window.Handle, "remap state and game window kept");
                }
            }
            finally { window.DestroyHandle(); }
        }

        /// <summary>执行期间把错误记录写到临时文件，返回写下的内容。</summary>
        private static string Quiet(Action body)
        {
            string old = Safety.LogPath, path = Path.Combine(Path.GetTempPath(), "FarSeer.log." + Guid.NewGuid().ToString("N") + ".log");
            Safety.LogPath = path;
            try { body(); return File.Exists(path) ? File.ReadAllText(path) : ""; }
            finally { Safety.LogPath = old; File.Delete(path); }
        }

        public static void Run(Action<object, object, string> eq)
        {
            Minimized(eq);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string log = Quiet(() =>
            {
                for (int i = 0; i < 3; i++) Safety.Log("测试", new InvalidOperationException("bad " + home + "\\x"));
                Safety.Log("测试", new ArgumentException("other"));
            });
            eq(true, Contains(log, AppInfo.Version, "测试", "%USERPROFILE%\\x", "other") && !log.Contains(home), "error logged without user name");
            eq(2, log.Split(new[] { " FarSeer V" }, StringSplitOptions.None).Length - 1, "repeated error logged once");
            eq(true, Safety.Last.EndsWith("测试 ArgumentException"), "last error remembered");
            eq(true, Report.Build(Normal(), "", false, "").Contains("最近的意外错误"), "last error in diagnostics");

            var done = new ManualResetEvent(false);
            log = Quiet(() => { Safety.Background(() => { try { throw new NotSupportedException("in background"); } finally { done.Set(); } }); done.WaitOne(); Thread.Sleep(200); });
            eq(true, log.Contains("in background"), "background error logged, process survives");

            // 钩子里出错：不抛给系统，按键原样放行
            log = Quiet(() =>
            {
                using (var rt = new Runtime(Normal()))
                {
                    var hook = typeof(Runtime).GetMethod("OnKeyHook", BindingFlags.NonPublic | BindingFlags.Instance);
                    object result = null; string thrown = null;
                    try { result = hook.Invoke(rt, new object[] { 0, IntPtr.Zero, IntPtr.Zero }); } catch (TargetInvocationException ex) { thrown = ex.InnerException.GetType().Name; } // 空指针
                    eq(null, thrown, "hook error contained"); eq(IntPtr.Zero, result, "key passed on after hook error");
                    eq(true, rt.Diagnostics().Contains("键盘钩子"), "hook error in diagnostics");
                }
            });
            eq(true, log.Contains("键盘钩子"), "hook error logged");

            string name = "FarSeer.Test." + Guid.NewGuid().ToString("N");
            using (Mutex a = Safety.FirstInstance(name)) { eq(true, a != null, "first instance"); eq(null, Safety.FirstInstance(name), "second instance"); }
            using (Mutex a = Safety.FirstInstance(name)) eq(true, a != null, "first again after exit");
            var security = new MutexSecurity(); // 像管理员实例那样，别人打不开
            security.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), MutexRights.FullControl, AccessControlType.Allow));
            bool created;
            using (new Mutex(false, name, out created, security)) eq(null, Safety.FirstInstance(name), "instance we may not open still counts");

            // 真的让一个进程因后台异常退出：必须先善后、写下记录
            string dir = Path.Combine(Path.GetTempPath(), "farseer-crash-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(typeof(StabilityTests).Assembly.Location, "--crash \"" + dir + "\"") { UseShellExecute = false, CreateNoWindow = true }))
                {
                    bool exited = p.WaitForExit(20000);
                    if (!exited) p.Kill();
                    eq("True,1", exited + "," + (exited ? p.ExitCode : -1), "crashing process exits by itself");
                }
                eq("cleaned", File.Exists(Path.Combine(dir, "clean")) ? File.ReadAllText(Path.Combine(dir, "clean")) : "", "clean-up ran");
                eq("界面|程序退出", Told(dir), "user told about both errors");
                eq(true, Contains(File.ReadAllText(Path.Combine(dir, "error.log")), "ui boom", "thread boom"), "both errors logged");
            }
            finally { Directory.Delete(dir, true); }
        }

        private static string Told(string dir)
        {
            string s = File.ReadAllText(Path.Combine(dir, "told"));
            return (s.Contains("继续运行") ? "界面" : "") + "|" + (s.Contains("需要退出") ? "程序退出" : "");
        }

        private static Config Normal() { var c = new Config { Version = 3, Sound = false }; c.Normalize(); return c; }

        /// <summary>在单独的进程里运行：先在界面线程出错（应继续），再在后台线程出错（应善后并退出）。</summary>
        public static void Crash(string dir)
        {
            Safety.LogPath = Path.Combine(dir, "error.log");
            Safety.Tell = s => File.AppendAllText(Path.Combine(dir, "told"), s);
            Safety.Install(() => File.WriteAllText(Path.Combine(dir, "clean"), "cleaned"));
            var timer = new System.Windows.Forms.Timer { Interval = 20 };
            int n = 0;
            timer.Tick += delegate
            {
                if (++n == 1) throw new InvalidOperationException("ui boom");
                timer.Stop();
                new Thread(() => { throw new InvalidOperationException("thread boom"); }).Start();
            };
            timer.Start();
            Application.Run();
        }
    }
}
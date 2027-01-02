using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>意外错误的记录和善后，以及只允许运行一个实例。</summary>
    internal static class Safety
    {
        private const int MaxSize = 64 * 1024;
        private static readonly object gate = new object();
        private static readonly HashSet<string> seen = new HashSet<string>();
        private static bool showing;

        /// <summary>错误记录文件，在程序旁边。只写在本机，不上传。</summary>
        internal static string LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log");
        /// <summary>提示用户。测试时替换，以免弹窗。</summary>
        internal static Action<string> Tell = s => MessageBox.Show(s, "FarSeer 先知", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        /// <summary>本次运行最近一次错误的时间、位置和类型；没有则为 null。</summary>
        public static string Last { get; private set; }

        /// <summary>记下一个意外错误。同一处的同类错误每次运行只写一次。自己不会再抛异常。</summary>
        public static void Log(string where, Exception ex)
        {
            try
            {
                lock (gate)
                {
                    DateTime now = DateTime.Now;
                    Last = now.ToString("HH:mm:ss") + " " + where + " " + ex.GetType().Name;
                    if (!seen.Add(where + ex.GetType().FullName)) return;
                    string text = now.ToString("yyyy-MM-dd HH:mm:ss") + " FarSeer " + AppInfo.Version + " " + where + "\r\n" + ex + "\r\n\r\n";
                    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); // 里面有用户名
                    if (home.Length > 3) text = text.Replace(home, "%USERPROFILE%");
                    var file = new FileInfo(LogPath);
                    if (file.Exists && file.Length > MaxSize) file.Delete();
                    File.AppendAllText(LogPath, text, new UTF8Encoding(false));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { } // 目录不能写时，诊断信息里仍有 Last
        }

        /// <summary>在后台执行。后台线程里没人接住的异常会让整个程序退出，所以在这里接住。</summary>
        public static void Background(Action body)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { body(); }
                catch (Exception ex) { Log("后台任务", ex); }
            });
        }

        /// <summary>
        /// 接管没人处理的异常，要在创建任何窗口之前调用。
        /// 界面上的错误：记下来，继续运行。其他线程的错误：先执行 cleanUp 善后，再退出。
        /// </summary>
        public static void Install(Action cleanUp)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException, false);
            Application.ThreadException += (s, e) =>
            {
                Log("界面", e.Exception);
                if (showing) return; // 定时器可能连续出错，不要叠一堆提示
                showing = true;
                try { Tell("出现意外错误，工具会继续运行：" + e.Exception.Message + "\n\n详细内容在程序旁的 error.log 里，可以附在反馈中。"); }
                finally { showing = false; }
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Log("程序退出", e.ExceptionObject as Exception ?? new Exception("未知错误"));
                // 出错的线程可能正占着锁，换一个线程善后，并限制时间。
                var t = new Thread(() => { try { cleanUp(); } catch (Exception ex) { Log("善后", ex); } }) { IsBackground = true };
                t.Start(); t.Join(8000);
                Tell("工具遇到意外错误，需要退出。\n\n详细内容在程序旁的 error.log 里，可以附在反馈中。");
                Environment.Exit(1);
            };
        }

        /// <summary>取得“只运行一个实例”的标记；已经有实例在运行时返回 null。</summary>
        public static Mutex FirstInstance(string name)
        {
            try
            {
                bool first;
                var m = new Mutex(true, name, out first);
                if (first) return m;
                m.Dispose();
                return null;
            }
            catch (UnauthorizedAccessException) { return null; } // 已有的实例以管理员运行，普通权限打不开它的标记
        }
    }
}
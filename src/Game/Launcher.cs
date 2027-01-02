using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace FarSeer
{
    /// <summary>查找并启动游戏。本工具以管理员运行时，游戏仍以普通权限启动。</summary>
    internal static class Launcher
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb; public string reserved, desktop, title;
            public int x, y, xSize, ySize, xChars, yChars, fill, flags;
            public short show, reserved2; public IntPtr reserved3, stdIn, stdOut, stdErr;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION { public IntPtr process, thread; public int pid, tid; }

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int level, int type, out IntPtr copy);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessWithTokenW(IntPtr token, int logon, string app, StringBuilder commandLine, int flags,
            IntPtr environment, string directory, ref STARTUPINFO startup, out PROCESS_INFORMATION info);

        /// <summary>从游戏自己的注册表项找 War3.exe；找不到返回空字符串。</summary>
        public static string Detect()
        {
            foreach (string key in new[] { @"HKEY_CURRENT_USER\Software", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node" })
            {
                string found = Resolve(Registry.GetValue(key + @"\Blizzard Entertainment\Warcraft III", "InstallPath", null) as string);
                if (found.Length > 0) return found;
            }
            return "";
        }

        /// <summary>
        /// 目录里有 War3.exe 就用它。但若缺少 Game.dll 而上级目录两者都有（例如指向了 YY 子目录），用上级的。
        /// </summary>
        public static string Resolve(string directory)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return "";
                string exe = Path.Combine(directory, "War3.exe");
                if (!File.Exists(Path.Combine(directory, "Game.dll")))
                {
                    DirectoryInfo up = new DirectoryInfo(directory.TrimEnd('\\', '/')).Parent;
                    if (up != null && File.Exists(Path.Combine(up.FullName, "War3.exe")) && File.Exists(Path.Combine(up.FullName, "Game.dll")))
                        exe = Path.Combine(up.FullName, "War3.exe");
                }
                return File.Exists(exe) ? exe : "";
            }
            catch (ArgumentException) { return ""; } // 注册表里的路径含非法字符
        }

        private static Process started; // 由本工具启动的游戏，保留它的句柄

        /// <summary>
        /// 由本工具启动的游戏，返回启动时得到的句柄；不是则返回 0。
        /// 游戏启动后会拒绝别的程序访问它，但启动者在那之前拿到的句柄一直有效，所以不需要管理员。
        /// </summary>
        public static IntPtr HandleOf(int pid)
        {
            Process p = started;
            return p != null && p.Id == pid && !p.HasExited ? p.Handle : IntPtr.Zero;
        }

        /// <summary>启动游戏，返回它的进程号；由系统弹出提示启动时不知道，返回 0。失败抛 Win32Exception。</summary>
        public static int Start(string exe, bool windowed)
        {
            string directory = Path.GetDirectoryName(exe), arguments = windowed ? "-window" : "";
            if (Native.IsElevated(Process.GetCurrentProcess().Id)) return StartAsShellUser(exe, arguments, directory);
            var info = new ProcessStartInfo(exe, arguments) { WorkingDirectory = directory, UseShellExecute = false };
            try { started = Process.Start(info); return started.Id; }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode != 740) throw; // 740：这个程序被设成了必须以管理员运行，改由系统弹出提示
                info.UseShellExecute = true;
                using (Process.Start(info)) { }
                return 0;
            }
        }

        // 借用桌面（资源管理器）的普通权限，避免游戏跟着本工具拿到管理员权限。
        private static int StartAsShellUser(string exe, string arguments, string directory)
        {
            int pid;
            Native.GetWindowThreadProcessId(GetShellWindow(), out pid);
            IntPtr process = Native.OpenProcess(0x0400, false, pid), token = IntPtr.Zero, copy = IntPtr.Zero;
            if (process == IntPtr.Zero) throw new Win32Exception("找不到桌面进程");
            try
            {
                if (!OpenProcessToken(process, 0x0002, out token)) throw new Win32Exception(Marshal.GetLastWin32Error());
                if (!DuplicateTokenEx(token, 0x018B, IntPtr.Zero, 2, 1, out copy)) throw new Win32Exception(Marshal.GetLastWin32Error());
                var startup = new STARTUPINFO { cb = Marshal.SizeOf(typeof(STARTUPINFO)) };
                PROCESS_INFORMATION info;
                if (!CreateProcessWithTokenW(copy, 0, exe, new StringBuilder("\"" + exe + "\" " + arguments), 0, IntPtr.Zero, directory, ref startup, out info))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                Native.CloseHandle(info.thread);
                Native.CloseHandle(info.process);
                return info.pid;
            }
            finally
            {
                if (copy != IntPtr.Zero) Native.CloseHandle(copy);
                if (token != IntPtr.Zero) Native.CloseHandle(token);
                Native.CloseHandle(process);
            }
        }
    }
}

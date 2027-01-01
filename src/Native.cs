using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FarSeer
{
    /// <summary>改键部分用到的 Windows API，不读写其它进程内存，没有网络相关 API。内存相关的只在 GameMemory.cs。</summary>
    internal static class Native
    {
        public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        public const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
        public const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201;
        public const int WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_MOUSEWHEEL = 0x20A;
        public const int WM_XBUTTONDOWN = 0x20B, WM_XBUTTONUP = 0x20C;

        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public int mouseData, flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy, mouseData; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion u; }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        /// <summary>把一个字符直接交给窗口，不经过键盘和输入法。</summary>
        public static bool PostChar(IntPtr hwnd, char c) { return PostMessage(hwnd, 0x102, new IntPtr(c), new IntPtr(1)); }

        /// <summary>
        /// 系统是否因权限不足而禁止向该窗口发送输入。
        /// 用“松开一个不存在的键”（0xE8）试探，对游戏没有任何作用。
        /// </summary>
        public static bool InputBlocked(IntPtr hwnd)
        {
            return !PostMessage(hwnd, 0x101, new IntPtr(0xE8), IntPtr.Zero) && Marshal.GetLastWin32Error() == 5;
        }

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr hwnd, ref POINT pt);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsW(string device, int mode, byte[] devmode);

        /// <summary>主显示器支持的第 i 个显示模式；没有更多时返回 false。</summary>
        public static bool DisplayMode(int i, out System.Drawing.Size size)
        {
            var d = new byte[220];                          // DEVMODEW
            BitConverter.GetBytes((short)220).CopyTo(d, 68); // dmSize
            bool ok = EnumDisplaySettingsW(null, i, d);
            size = new System.Drawing.Size(BitConverter.ToInt32(d, 172), BitConverter.ToInt32(d, 176)); // dmPelsWidth/Height
            return ok;
        }

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT pt);
        [DllImport("user32.dll")]
        public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        public static extern bool ClipCursor(ref RECT rect);
        [DllImport("user32.dll", EntryPoint = "ClipCursor")]
        public static extern bool ClipCursorNone(IntPtr zero);
        [DllImport("kernel32.dll")]
        public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);
        [DllImport("advapi32.dll")]
        public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll")]
        public static extern bool GetTokenInformation(IntPtr token, int cls, out int info, int len, out int ret);

        // 仅查询名称和权限级别，不含内存读写权限。
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public static string ProcessName(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return ProcessNameFromList(pid);
            try
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref n)
                    ? System.IO.Path.GetFileNameWithoutExtension(sb.ToString()) : "";
            }
            finally { CloseHandle(h); }
        }

        // WAR3 会拒绝其它程序打开它的进程，此时从系统进程列表取名称（不需要打开进程）。
        private static string ProcessNameFromList(int pid)
        {
            try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) return p.ProcessName; }
            catch (ArgumentException) { return ""; }         // 进程已退出
            catch (InvalidOperationException) { return ""; } // 进程正在退出
        }

        /// <summary>
        /// 进程是否以管理员身份运行。管理员进程可以打开但读不到令牌；
        /// 连打开都被拒绝的是 WAR3 的自我保护，与权限高低无关，不能当作管理员。
        /// </summary>
        public static bool IsElevated(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                IntPtr token;
                if (!OpenProcessToken(h, 8, out token)) return true;
                try
                {
                    int info, ret;
                    return !GetTokenInformation(token, 20, out info, 4, out ret) || info != 0;
                }
                finally { CloseHandle(token); }
            }
            finally { CloseHandle(h); }
        }
    }
}

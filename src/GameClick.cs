using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace FarSeer
{
    /// <summary>
    /// 点击游戏界面上的一格，而画面里的指针看不出移动。
    /// 游戏只在处理“鼠标移动”消息的那一刻读取指针位置，按下时点的是当时记住的按钮。
    /// 所以把 移动、按下、松开 三条消息连着交给它，处理完立刻把指针放回原处，
    /// 通常赶在游戏画下一帧之前就全部完成。
    /// </summary>
    internal static class GameClick
    {
        private const int WM_LBUTTONUP = 0x202;
        private const int StuckMs = 150; // 指针停在格子上时最多等这么久；游戏卡顿时宁可放弃，也不让指针久留
        /// <summary>每次垫的空消息条数。游戏逐条取完才去画面，约占用它一两毫秒，足够把指针放回去。</summary>
        internal static int Filler = 400;

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SendNotifyMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hwnd, int msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")]
        private static extern bool PhysicalToLogicalPointForPerMonitorDPI(IntPtr hwnd, ref Native.POINT p);

        /// <summary>点击 target 后回到 old（都是屏幕坐标）。成功返回 null，否则返回原因。</summary>
        /// <param name="place">把指针放到指定位置，返回是否确实到位。</param>
        /// <param name="stays">指针是否仍在指定位置。</param>
        public static string At(IntPtr hwnd, Native.POINT target, Native.POINT old, Func<Native.POINT, bool> place, Func<Native.POINT, bool> stays)
        {
            // 先等到游戏开始处理消息：既让指针停留最短，也避免在游戏卡住（如读图）时积压点击。
            Hold(hwnd);
            if (!Wait(hwnd, 300)) return "游戏没有响应";
            try
            {
                IntPtr at = ClientPoint(hwnd, target);
                bool placed = false;
                for (int i = 0; i < 8 && !placed; i++)
                {
                    if (!place(target)) { Thread.Sleep(1); continue; }
                    if (!SendNotifyMessage(hwnd, Native.WM_MOUSEMOVE, IntPtr.Zero, at)) return "游戏拒绝接收，错误 " + Marshal.GetLastWin32Error();
                    if (!Wait(hwnd, StuckMs)) return "游戏没有响应";
                    placed = stays(target); // 手正在快速移动时可能被带偏；没偏才说明游戏读到的是这一格
                }
                if (!placed) return "指针未到位"; // 宁可不点，也不点错
                SendNotifyMessage(hwnd, Native.WM_LBUTTONDOWN, new IntPtr(1), at);
                SendNotifyMessage(hwnd, WM_LBUTTONUP, IntPtr.Zero, at);
                Hold(hwnd);
                // 超时也不影响这次点击：三条消息已按顺序排好，游戏恢复后先处理点击，再处理放回。
                return Wait(hwnd, StuckMs) ? null : "游戏处理超时";
            }
            finally
            {
                for (int i = 0; i < 8 && !place(old); i++) Thread.Sleep(1);
                SendNotifyMessage(hwnd, Native.WM_MOUSEMOVE, IntPtr.Zero, ClientPoint(hwnd, old));
            }
        }

        /// <summary>垫一串没有作用的空消息（WM_NULL），让游戏在这一轮消息处理里多留一会儿。</summary>
        private static void Hold(IntPtr hwnd) { for (int i = 0; i < Filler; i++) PostMessage(hwnd, 0, IntPtr.Zero, IntPtr.Zero); }

        /// <summary>等游戏处理完之前发给它的消息。</summary>
        private static bool Wait(IntPtr hwnd, uint ms)
        {
            IntPtr r;
            return SendMessageTimeout(hwnd, 0, IntPtr.Zero, IntPtr.Zero, 2, ms, out r) != IntPtr.Zero;
        }

        /// <summary>换算成消息里的窗口内坐标。系统缩放不是 100% 时，老游戏看到的坐标和实际像素不同。</summary>
        private static IntPtr ClientPoint(IntPtr hwnd, Native.POINT p)
        {
            var origin = new Native.POINT();
            Native.ClientToScreen(hwnd, ref origin);
            PhysicalToLogicalPointForPerMonitorDPI(hwnd, ref origin);
            PhysicalToLogicalPointForPerMonitorDPI(hwnd, ref p);
            return new IntPtr(((p.Y - origin.Y) << 16) | ((p.X - origin.X) & 0xFFFF));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>
    /// 不可见的替身窗口，取消息和认按钮的顺序与 Game.dll 1.27a 相同（0x1532B0、0xB7F40、0xB7FD0）。
    /// 指针位置是模拟的，不移动真实鼠标，也不抢焦点。
    /// </summary>
    internal sealed class FakePump : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MSG { public IntPtr hwnd; public int msg; public IntPtr w, l; public int time; public Native.POINT pt; public int extra; }
        [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG m, IntPtr h, int a, int b, int remove);
        [DllImport("user32.dll")] private static extern int GetMessage(out MSG m, IntPtr h, int a, int b);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public readonly List<string> Clicks = new List<string>();
        public int Frames, EventFrames, PolledFrames; // 总帧数、画面里指针停在按钮上的帧数（按事件画 / 按实时位置画）
        public volatile bool Stop, Freeze, Frozen; // Frozen：确实已经卡住
        public int PlaceUs = 200;
        private long cursor;
        private readonly Queue<int[]> ring = new Queue<int[]>();
        private int hover = -1, pressed = -1, drawnX, drawnY;

        public FakePump() { CreateHandle(new CreateParams { Style = unchecked((int)0x80000000), Width = 1000, Height = 750 }); }

        // 按钮：y 600 以上 6 列 3 行
        public static Native.POINT Button(int i) { return new Native.POINT { X = 500 + i % 6 * 80, Y = 610 + i / 6 * 45 }; }
        private static int Hit(int x, int y)
        {
            for (int i = 0; i < 18; i++) { var b = Button(i); if (Math.Abs(b.X - x) < 20 && Math.Abs(b.Y - y) < 20) return i; }
            return -1;
        }

        public bool Place(Native.POINT p)
        {
            for (long end = Stopwatch.GetTimestamp() + Stopwatch.Frequency * PlaceUs / 1000000; Stopwatch.GetTimestamp() < end; ) { } // 移动真实指针要经过各程序的钩子
            Interlocked.Exchange(ref cursor, ((long)p.Y << 32) | (uint)p.X);
            PostMessage(Handle, 0x200, IntPtr.Zero, IntPtr.Zero); // 系统随后也会产生一条普通的移动消息
            return true;
        }

        protected override void WndProc(ref Message m)
        {
            int l = unchecked((int)m.LParam.ToInt64());
            long c = Interlocked.Read(ref cursor);
            if (m.Msg == 0x200) ring.Enqueue(new[] { 0x200, (int)c, (int)(c >> 32) }); // 移动：读实时位置，不看消息
            else if (m.Msg == 0x201 || m.Msg == 0x202) ring.Enqueue(new[] { m.Msg, (short)l, l >> 16 });
            else base.WndProc(ref m);
        }

        private bool Next()
        {
            MSG m;
            if (ring.Count == 0) { bool any = PeekMessage(out m, IntPtr.Zero, 0, 0, 0);
                while (ring.Count == 0 && any)
                {
                    GetMessage(out m, IntPtr.Zero, 0, 0);
                    if (ring.Count > 0) break; // 游戏在这里也会丢下刚取到的消息
                    DispatchMessage(ref m);
                    if (ring.Count == 0) any = PeekMessage(out m, IntPtr.Zero, 0, 0, 0);
                } }
            return ring.Count > 0;
        }

        public void Run(int frameMs)
        {
            while (!Stop)
            {
                while (Next())
                {
                    int[] e = ring.Dequeue();
                    int at = Hit(e[1], e[2]);
                    if (e[0] == 0x200) { hover = at; drawnX = e[1]; drawnY = e[2]; }
                    else if (e[0] == 0x201) { pressed = hover; if (hover < 0 || at != hover) lock (Clicks) Clicks.Add("MISS"); }
                    else { if (pressed >= 0 && hover == pressed && at == hover) lock (Clicks) Clicks.Add(hover.ToString()); pressed = -1; }
                }
                long c = Interlocked.Read(ref cursor);
                Frames++;
                if (Hit(drawnX, drawnY) >= 0) EventFrames++;
                if (Hit((int)c, (int)(c >> 32)) >= 0) PolledFrames++;
                Thread.Sleep(frameMs);
                while (Freeze && !Stop) { Frozen = true; Thread.Sleep(5); }
                Frozen = false;
            }
            DestroyHandle();
        }
    }

    internal static class ClickTests
    {
        public static void Run(Action<object, object, string> eq)
        {
            FakePump pump = null;
            var ready = new ManualResetEvent(false);
            var t = new Thread(() => { pump = new FakePump(); ready.Set(); pump.Run(12); }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne();

            var world = new Native.POINT { X = 200, Y = 200 };
            pump.Place(world); Thread.Sleep(50);
            var want = new List<string>(); var errors = new List<string>(); var rnd = new Random(7);
            var spent = new Stopwatch();
            const int n = 300;
            for (int i = 0; i < n; i++)
            {
                want.Add((i % 18).ToString());
                spent.Start();
                string e = GameClick.At(pump.Handle, FakePump.Button(i % 18), world, pump.Place, p => true);
                spent.Stop();
                if (e != null) errors.Add(e);
                Thread.Sleep(rnd.Next(0, 12));
            }
            Thread.Sleep(60);
            eq("", string.Join(",", errors), "click: no errors");
            lock (pump.Clicks) eq(string.Join(" ", want), string.Join(" ", pump.Clicks), "click: every click hits its own button, in order");
            Console.WriteLine("clicks " + n + ", avg " + (spent.ElapsedMilliseconds / (double)n).ToString("0.0") + "ms, frames " + pump.Frames
                + ", pointer seen on a button: by event " + pump.EventFrames + ", by position " + pump.PolledFrames);
            if (Environment.GetEnvironmentVariable("CI") == "true") Console.WriteLine("SKIP 指针停留帧数：自动构建的机器时快时慢，只在本机检查");
            else eq(true, pump.EventFrames <= n / 20 && pump.PolledFrames <= n / 20, "click: pointer practically never drawn on a button");

            // 游戏卡住时不点击，恢复后也不会补点
            pump.Freeze = true; eq(true, SpinWait.SpinUntil(() => pump.Frozen, 5000), "click: stand-in frozen"); pump.Clicks.Clear();
            eq("游戏没有响应", GameClick.At(pump.Handle, FakePump.Button(3), world, pump.Place, p => true), "click: frozen game");
            pump.Freeze = false; SpinWait.SpinUntil(() => !pump.Frozen, 5000); Thread.Sleep(80);
            lock (pump.Clicks) eq(0, pump.Clicks.Count, "click: nothing fires after the game recovers");
            bool sent = false;
            eq("指针未到位", GameClick.At(pump.Handle, FakePump.Button(3), world, p => { sent = true; return false; }, p => true), "click: pointer not in place");
            Thread.Sleep(50);
            lock (pump.Clicks) eq(true, sent && pump.Clicks.Count == 0, "click: not clicked when pointer is off");
            // 前两次都被手带偏：不得点击，第三次稳住后只点一次，且点对
            int tries = 0;
            eq(null, GameClick.At(pump.Handle, FakePump.Button(5), world, p => pump.Place(p.Y > 600 && ++tries < 3 ? FakePump.Button(9) : p), p => tries >= 3), "click: retries when shaken");
            Thread.Sleep(50);
            lock (pump.Clicks) eq("5", string.Join(" ", pump.Clicks), "click: shaken pointer clicks the right button once");

            // 放回时前两次没成功：必须继续放，直到到位
            int back = 0;
            GameClick.At(pump.Handle, FakePump.Button(5), world, p => p.Y > 600 ? pump.Place(p) : ++back >= 3 && pump.Place(p), p => true);
            eq(3, back, "click: keeps putting the pointer back until it is there");

            // 点下之前游戏卡住：指针很快放回，不会停在格子上等
            Thread.Sleep(50);
            pump.Freeze = false;
            var stay = new Stopwatch(); long stayed = -1;
            GameClick.At(pump.Handle, FakePump.Button(5), world, p =>
            {
                if (p.Y > 600) { pump.Freeze = true; SpinWait.SpinUntil(() => pump.Frozen, 5000); stay.Restart(); }
                else if (stayed < 0) stayed = stay.ElapsedMilliseconds;
                return pump.Place(p);
            }, p => true);
            pump.Freeze = false; SpinWait.SpinUntil(() => !pump.Frozen, 5000);
            eq(true, stayed >= 0 && stayed < 600, "click: pointer leaves the button soon when the game stalls: " + stayed + "ms");
            Stale(eq);
            pump.Stop = true; t.Join(1000);
        }

        /// <summary>直接把移动事件交给鼠标钩子，检查刚放回指针时哪些被丢弃。不移动真实鼠标。</summary>
        private static void Stale(Action<object, object, string> eq)
        {
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Instance;
            var c = new Config { Version = 3, Sound = false }; c.Normalize();
            using (var rt = new Runtime(c))
            {
                Action<string, object> set = (name, v) => typeof(Runtime).GetField(name, any).SetValue(rt, v);
                var hook = typeof(Runtime).GetMethod("OnMouseHook", any);
                Func<int, int, int, int, bool> dropped = (x, y, flags, extra) =>
                {
                    var m = new Native.MSLLHOOKSTRUCT { pt = new Native.POINT { X = x, Y = y }, flags = flags, dwExtraInfo = new IntPtr(extra) };
                    IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf(m));
                    try { Marshal.StructureToPtr(m, p, false); return (IntPtr)hook.Invoke(rt, new object[] { 0, new IntPtr(Native.WM_MOUSEMOVE), p }) == new IntPtr(1); }
                    finally { Marshal.FreeHGlobal(p); }
                };
                set("active", true);
                set("clickedAt", new Native.POINT { X = 3200, Y = 1900 }); set("cameFrom", new Native.POINT { X = 1500, Y = 900 });
                eq(false, dropped(3210, 1905, 0, 0), "stale: hand may go anywhere long after a click");
                set("staleUntil", long.MaxValue);
                eq(true, dropped(3210, 1905, 0, 0), "stale: late move from the cell is dropped");
                eq(false, dropped(1512, 893, 0, 0), "stale: normal hand move passes right after a click");
                eq(false, dropped(3200, 1900, 1, 0), "stale: own SetCursorPos passes");
                set("cameFrom", new Native.POINT { X = 3190, Y = 1890 });
                eq(false, dropped(3170, 1880, 0, 0), "stale: pointer already near the cell can move away");
                set("suppressMove", true);
                eq(true, dropped(1512, 893, 0, 0), "stale: all hand moves blocked during the click");
                set("active", false);
                eq(false, dropped(3210, 1905, 0, 0), "stale: nothing is dropped outside the game");
            }
        }
    }
}

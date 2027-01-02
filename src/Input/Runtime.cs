using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>连接系统与引擎：键鼠钩子、模拟输入、血条、锁定鼠标。</summary>
    public sealed class Runtime : IActions, IDisposable
    {
        // 标记自己发出的输入，避免再次被自己处理。
        private static readonly IntPtr Tag = new IntPtr(0x57334B48);
        private const int SettleMs = 35; // 两格滚轮之间的间隔
        private const int StaleMs = 80; // 放回指针后，继续留意迟到的手部移动的时间
        private const int VkMask = 0xE8; // 未分配的键，防止单独的 Alt 激活窗口菜单
        private const int VkAllyBar = 0xDB, VkEnemyBar = 0xDD;
        private static readonly int[] ModVks = { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 };

        public readonly Engine Engine;
        public event Action<bool> Toggled;
        /// <summary>校准时记录的鼠标位置（占游戏画面宽高的比例）。</summary>
        public event Action<double, double> Calibrated;
        /// <summary>要切换到的方案名；null 表示下一个。</summary>
        public event Action<string> ProfileRequested;
        /// <summary>按住 Ctrl 滚动滚轮的格数，向前为正。</summary>
        public event Action<int> HeightRequested;
        /// <summary>现在能不能调节视野高度。不能时 Ctrl+滚轮原样交给游戏。</summary>
        public Func<bool> HeightReady = () => true;

        private readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
        private readonly ManualResetEvent ready = new ManualResetEvent(false);
        private readonly Native.HookProc keyProc, mouseProc; // 保持引用，防止被回收
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private Thread hookThread, sendThread;
        private ApplicationContext context;
        private SynchronizationContext hookSync;
        private Exception startError;
        private IntPtr keyHook, mouseHook;

        private IntPtr lastForeground, gameWindow, lastGame;
        private volatile bool active, suppressMove, gameElevated;
        private bool lastMinimized;
        private Native.POINT clickedAt, cameFrom; // 最近一次点击的格子和指针原位置，在 staleUntil 之前写好
        private long staleUntil;
        internal Func<IntPtr> Foreground = Native.GetForegroundWindow; // 测试时替换
        private bool allyHeld, enemyHeld, clipped;
        private bool rehook, pausedWarned, toggleWasDown;
        private bool awaitingToggleUp; // 代为切换时总开关还按着，等它松开
        private int keyEvents, pausedPresses; // 本次进入游戏后的次数，只计数，不记是什么键
        private long lastKeyEvent = -10000;
        private int wheelRest; // 高精度滚轮不足一格的部分

        // 诊断记录：只在内存中保留最近 60 条动作结果，不写文件；用户点按钮才会复制出来。
        private readonly Queue<string> diag = new Queue<string>();
        private void Note(string s)
        {
            lock (diag)
            {
                diag.Enqueue(clock.ElapsedMilliseconds + "ms " + s);
                while (diag.Count > 60) diag.Dequeue();
            }
        }
        private void Fail(string where, Exception ex) { Note("异常：" + where + " " + ex.GetType().Name); Safety.Log(where, ex); }
        public string Diagnostics() { lock (diag) return string.Join("\r\n", diag.ToArray()); }

        public Runtime(Config config)
        {
            Engine = new Engine(config, this);
            keyProc = OnKeyHook;
            mouseProc = OnMouseHook;
        }

        public bool GameActive { get { return active; } }
        /// <summary>键盘和鼠标钩子都装上了。</summary>
        public bool HooksReady { get { return keyHook != IntPtr.Zero && mouseHook != IntPtr.Zero; } }
        /// <summary>最近一次出现在前台的游戏窗口，没有则为 0。</summary>
        public IntPtr GameWindow { get { return lastGame; } }
        /// <summary>游戏权限高于本工具，此时系统会阻止改键。</summary>
        public bool NeedsAdmin { get { return gameElevated; } }

        public void Start()
        {
            hookThread = new Thread(HookLoop) { IsBackground = true, Name = "hooks" };
            hookThread.SetApartmentState(ApartmentState.STA);
            hookThread.Start();
            sendThread = new Thread(SendLoop) { IsBackground = true, Name = "sender", Priority = ThreadPriority.Highest }; // 平时都在等待，只为及时放回指针
            sendThread.Start();
            ready.WaitOne();
            if (startError != null) throw startError;
        }

        public void Dispose()
        {
            if (hookSync != null)
            {
                hookSync.Post(delegate { context.ExitThread(); }, null);
                if (!hookThread.Join(2000)) ReleaseAll(); // 钩子线程没有响应，代它松开按键
                hookSync = null;
            }
            if (!queue.IsAddingCompleted) queue.CompleteAdding();
            if (sendThread != null) sendThread.Join(2000);
        }

        // ---------- 钩子线程 ----------

        private void HookLoop()
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                hookSync = SynchronizationContext.Current;
                context = new ApplicationContext();
                InstallHooks();
            }
            catch (Exception ex)
            {
                RemoveHooks();
                startError = ex; hookSync = null; ready.Set();
                return;
            }
            var timer = new System.Windows.Forms.Timer { Interval = 50 };
            timer.Tick += delegate { try { Tick(); } catch (Exception ex) { Fail("定时检查", ex); } };
            timer.Start();
            ready.Set();
            try { Application.Run(context); }
            finally
            {
                timer.Dispose();
                RemoveHooks();
                ReleaseAll();
            }
        }

        private void InstallHooks()
        {
            IntPtr mod = Native.GetModuleHandle(null);
            keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, keyProc, mod, 0);
            if (keyHook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, mod, 0);
            if (mouseHook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        private void RemoveHooks()
        {
            if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook);
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            keyHook = mouseHook = IntPtr.Zero;
        }

        /// <summary>重装钩子，使自己排在最前。后装的钩子先收到按键，可能不再往下传。</summary>
        private void Rehook()
        {
            RemoveHooks();
            try { InstallHooks(); }
            catch (Win32Exception ex) { RemoveHooks(); Note("重装钩子失败：" + ex.Message); }
        }

        /// <summary>
        /// 兜底：被钩子正常拦下的键不会出现在系统按键状态里。
        /// 所以这里能看到总开关被按下、而钩子近期没收到任何按键，就说明钩子被抢或失效了。
        /// </summary>
        private void CheckMissedToggle()
        {
            int vk = Engine.ToggleVk;
            if (!active || vk == 0) return;
            int state = Native.GetAsyncKeyState(vk);
            bool down = state < 0;
            bool pressed = !toggleWasDown && (down || (state & 1) != 0); // 只认“松开到按下”的瞬间
            toggleWasDown = down;
            // 重装钩子的瞬间刚好松开时，钩子收不到松开事件；不补上的话，下一次按下会被当成长按而忽略。
            if (awaitingToggleUp && !down) { awaitingToggleUp = false; Engine.OnKey(vk, false, clock.ElapsedMilliseconds); }
            if (!pressed) return;
            if (clock.ElapsedMilliseconds - lastKeyEvent < 300) return;
            if (!Engine.IsToggle(vk, Native.GetAsyncKeyState(0x11) < 0, Native.GetAsyncKeyState(0x12) < 0, Native.GetAsyncKeyState(0x10) < 0)) return;
            Note("钩子没收到总开关键，已重装钩子并代为切换");
            Rehook();
            Engine.Activated(ModifiersDown(), false);
            awaitingToggleUp = Native.GetAsyncKeyState(vk) < 0;
            Engine.ToggleBypassed(vk, awaitingToggleUp);
        }

        private static List<int> ModifiersDown()
        {
            var down = new List<int>();
            foreach (int vk in ModVks) if (Native.GetAsyncKeyState(vk) < 0) down.Add(vk);
            return down;
        }

        private void Tick()
        {
            RefreshActive();
            if (rehook) { rehook = false; Rehook(); }
            CheckMissedToggle();
            UpdateBars();
            UpdateClip();
        }

        private void RefreshActive()
        {
            IntPtr fg = Foreground();
            // 全屏游戏最小化后，几秒内系统仍可能把它当作前台。此时人已经离开游戏，不能再拦按键。
            bool minimized = fg != IntPtr.Zero && Native.IsIconic(fg);
            if (fg == lastForeground && minimized == lastMinimized) return;
            lastForeground = fg; lastMinimized = minimized;

            int pid = 0;
            bool isGame = false;
            if (fg != IntPtr.Zero && !minimized)
            {
                Native.GetWindowThreadProcessId(fg, out pid);
                string name = Native.ProcessName(pid);
                foreach (string p in Engine.Config.ProcessNames)
                    if (string.Equals(p, name, StringComparison.OrdinalIgnoreCase)) isGame = true;
            }
            if (isGame)
            {
                gameWindow = fg;
                gameElevated = Native.InputBlocked(fg);
                Native.RECT area; ClientArea(fg, out area);
                Note("识别到游戏 窗口=" + fg + " 新窗口=" + (fg != lastGame) + " 画面=" + area.Left + "," + area.Top + "-" + area.Right + "," + area.Bottom
                    + " 权限不足=" + gameElevated);
                Engine.Activated(ModifiersDown(), fg != lastGame);
                toggleWasDown = Native.GetAsyncKeyState(Engine.ToggleVk) < 0; // 同时清掉进入游戏之前残留的“按过”标记
                keyEvents = pausedPresses = 0; pausedWarned = false; rehook = true;
                lastGame = fg;
                active = true;
            }
            else if (active)
            {
                active = false;
                Note("离开游戏 改键=" + (Engine.On ? "开" : "暂停") + " 聊天=" + Engine.Chat + " 收到键盘事件=" + keyEvents + " 次，暂停时按下绑定键=" + pausedPresses + " 次");
                Engine.Deactivated();
                ReleaseAll();
            }
        }

        // 钩子里的异常不能抛回给系统，否则整个程序会退出；出错时把按键原样交给游戏。
        private IntPtr OnKeyHook(int code, IntPtr wParam, IntPtr lParam)
        {
            try { return KeyEvent(code, wParam, lParam); }
            catch (Exception ex) { Fail("键盘钩子", ex); return Native.CallNextHookEx(keyHook, code, wParam, lParam); }
        }

        private IntPtr OnMouseHook(int code, IntPtr wParam, IntPtr lParam)
        {
            try { return MouseEvent(code, wParam, lParam); }
            catch (Exception ex) { Fail("鼠标钩子", ex); return Native.CallNextHookEx(mouseHook, code, wParam, lParam); }
        }

        private IntPtr KeyEvent(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                if (k.dwExtraInfo != Tag)
                {
                    RefreshActive();
                    if (active)
                    {
                        keyEvents++;
                        lastKeyEvent = clock.ElapsedMilliseconds;
                        int msg = wParam.ToInt32();
                        bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                        if (!down && k.vkCode == Engine.ToggleVk) awaitingToggleUp = false;
                        // 真实松开 [ 或 ] 会让游戏取消显示，标记后由定时器重新按住。
                        if (!down && k.vkCode == VkAllyBar) allyHeld = false;
                        if (!down && k.vkCode == VkEnemyBar) enemyHeld = false;
                        if (Engine.OnKey(k.vkCode, down, clock.ElapsedMilliseconds)) return new IntPtr(1);
                        // 打开聊天框之前先松开血条键，以免输入一串 [。
                        if (Engine.Chat) UpdateBars();
                    }
                }
            }
            return Native.CallNextHookEx(keyHook, code, wParam, lParam);
        }

        private IntPtr MouseEvent(int code, IntPtr wParam, IntPtr lParam)
        {
            int msg = wParam.ToInt32();
            bool move = msg == Native.WM_MOUSEMOVE;
            bool block = suppressMove; // 必须先读它，再读 staleUntil：发送线程是反过来写的，这样中间没有空当
            bool settling = move && !block && clock.ElapsedMilliseconds < Interlocked.Read(ref staleUntil);
            if (code >= 0 && active && (!move || block || settling))
            {
                var m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                bool injected = (m.flags & 1) != 0;
                if (move)
                {
                    // 点击技能格的几十毫秒内忽略手的移动，防止点偏。
                    // 刚放回时只丢弃迟到的移动：它是指针还在格子上时产生的，放行会把指针又带回格子旁边。
                    // 系统自己产生的定位事件（SetCursorPos）没有附加标记，必须放行。
                    bool hand = !injected || (m.dwExtraInfo != IntPtr.Zero && m.dwExtraInfo != Tag);
                    if (hand && (block || IsStale(m.pt, clickedAt, cameFrom))) return new IntPtr(1);
                }
                else if (m.dwExtraInfo == Tag) { } // 自己发的，放行
                else if (msg == Native.WM_MOUSEWHEEL)
                {
                    if (Engine.Config.ViewHeightOn && HeightReady() && (Engine.IsModDown(0xA2) || Engine.IsModDown(0xA3)))
                    {
                        // 没开启滚轮调节时也要拦下：交给游戏的话，它自带的滚轮缩放仍会动镜头。
                        if (Engine.Config.ViewWheel) WheelHeight(m.mouseData >> 16);
                        return new IntPtr(1);
                    }
                }
                else
                {
                    int vk = 0; bool down = false;
                    if (msg == Native.WM_LBUTTONDOWN) Engine.LeftClicked();
                    else if (msg == Native.WM_MBUTTONDOWN || msg == Native.WM_MBUTTONUP)
                    { vk = 4; down = msg == Native.WM_MBUTTONDOWN; }
                    else if (msg == Native.WM_XBUTTONDOWN || msg == Native.WM_XBUTTONUP)
                    { vk = (m.mouseData >> 16) == 1 ? 5 : 6; down = msg == Native.WM_XBUTTONDOWN; }
                    if (vk != 0 && Engine.OnKey(vk, down, clock.ElapsedMilliseconds)) return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        }

        private void WheelHeight(int delta)
        {
            wheelRest += delta;
            int notches = wheelRest / 120;
            wheelRest -= notches * 120;
            var h = HeightRequested;
            if (notches != 0 && h != null) Safety.Background(() => h(notches));
        }

        /// <summary>
        /// 让游戏重新读取视野高度：拉近一档，再拉远到最远档，镜头会平滑移到新高度。
        /// 游戏每条滚轮消息只动一档，共 0-5 档；已在最远档时继续拉远没有作用。
        /// </summary>
        public void NudgeZoom()
        {
            Enqueue(delegate
            {
                WithoutMods(true, delegate
                {
                    // 必须隔开：发得太快时系统会把几格合并成一条消息，游戏就少动几档。
                    for (int i = 0; i < 7 && StillInGame(); i++)
                    {
                        SendMouse(0x0800, i == 0 ? 120 : -120);
                        Thread.Sleep(SettleMs);
                    }
                });
                Note("已让镜头移到新高度");
            });
        }

        private void UpdateBars()
        {
            bool ally = false, enemy = false;
            if (active) Engine.WantBars(out ally, out enemy);
            SetBar(VkAllyBar, ally, ref allyHeld);
            SetBar(VkEnemyBar, enemy, ref enemyHeld);
        }

        private void SetBar(int vk, bool want, ref bool held)
        {
            if (want == held) return;
            // 等手松开 Ctrl/Alt 再按住，否则游戏收到的是组合键。
            if (want) for (int i = 2; i < 6; i++) if (Engine.IsModDown(ModVks[i])) return;
            SendKey(vk, want);
            held = want;
        }

        private void UpdateClip()
        {
            Native.RECT r;
            if (active && Engine.Config.LockMouse && !Native.IsIconic(gameWindow) && ClientArea(gameWindow, out r))
            {
                Native.ClipCursor(ref r);
                clipped = true;
            }
            else ReleaseClip();
        }

        private void ReleaseClip()
        {
            if (!clipped) return;
            Native.ClipCursorNone(IntPtr.Zero);
            clipped = false;
        }

        private void ReleaseAll()
        {
            if (allyHeld) { SendKey(VkAllyBar, false); allyHeld = false; }
            if (enemyHeld) { SendKey(VkEnemyBar, false); enemyHeld = false; }
            ReleaseClip();
        }

        // ---------- 发送线程 ----------

        private void SendLoop()
        {
            while (!queue.IsCompleted)
            {
                // 刚点完的一小段时间里每隔两毫秒看一眼指针；有新的按键时立即处理，不用等。
                bool settling = clock.ElapsedMilliseconds < Interlocked.Read(ref staleUntil);
                Action job;
                if (!queue.TryTake(out job, settling ? 2 : Timeout.Infinite))
                {
                    try { BringBack(); } catch (Exception ex) { Fail("放回指针", ex); }
                    continue;
                }
                // 排队期间可能已切出游戏，此时绝不能向其它窗口发送输入。
                if (!StillInGame()) { Note("跳过：游戏不在前台"); continue; }
                try { job(); }
                catch (Exception ex) { Fail("模拟输入", ex); }
                finally { suppressMove = false; }
            }
        }

        private bool StillInGame() { return active && Native.GetForegroundWindow() == gameWindow && !Native.IsIconic(gameWindow); }

        private void Enqueue(Action job)
        {
            if (queue.IsAddingCompleted) return;
            if (queue.Count < 4) queue.Add(job); else Note("跳过：按得太快，队列已满");
        }

        void IActions.ClickCell(int cell, bool releaseShift, bool smart)
        {
            Enqueue(delegate
            {
                if (Native.GetAsyncKeyState(1) < 0) { Note("跳过：左键正按着"); return; } // 正在框选，不打断
                WithoutMods(releaseShift, delegate { if (ClickAt(cell) && smart) SmartClick(); });
            });
        }

        // 包裹栏同样用点击触发，不依赖小键盘和 NumLock。
        void IActions.UseItem(int slot, bool releaseShift, bool smart) { ((IActions)this).ClickCell(12 + slot, releaseShift, smart); }

        void IActions.NextProfile() { ((IActions)this).UseProfile(null); }

        void IActions.UseProfile(string name)
        {
            var h = ProfileRequested;
            if (h != null) Safety.Background(() => h(name));
        }

        void IActions.TypeCheat()
        {
            Enqueue(delegate
            {
                Engine.Typing = true;
                try
                {
                    Thread.Sleep(120); // 等血条键松开
                    WithoutMods(true, delegate
                    {
                        // 中途切出游戏就停止，绝不把文字打到其它窗口。
                        if (!TypeKey(0x0D)) return;
                        Thread.Sleep(120); // 等聊天框打开
                        foreach (char ch in "iseedeadpeople")
                        {
                            if (!StillInGame()) return;
                            Native.PostChar(gameWindow, ch); // 直接给字符，中文输入法状态下也不会被截走
                            Thread.Sleep(15);
                        }
                        TypeKey(0x0D);
                        Note("已输入全图秘籍");
                    });
                }
                finally { Engine.Typing = false; }
            });
        }

        private bool TypeKey(int vk)
        {
            if (!StillInGame()) return false;
            SendKey(vk, true);
            Thread.Sleep(15);
            SendKey(vk, false);
            Thread.Sleep(15);
            return true;
        }

        /// <summary>智能施法：在鼠标当前位置点左键确认目标。</summary>
        private void SmartClick()
        {
            int delay = Engine.Config.ClickDelayMs;
            Thread.Sleep(delay); // 等游戏看到鼠标已经回到战场
            Native.POINT p; Native.RECT r;
            if (!StillInGame() || !Native.GetCursorPos(out p) || !ClientArea(gameWindow, out r)) return;
            if (Native.GetAsyncKeyState(1) < 0) { Note("智能施法跳过：左键正按着"); return; }
            if (!IsTargetArea((p.X - r.Left) / (double)(r.Right - r.Left), (p.Y - r.Top) / (double)(r.Bottom - r.Top)))
            {
                Note("智能施法跳过：鼠标在操作面板上");
                return;
            }
            uint sent = SendMouse(0x0002);
            Thread.Sleep(delay);
            sent += SendMouse(0x0004);
            Note("智能施法 位置=" + p.X + "," + p.Y + " 发送=" + sent + "/2");
        }

        /// <summary>该位置（占画面比例）能否作为施法目标：战场或左下角小地图，不含操作面板和顶栏。</summary>
        public static bool IsTargetArea(double fx, double fy)
        {
            if (fx < 0 || fx > 1 || fy < 0.03 || fy > 1) return false;
            return fy < 0.78 || fx < 0.2;
        }

        void IActions.PreviewCells()
        {
            Enqueue(delegate
            {
                Native.POINT old;
                if (!Native.GetCursorPos(out old)) return;
                for (int i = 0; i < 18 && StillInGame(); i++)
                {
                    Native.POINT p;
                    if (!CellPoint(i, out p)) break;
                    Native.SetCursorPos(p.X, p.Y);
                    Thread.Sleep(350);
                }
                Native.SetCursorPos(old.X, old.Y);
            });
        }

        void IActions.CalibrationPoint()
        {
            Native.RECT r; Native.POINT p;
            if (!ClientArea(gameWindow, out r) || !Native.GetCursorPos(out p)) return;
            double x = (p.X - r.Left) / (double)(r.Right - r.Left);
            double y = (p.Y - r.Top) / (double)(r.Bottom - r.Top);
            var h = Calibrated;
            if (h != null) Safety.Background(() => h(x, y));
        }

        void IActions.IgnoredWhilePaused()
        {
            pausedPresses++;
            if (pausedWarned || !Engine.Config.Sound) return;
            pausedWarned = true; // 每次进入游戏只提醒一次
            Safety.Background(delegate { Console.Beep(500, 90); Thread.Sleep(60); Console.Beep(500, 90); });
        }

        void IActions.StateChanged(bool on)
        {
            Note(on ? "改键开启" : "改键暂停");
            var h = Toggled;
            bool sound = Engine.Config.Sound;
            Safety.Background(delegate
            {
                if (h != null) h(on);
                if (sound) Console.Beep(on ? 1200 : 500, 90);
            });
        }

        private bool ClickAt(int cell)
        {
            Native.POINT target, old;
            string error;
            suppressMove = true;
            try
            {
                Thread.Sleep(2); // 让开始屏蔽之前已在途中的手部移动先生效，再记下原位置
                BringBack(); // 连着按键时，别把上一次被带偏的位置当成原位置
                if (!StillInGame() || !CellPoint(cell, out target) || !Native.GetCursorPos(out old)) return false;
                error = GameClick.At(gameWindow, target, old, Place, IsAt);
                Note((error == null ? "点击第 " + cell + " 格" : "跳过：第 " + cell + " 格 " + error) + " 位置=" + target.X + "," + target.Y);
                clickedAt = target; cameFrom = old;
                Interlocked.Exchange(ref staleUntil, clock.ElapsedMilliseconds + StaleMs);
            }
            finally { suppressMove = false; }

            // 智能施法接着要用指针位置，先确认一次；之后由发送线程继续留意。
            Thread.Sleep(2);
            BringBack();
            return error == null;
        }

        /// <summary>系统太忙时移动可能绕过钩子，把刚放回的指针又带到格子旁边；发现就再放回去。只在发送线程调用。</summary>
        private void BringBack()
        {
            Native.POINT now;
            if (clock.ElapsedMilliseconds >= Interlocked.Read(ref staleUntil) || !StillInGame()) return;
            if (!Native.GetCursorPos(out now) || !IsStale(now, clickedAt, cameFrom)) return;
            Note("指针被带回格子旁 " + now.X + "," + now.Y + "，再次放回" + (Place(cameFrom) ? "成功" : "失败"));
        }

        /// <summary>p 明显是从格子 cell 出发的，而不是从指针原位置 old 出发的。</summary>
        internal static bool IsStale(Native.POINT p, Native.POINT cell, Native.POINT old)
        {
            return 4 * Distance(p, cell) < Distance(p, old);
        }

        private static double Distance(Native.POINT a, Native.POINT b)
        {
            double x = (double)a.X - b.X, y = (double)a.Y - b.Y;
            return Math.Sqrt(x * x + y * y);
        }

        private static bool Place(Native.POINT p)
        {
            return Native.SetCursorPos(p.X, p.Y) && IsAt(p);
        }

        private static bool IsAt(Native.POINT p)
        {
            Native.POINT now;
            return Native.GetCursorPos(out now) && now.X == p.X && now.Y == p.Y;
        }

        /// <summary>临时松开手上按着的 Ctrl/Alt（可选 Shift），执行动作后恢复。</summary>
        private void WithoutMods(bool releaseShift, Action body)
        {
            var down = new List<int>();
            for (int i = releaseShift ? 0 : 2; i < ModVks.Length; i++)
                if (Engine.IsModDown(ModVks[i])) down.Add(ModVks[i]);
            if (down.Count > 0) { SendKey(VkMask, true); SendKey(VkMask, false); }
            foreach (int vk in down) SendKey(vk, false);
            if (down.Count > 0) Thread.Sleep(Engine.Config.ClickDelayMs); // 点击消息会插队，先等游戏收到松键
            try { body(); }
            finally
            {
                foreach (int vk in down)
                {
                    if (!StillInGame() || !Engine.IsModDown(vk)) continue;
                    SendKey(vk, true);
                    // 恢复的瞬间手可能刚好松开，再确认一次，避免卡键。
                    if (!Engine.IsModDown(vk)) SendKey(vk, false);
                }
            }
        }

        // ---------- 工具 ----------

        private static bool ClientArea(IntPtr hwnd, out Native.RECT r)
        {
            var origin = new Native.POINT();
            if (!Native.GetClientRect(hwnd, out r) || !Native.ClientToScreen(hwnd, ref origin)) return false;
            r.Left = origin.X; r.Top = origin.Y; r.Right += origin.X; r.Bottom += origin.Y;
            return r.Right > r.Left && r.Bottom > r.Top;
        }

        private bool CellPoint(int cell, out Native.POINT p)
        {
            p = new Native.POINT();
            Native.RECT r;
            if (!ClientArea(gameWindow, out r)) return false;
            Config c = Engine.Config;
            double fx, fy;
            if (cell < 12)
            {
                fx = c.GridLeft + (c.GridRight - c.GridLeft) * (cell % 4) / 3.0;
                fy = c.GridTop + (c.GridBottom - c.GridTop) * (cell / 4) / 2.0;
            }
            else // 12-17 为包裹栏
            {
                fx = c.ItemLeft + (c.ItemRight - c.ItemLeft) * ((cell - 12) % 2);
                fy = c.ItemTop + (c.ItemBottom - c.ItemTop) * ((cell - 12) / 2) / 2.0;
            }
            p.X = r.Left + (int)Math.Round(fx * (r.Right - r.Left));
            p.Y = r.Top + (int)Math.Round(fy * (r.Bottom - r.Top));
            return true;
        }

        private static void SendKey(int vk, bool down)
        {
            var i = new Native.INPUT { type = 1 };
            i.u.ki.wVk = (ushort)vk;
            i.u.ki.wScan = (ushort)Native.MapVirtualKey((uint)vk, 0);
            bool extended = vk == 0xA3 || vk == 0xA5; // 右 Ctrl / 右 Alt
            i.u.ki.dwFlags = (down ? 0u : 2u) | (extended ? 1u : 0u);
            i.u.ki.dwExtraInfo = Tag;
            Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private static uint SendMouse(uint flags, int data = 0)
        {
            var i = new Native.INPUT { type = 0 };
            i.u.mi.dwFlags = flags;
            i.u.mi.mouseData = data;
            i.u.mi.dwExtraInfo = Tag;
            return Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));
        }
    }
}

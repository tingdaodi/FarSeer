using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FarSeer
{
    /// <summary>对游戏内存的读写。测试时用假内存代替。</summary>
    public interface IMemory
    {
        byte[] Read(uint address, int count);
        void Write(uint address, byte[] data);
    }

    /// <summary>不认识的版本或内容。此时一个字节都不会写。</summary>
    public sealed class UnsupportedGameException : Exception
    {
        public UnsupportedGameException(string message) : base(message) { }
    }

    /// <summary>
    /// 全部内存修改都在这个类里。每个位置都用反汇编核对过，写入前再核对一次原始字节。
    /// 只替换数值和一小段等长指令，不注入 DLL、不申请内存、不创建线程。
    /// </summary>
    public sealed class ViewPatch
    {
        public const float DefaultHeight = 1650f;
        public const int MinHeight = 1650, MaxHeight = 3000;

        private sealed class Version
        {
            public string Name;
            public uint Stamp, Size;      // Game.dll 文件头里的编译时间和映像大小
            public uint[] Heights;        // 默认镜头距离 1650.0 所在位置
            public uint Code, Constant;   // 投影矩阵函数里的一段；函数后面未使用的对齐空位
            public Swap[] Reveal;         // 开全图要替换的几处
            public byte[] Original;       // Code 处的原始指令
            public byte[] Before, After;  // 新指令 = Before + 常数地址 + After，与原指令等长
        }

        /// <summary>一处等长替换：Off 是原始指令，On 是开全图时的指令。</summary>
        private sealed class Swap
        {
            public readonly uint At; public readonly byte[] Off, On;
            public Swap(uint at, string off, string on) { At = at; Off = Hex(off); On = Hex(on); }
        }

        // 游戏建图选项里的可见度：1 隐藏地形，2 已探索，4 始终可见，8 默认。
        // 原指令“读取选项”换成等长的“选项 = 4”，其余仍由游戏按自己的流程完成。
        private const string AskVisibility = "8B4630 8B4038 A808 775E A802 7622", AlwaysVisible = "8B4630 B00490 A808 775E A802 7622";

        // 地图脚本的 FogEnable、FogMaskEnable：很多 RPG 一开局就用它们重新打开迷雾。
        // 把“传入脚本给的参数”换成“传入 0（关闭）”。秘籍不经过这两个函数，仍可切换。
        private const string Ask127 = "FF7508 8B4934 E8", Zero127 = "6A0090 8B4934 E8";
        private const string Ask124 = "8B442404 8B0D", Zero124 = "33C06690 8B0D";

        private static readonly Version[] Versions =
        {
            new Version
            {
                Name = "1.27a", Stamp = 0x56BD0E1C, Size = 0xCD8000,
                // 滚轮缩放表第 0 级；镜头重置；镜头创建
                Heights = new uint[] { 0x9714D0, 0x3434D5, 0x344BD9 },
                Code = 0xD3267, Constant = 0xD32D4,
                Reveal = new[] { new Swap(0x1C82AA, AskVisibility, AlwaysVisible), new Swap(0x1E0B79, Ask127, Zero127), new Swap(0x1E0BAB, Ask127, Zero127) },
                Original = Hex("C7460C00000000 F30F594D0C C7461C00000000 C7462C0000803F C7463C00000000"),
                // 清零改用较短写法，省出的空间放一条乘法：横向比例 × 常数
                Before = Hex("33C0 89460C F30F594D0C F30F590D"),
                After = Hex("89461C C7462C0000803F 89463C 6690")
            },
            new Version
            {
                Name = "1.24e", Stamp = 0x4B88323B, Size = 0xBD4000,
                Heights = new uint[] { 0x9485BC },
                Code = 0x7B6EFE, Constant = 0x7B6F68,
                Reveal = new[] { new Swap(0x3B1552, AskVisibility, AlwaysVisible), new Swap(0x3BBD20, Ask124, Zero124), new Swap(0x3BBD50, Ask124, Zero124) },
                Original = Hex("D84C2410 D95C2410 D9442410"),
                // 原来的“存回再读出”只是取整到单精度，换成乘常数
                Before = Hex("D84C2410 D80D"),
                After = Hex("6690")
            }
        };

        private static readonly byte[] Padding = { 0xCC, 0xCC, 0xCC, 0xCC };

        private readonly IMemory memory;
        private readonly uint module;
        private readonly Version version;
        private readonly byte[] patched;

        public string VersionName { get { return version.Name; } }
        /// <summary>address 是否在会被替换的指令范围内；写入时不能有线程正执行到这里。</summary>
        public bool InCode(uint address)
        {
            uint at = address - module; // 小于 module 时会绕回成很大的数，不影响判断
            if (at >= version.Code && at < version.Code + version.Original.Length) return true;
            foreach (Swap s in version.Reveal) if (at >= s.At && at < s.At + s.Off.Length) return true;
            return false;
        }

        public ViewPatch(IMemory memory, uint module)
        {
            this.memory = memory; this.module = module;
            uint pe = BitConverter.ToUInt32(memory.Read(module + 60, 4), 0);
            if (pe > 0x1000) throw new UnsupportedGameException("Game.dll 文件头异常");
            uint stamp = BitConverter.ToUInt32(memory.Read(module + pe + 8, 4), 0);
            uint size = BitConverter.ToUInt32(memory.Read(module + pe + 80, 4), 0);
            foreach (Version v in Versions) if (v.Stamp == stamp && v.Size == size) version = v;
            if (version == null) throw new UnsupportedGameException("不支持这个游戏版本（只支持 1.27a 和 1.24e），没有做任何修改");

            byte[] address = BitConverter.GetBytes(module + version.Constant);
            patched = new byte[version.Original.Length];
            version.Before.CopyTo(patched, 0);
            address.CopyTo(patched, version.Before.Length);
            version.After.CopyTo(patched, version.Before.Length + 4);
        }

        /// <summary>横向修正系数：画面宽高比相对 4:3 的倍数。</summary>
        public static float WideFactor(int width, int height)
        {
            double f = width / (double)height / (4.0 / 3.0);
            return f < 1.01 ? 1f : (float)Math.Min(f, 4);
        }

        /// <summary>
        /// 写入镜头高度、横向系数（1 表示不修正）和是否开全图。默认值即还原成原始字节。
        /// 先核对全部位置，任何一处不认识就抛异常，一个字节都不写。
        /// </summary>
        public void Apply(float height, float wide, bool reveal = false)
        {
            if (!(height >= MinHeight && height <= MaxHeight)) throw new ArgumentOutOfRangeException("height");
            if (!(wide >= 1 && wide <= 4)) throw new ArgumentOutOfRangeException("wide");

            foreach (uint at in version.Heights)
            {
                float now = BitConverter.ToSingle(memory.Read(module + at, 4), 0);
                if (!(now >= MinHeight && now <= MaxHeight)) throw Unknown("镜头高度", at);
            }
            byte[] code = memory.Read(module + version.Code, version.Original.Length);
            byte[] constant = memory.Read(module + version.Constant, 4);
            bool on = Same(code, patched);
            if (!on && !Same(code, version.Original)) throw Unknown("投影代码", version.Code);
            float old = BitConverter.ToSingle(constant, 0);
            // 空位里只应是 CC；若是我们的常数（上次写到一半）也可以接着用。
            if (!Same(constant, Padding) && !(old >= 1 && old <= 4)) throw Unknown("投影常数", version.Constant);

            foreach (Swap s in version.Reveal)
            {
                byte[] now = memory.Read(module + s.At, s.Off.Length);
                if (!Same(now, s.Off) && !Same(now, s.On)) throw Unknown("迷雾代码", s.At);
            }

            foreach (uint at in version.Heights) Put(at, BitConverter.GetBytes(height));
            foreach (Swap s in version.Reveal) Put(s.At, reveal ? s.On : s.Off);
            if (wide > 1)
            {
                Put(version.Constant, BitConverter.GetBytes(wide)); // 先有常数，再启用指令
                Put(version.Code, patched);
            }
            else
            {
                Put(version.Code, version.Original);
                Put(version.Constant, Padding);
            }
        }

        private void Put(uint at, byte[] data)
        {
            if (Same(memory.Read(module + at, data.Length), data)) return;
            memory.Write(module + at, data);
            if (!Same(memory.Read(module + at, data.Length), data)) throw new IOException("写入后核对不一致：" + at.ToString("X"));
        }

        private static UnsupportedGameException Unknown(string what, uint at)
        {
            return new UnsupportedGameException(what + "处（" + at.ToString("X") + "）已被其它工具改过或内容不符，没有做任何修改");
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static byte[] Hex(string s)
        {
            s = s.Replace(" ", "");
            var b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
            return b;
        }
    }

    /// <summary>打开的游戏进程。存在期间游戏处于暂停状态（通常几毫秒），避免改到一半被执行。</summary>
    internal sealed class GameProcess : IMemory, IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr h, IntPtr address, byte[] buffer, IntPtr size, out IntPtr done);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr h, IntPtr address, byte[] buffer, IntPtr size, out IntPtr done);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtectEx(IntPtr h, IntPtr address, IntPtr size, uint protect, out uint old);
        [DllImport("kernel32.dll")]
        private static extern bool FlushInstructionCache(IntPtr h, IntPtr address, IntPtr size);
        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EnumProcessModulesEx(IntPtr h, IntPtr[] modules, int bytes, out int needed, uint filter);
        [DllImport("psapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetModuleBaseNameW(IntPtr h, IntPtr module, StringBuilder name, int size);
        [DllImport("ntdll.dll")]
        private static extern int NtSuspendProcess(IntPtr h);
        [DllImport("ntdll.dll")]
        private static extern int NtResumeProcess(IntPtr h);

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenThread(uint access, bool inherit, int tid);
        [DllImport("kernel32.dll")]
        private static extern bool Wow64GetThreadContext(IntPtr thread, byte[] context);
        [DllImport("kernel32.dll")]
        private static extern bool GetThreadContext(IntPtr thread, byte[] context);

        private readonly int pid;
        private readonly IntPtr handle;
        private readonly bool borrowed;
        private bool suspended;

        /// <param name="owned">启动游戏时得到的句柄；为 0 时另外打开（通常要管理员）。</param>
        public GameProcess(int pid, IntPtr owned)
        {
            this.pid = pid;
            if (owned != IntPtr.Zero) { handle = owned; borrowed = true; return; }
            // 查询信息 | 读 | 写 | 修改页面属性 | 暂停恢复
            handle = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008 | 0x0800, false, pid);
            if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        /// <summary>32 位 Game.dll 的加载地址；还没加载时返回 0。</summary>
        public uint FindGameDll()
        {
            var list = new IntPtr[1024];
            int needed;
            if (!EnumProcessModulesEx(handle, list, list.Length * IntPtr.Size, out needed, 1)) return 0; // 进程刚启动时会失败
            for (int i = 0; i < Math.Min(list.Length, needed / IntPtr.Size); i++)
            {
                var name = new StringBuilder(260);
                GetModuleBaseNameW(handle, list[i], name, name.Capacity);
                if (string.Equals(name.ToString(), "Game.dll", StringComparison.OrdinalIgnoreCase)) return (uint)list[i].ToInt64();
            }
            return 0;
        }

        /// <summary>暂停游戏，并保证没有线程停在 inCode 指出的范围里；做不到时返回 false，游戏照常运行。</summary>
        public bool SuspendOutside(Func<uint, bool> inCode)
        {
            for (int i = 0; i < 50; i++)
            {
                if (NtSuspendProcess(handle) < 0) throw new IOException("无法暂停游戏");
                suspended = true;
                if (AllOutside(inCode)) return true;
                NtResumeProcess(handle);
                suspended = false;
                Thread.Sleep(1);
            }
            return false;
        }

        // 读取线程状态会等它真正停下来，所以这一步也确保了暂停已经生效。
        private bool AllOutside(Func<uint, bool> inCode)
        {
            using (var p = Process.GetProcessById(pid))
                foreach (ProcessThread t in p.Threads)
                {
                    IntPtr h = OpenThread(0x0008 | 0x0040, false, t.Id);
                    if (h == IntPtr.Zero) return false;
                    try
                    {
                        var c = new byte[716];                       // 32 位线程的 CONTEXT
                        BitConverter.GetBytes(0x10001).CopyTo(c, 0); // 只取控制寄存器
                        if (!(IntPtr.Size == 8 ? Wow64GetThreadContext(h, c) : GetThreadContext(h, c))) return false;
                        if (inCode(BitConverter.ToUInt32(c, 184))) return false; // 正在执行的位置
                    }
                    finally { CloseHandle(h); }
                }
            return true;
        }

        public byte[] Read(uint address, int count)
        {
            var b = new byte[count];
            IntPtr done;
            if (!ReadProcessMemory(handle, new IntPtr((long)address), b, new IntPtr(count), out done) || done.ToInt64() != count)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return b;
        }

        public void Write(uint address, byte[] data)
        {
            IntPtr at = new IntPtr((long)address), size = new IntPtr(data.Length), done;
            uint old, unused;
            if (!VirtualProtectEx(handle, at, size, 0x40, out old)) throw new Win32Exception(Marshal.GetLastWin32Error());
            bool ok = WriteProcessMemory(handle, at, data, size, out done) && done.ToInt64() == data.Length;
            int error = Marshal.GetLastWin32Error();
            VirtualProtectEx(handle, at, size, old, out unused);
            FlushInstructionCache(handle, at, size);
            if (!ok) throw new Win32Exception(error);
        }

        public void Dispose()
        {
            if (suspended) NtResumeProcess(handle);
            if (!borrowed) CloseHandle(handle);
        }
    }

    /// <summary>
    /// 按设置把视野高度、宽屏修正和开全图写进正在运行的游戏。
    /// 都关闭且没改过时，不会打开游戏进程。关闭工具时还原。
    /// </summary>
    public sealed class GameView : IDisposable
    {
        private readonly Func<IntPtr> gameWindow;
        private readonly object gate = new object();
        private Timer timer;
        private Config config;
        private bool disposed, debugEnabled;

        private int pid;                    // 最近处理过的游戏进程
        private bool touched;               // 该进程当前带有我们的修改
        private float applied = ViewPatch.DefaultHeight; // 该进程当前的高度
        private int heightChanged;          // 高度已写入，但镜头还没移过去
        private bool written;               // 最近一次写入是否成功
        private string done;                // 已处理（成功或失败）的设置，避免反复尝试

        private volatile string status = "";
        private volatile bool needsAdmin;

        public string Status { get { return status; } }
        public bool NeedsAdmin { get { return needsAdmin; } }

        public GameView(Config config, Func<IntPtr> gameWindow)
        {
            this.config = config; this.gameWindow = gameWindow;
        }

        public void Start() { timer = new Timer(delegate { Refresh(); }, null, 500, 1000); }

        public void SetConfig(Config c) { lock (gate) { config = c; done = null; } }

        public void Refresh()
        {
            if (!Monitor.TryEnter(gate)) return; // 上一次还没做完
            try { if (!disposed) Update(); }
            finally { Monitor.Exit(gate); }
        }

        /// <summary>高度刚写入、需要让镜头移过去时返回 true，只返回一次。</summary>
        public bool TakeHeightChanged() { return Interlocked.Exchange(ref heightChanged, 0) == 1; }

        /// <summary>立即写入当前设置。返回 true 表示游戏里已经是这个设置。</summary>
        public bool ApplyNow()
        {
            lock (gate)
            {
                if (disposed) return false;
                Update();
                return done != null && written;
            }
        }

        private void Update()
        {
            bool wanted = config.ViewHeightOn || config.WideFix || config.RevealMap;
            needsAdmin &= wanted;
            if (!wanted && !touched) { status = "未启用，不会读写游戏内存"; return; }

            IntPtr window = gameWindow();
            int now = 0;
            if (window != IntPtr.Zero) Native.GetWindowThreadProcessId(window, out now);
            if (now != pid) { pid = now; touched = false; applied = ViewPatch.DefaultHeight; heightChanged = 0; done = null; needsAdmin = false; }
            if (pid == 0) { status = "已记住设置，点上方“启动游戏”进入后自动生效"; return; }

            Native.RECT r;
            if (Native.IsIconic(window) || !Native.GetClientRect(window, out r) || r.Right <= 0 || r.Bottom <= 0) return;
            float height = config.ViewHeightOn ? config.ViewHeight : ViewPatch.DefaultHeight;
            float wide = config.WideFix ? ViewPatch.WideFactor(r.Right, r.Bottom) : 1f;
            bool reveal = config.RevealMap;
            string job = height + "/" + wide + "/" + reveal;
            if (job == done) return;
            if (Write(height, wide, reveal)) done = job;
        }

        /// <summary>返回 false 表示稍后再试。</summary>
        private bool Write(float height, float wide, bool reveal)
        {
            needsAdmin = written = false;
            try
            {
                if (!debugEnabled) // 管理员才有这个权限；没有也先试试能否直接打开
                {
                    try { Process.EnterDebugMode(); debugEnabled = true; }
                    catch (Win32Exception) { }
                }
                using (var game = new GameProcess(pid, Launcher.HandleOf(pid)))
                {
                    uint module = game.FindGameDll();
                    if (module == 0) { status = "等待游戏加载"; return false; }
                    var patch = new ViewPatch(game, module);
                    if (!game.SuspendOutside(patch.InCode)) { status = "游戏忙，稍后自动重试"; return false; }
                    bool changing = height != ViewPatch.DefaultHeight || wide > 1 || reveal;
                    touched |= changing;
                    patch.Apply(height, wide, reveal);
                    touched = changing;
                    written = true;
                    if (height != applied) { applied = height; heightChanged = 1; }
                    status = !changing ? "已还原（" + patch.VersionName + "）"
                        : "已生效（" + patch.VersionName + "）：高度 " + height + (wide > 1 ? "，宽屏修正 ×" + wide.ToString("0.00") : "") + (reveal ? "，新图开全图" : "");
                }
            }
            catch (UnsupportedGameException ex) { status = ex.Message; }
            catch (Win32Exception ex)
            {
                needsAdmin = ex.NativeErrorCode == 5 && !debugEnabled;
                status = needsAdmin ? "这次游戏不是用“启动游戏”打开的。点“以管理员身份重启”即可生效，游戏不用重开" : "无法访问游戏：" + ex.Message;
            }
            catch (IOException ex) { status = ex.Message; }
            catch (ArgumentException) { status = "等待游戏启动"; return false; }         // 游戏刚好退出
            catch (InvalidOperationException) { status = "等待游戏启动"; return false; }
            return true;
        }

        public void Dispose()
        {
            if (timer != null) timer.Dispose();
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                if (!touched) return;
                int current;
                Native.GetWindowThreadProcessId(gameWindow(), out current);
                if (current == pid) Write(ViewPatch.DefaultHeight, 1f, false); // 游戏还在才需要还原
            }
        }
    }
}

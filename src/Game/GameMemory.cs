using System;
using System.Collections.Generic;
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

    /// <summary>可以读写和暂停的游戏进程。测试时用假的代替。</summary>
    internal interface IGame : IMemory, IDisposable
    {
        uint FindGameDll();
        bool SuspendOutside(Func<uint, bool> inCode);
    }

    /// <summary>一次写入的结果。各项功能互不影响：一项不能用，其余照常生效。</summary>
    public sealed class PatchResult
    {
        public bool Height, Wide, Reveal, Text; // 这一项已经是要求的状态
        public readonly List<string> Problems = new List<string>(); // 内容不符，再试也没用
        public readonly List<string> Errors = new List<string>();   // 读写失败，可以再试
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
            public string Name, File;     // File 是 Game.dll 的文件版本
            public uint Stamp, Size;      // Game.dll 文件头里的编译时间和映像大小
            public uint[] Heights;        // 默认镜头距离 1650.0 所在位置
            public uint Code, Constant;   // 投影矩阵函数里的一段；函数后面未使用的对齐空位
            public Swap[] Reveal;         // 开全图要替换的几处
            public Swap Text;             // 把字画进缓存贴图的一段
            public Swap[] Large;          // 把缓存贴图从 256 扩大到 512 要替换的几处
            public uint Fonts;            // 游戏的字体列表：大于 0 表示已经创建过字体
            public byte[] Original;       // Code 处的原始指令
            public byte[] Before, After;  // 新指令 = Before + 常数地址 + After，与原指令等长
        }

        /// <summary>一处等长替换：Off 是原始指令，On 是打开后的指令。</summary>
        private sealed class Swap
        {
            public readonly uint At; public readonly byte[] Off, On;
            private readonly int[] addresses; // 指令里这些位置是地址，写的是相对 Game.dll 的偏移
            public Swap(uint at, string off, string on, params int[] addresses) : this(at, Hex(off), Hex(on), addresses) { }
            private Swap(uint at, byte[] off, byte[] on, int[] addresses) { At = at; Off = off; On = on; this.addresses = addresses; }
            public Swap LoadedAt(uint module) { return new Swap(At, Loaded(Off, module), Loaded(On, module), addresses); }
            private byte[] Loaded(byte[] code, uint module)
            {
                var b = (byte[])code.Clone();
                foreach (int i in addresses) BitConverter.GetBytes(BitConverter.ToUInt32(b, i) + module).CopyTo(b, i);
                return b;
            }
        }

        // 游戏建图选项里的可见度：1 隐藏地形，2 已探索，4 始终可见，8 默认。
        // 原指令“读取选项”换成等长的“选项 = 4”，其余仍由游戏按自己的流程完成。
        private const string AskVisibility = "8B4630 8B4038 A808 775E A802 7622", AlwaysVisible = "8B4630 B00490 A808 775E A802 7622";

        // 地图脚本的 FogEnable、FogMaskEnable：很多 RPG 一开局就用它们重新打开迷雾。
        // 把“传入脚本给的参数”换成“传入 0（关闭）”。秘籍不经过这两个函数，仍可切换。
        private const string Ask127 = "FF7508 8B4934 E8", Zero127 = "6A0090 8B4934 E8";
        private const string Ask124 = "8B442404 8B0D", Zero124 = "33C06690 8B0D";

        // 游戏把字画进缓存贴图里反复使用。贴图存满后，新字画到旧字的格子里时，它只写有笔画的像素，
        // 不清掉旧字，于是两个字叠在一起。换成等长的写法：先把整格清空，再画字。
        private const string Draw127 = "894D0C394D1076768B47443BC8731E8B4DF08D048D00000000506A0056E8CF0C690083C40C81C6000400"
            + "00EB4275438B55E803D03BCA733A2BD103CA894D0C33C0394728761D908A0C1884C9740F0FBEC9C1E118"
            + "81C9FFFFFF00890C86403B472872E4035DE481C6000400004A75D08B4D0C41894D0C3B4D10728D8B5518";
        private const string Clean127 = "57568BFE837DF400740383EF048B551085D274128B4DF033C057F3AB5F81C7000400004AEBEA5E5F8B47"
            + "448B55102BD076393B55E876038B55E8C1E00A03F085D2742833C03B472873150FB60C18C1E118740981"
            + "C9FFFFFF00890C8640EBE6035DE481C6000400004AEBD48B551890909090909090909090909090909090";
        private const string Draw124 = "33DB85C98944241C76768BFF8B47443BD873188B4C241C516A0056E8FEF3010083C40C81C600040000EB"
            + "4675448B54242003C23BD8733A2BC38BD003DA33C0394728761E8A0C2884C9740F0FBEC9C1E11881C9FF"
            + "FFFF00890C8683C0013B472872E2036C242481C60004000083EA0175CC8B4C243883C3013BD972908B54"
            + "2434";
        private const string Clean124 = "578BFE837C244C00740383EF048B54243C85D274138B4C242C33C057F3AB5F81C7000400004AEBE95F8B"
            + "47448B5424382BD0763C3B54242076048B542420C1E00A03F085D2742933C03B472873150FB60C28C1E1"
            + "18740981C9FFFFFF00890C8640EBE6036C242481C6000400004AEBD38B5424348B4C2438909090909090"
            + "9090";

        // 4K 下每种字号的缓存只放得下约 490 个汉字，而大型 RPG 地图要用近 2000 个。旧字的格子让给新字后，
        // 有些文字不会重新排版，就显示成别的字。这里把贴图边长从 256 改成 512，容量变成 4 倍。
        private static readonly Swap[] Large127 =
        {
            new Swap(0xD8349, "BA00010000", "BA00020000"),                       // 创建贴图的边长
            new Swap(0xD902F, "B8FF000000", "B8FF010000"),                       // 一行最右边的像素
            new Swap(0xD90DC, "F30F100D14BE9500", "F30F100DA465B600", 4),        // 像素换算成贴图坐标：1/256 → 1/512
            new Swap(0xD913A, "F30F581DA465B600 F30F5C15A465B600", "F30F581DD4D49500 F30F5C15D4D49500", 4, 12), // 半个像素：1/512 → 1/1024
            new Swap(0xDA7C8, "B800010000", "B800020000"),                       // 贴图高度，用来算行数
            new Swap(0xDA7E6, "C74401F000010000", "C74401F000020000"),           // 每行可用宽度
            // 描边：按行列找像素，行宽加倍
            new Swap(0xDDA6A, "C1E008 2D00010000", "C1E009 2D00020000"),
            new Swap(0xDDB70, "8B8488FC030000", "8B8488FC070000"),
            new Swap(0xDDBB2, "8B848804040000", "8B848804080000"),
            new Swap(0xDDBF2, "8BBC88FC070000", "8BBC88FC0F0000"),
            new Swap(0xDDC2C, "8BB48800080000", "8BB48800100000"),
            new Swap(0xDDC67, "8B848804080000", "8B848804100000"),
            new Swap(0xDDCB2, "8B8C9100040000", "8B8C9100080000"),
            new Swap(0xDDCFB, "8145F800010000", "8145F800020000"),
            new Swap(0xDDD17, "C1E108", "C1E109"),
            new Swap(0xDDD58, "81C300040000", "81C300080000"),
            // 画字：每行字节数和行宽
            new Swap(0xE0910, "C70000040000", "C70000080000"),
            new Swap(0xE0965, "C1E008", "C1E009"),
            new Swap(0xE09C9, Draw127, Clean127.Replace("81C700040000", "81C700080000").Replace("81C600040000", "81C600080000").Replace("C1E00A", "C1E00B")),
            new Swap(0xE11DC, "6800010000 6800010000", "6800020000 6800020000")  // 上传贴图的范围
        };

        private static readonly Swap[] Large124 =
        {
            new Swap(0x7C3C60, "BA00010000", "BA00020000"),                      // 创建贴图的边长
            new Swap(0x7BD3B1, "B8FF000000", "B8FF010000"),                      // 一行最右边的像素
            new Swap(0x7BC19C, "CCCCCCCC", "0000803A"),                          // 函数后面的对齐空位，放 1/1024
            new Swap(0x7BC0F9, "DD05883A9500", "D905D42FAC00", 2),               // 像素换算成贴图坐标：1/256 → 1/512
            new Swap(0x7BC136, "D905D42FAC00", "D9059CC17B00", 2),               // 半个像素：1/512 → 1/1024
            new Swap(0x7C53DC, "B800010000", "B800020000"),                      // 贴图高度，用来算行数
            new Swap(0x7C5403, "C7041000010000", "C7041000020000"),              // 每行可用宽度
            // 描边：按行列找像素，行宽加倍
            new Swap(0x7BC23F, "C1E008", "C1E009"),
            new Swap(0x7BC2A6, "C1E008", "C1E009"),
            new Swap(0x7BC2E2, "C1E708", "C1E709"),
            new Swap(0x7BC31F, "C1E108", "C1E109"),
            new Swap(0x7BC3BE, "C1E008", "C1E009"),
            new Swap(0x7BC40C, "C1E108", "C1E109"),
            new Swap(0x7BC45F, "C1E008", "C1E009"),
            new Swap(0x7BC510, "8144242000010000", "8144242000020000"),
            new Swap(0x7BC53B, "C1E108", "C1E109"),
            new Swap(0x7BC578, "81C500040000", "81C500080000"),
            // 画字：每行字节数和行宽
            new Swap(0x7C2482, "C70000040000", "C70000080000"),
            new Swap(0x7C24C8, "C1E608", "C1E609"),
            new Swap(0x7C2544, Draw124, Clean124.Replace("81C700040000", "81C700080000").Replace("81C6000400004A", "81C6000800004A").Replace("C1E00A", "C1E00B")),
            new Swap(0x7BC7AE, "6800010000 6800010000", "6800020000 6800020000") // 上传贴图的范围
        };

        private static readonly Version[] Versions =
        {
            new Version
            {
                Name = "1.27a", File = "1.27.0.52240", Stamp = 0x56BD0E1C, Size = 0xCD8000,
                // 滚轮缩放表第 0 级；镜头重置；镜头创建
                Heights = new uint[] { 0x9714D0, 0x3434D5, 0x344BD9 },
                Code = 0xD3267, Constant = 0xD32D4,
                Reveal = new[] { new Swap(0x1C82AA, AskVisibility, AlwaysVisible), new Swap(0x1E0B79, Ask127, Zero127), new Swap(0x1E0BAB, Ask127, Zero127) },
                Text = new Swap(0xE09C9, Draw127, Clean127),
                Large = Large127, Fonts = 0xB6655C,
                Original = Hex("C7460C00000000 F30F594D0C C7461C00000000 C7462C0000803F C7463C00000000"),
                // 清零改用较短写法，省出的空间放一条乘法：横向比例 × 常数
                Before = Hex("33C0 89460C F30F594D0C F30F590D"),
                After = Hex("89461C C7462C0000803F 89463C 6690")
            },
            new Version
            {
                Name = "1.24e", File = "1.24.4.6387", Stamp = 0x4B88323B, Size = 0xBD4000,
                Heights = new uint[] { 0x9485BC },
                Code = 0x7B6EFE, Constant = 0x7B6F68,
                Reveal = new[] { new Swap(0x3B1552, AskVisibility, AlwaysVisible), new Swap(0x3BBD20, Ask124, Zero124), new Swap(0x3BBD50, Ask124, Zero124) },
                Text = new Swap(0x7C2544, Draw124, Clean124),
                Large = Large124, Fonts = 0xAC2ADC,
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
        private readonly Swap[] large;

        public string VersionName { get { return version.Name; } }
        /// <summary>按 Game.dll 的文件版本查支持的游戏版本；不支持返回 null。只用于提示，写入前另有核对。</summary>
        public static string NameOf(string fileVersion)
        {
            Version v = Array.Find(Versions, x => x.File == fileVersion);
            return v == null ? null : v.Name;
        }
        /// <summary>address 是否在会被替换的指令范围内；写入时不能有线程正执行到这里。</summary>
        public bool InCode(uint address)
        {
            uint at = address - module; // 小于 module 时会绕回成很大的数，不影响判断
            if (at >= version.Code && at < version.Code + version.Original.Length) return true;
            foreach (Swap s in version.Reveal) if (at >= s.At && at < s.At + s.Off.Length) return true;
            if (large != null) foreach (Swap s in large) if (at >= s.At && at < s.At + s.Off.Length) return true;
            return at >= version.Text.At && at < version.Text.At + version.Text.Off.Length;
        }

        /// <summary>这个版本是否支持扩大字库缓存。</summary>
        public bool CanEnlarge { get { return large != null; } }

        /// <summary>字库缓存已经扩大。扩大后不能改回去，否则和已经建好的贴图对不上；游戏退出后自然消失。</summary>
        public bool Enlarged { get { return large != null && Same(memory.Read(module + large[0].At, large[0].On.Length), large[0].On); } }

        /// <summary>
        /// 扩大字库缓存。只有游戏还没创建任何字体时才能做，来不及就返回 false，一个字节都不写。
        /// 中途出错会全部改回去。
        /// </summary>
        public bool Enlarge()
        {
            if (large == null) return false;
            if (Enlarged) return true;
            if (BitConverter.ToInt32(memory.Read(module + version.Fonts, 4), 0) > 0) return false;
            foreach (Swap s in large)
                if (!Same(memory.Read(module + s.At, s.Off.Length), s.Off)) throw Unknown(s.At);
            try { foreach (Swap s in large) Put(s.At, s.On); }
            catch
            {
                foreach (Swap s in large) // 某一处改不回去时，其余的仍要改回去
                    try { Put(s.At, s.Off); }
                    catch (Win32Exception) { }
                    catch (IOException) { }
                throw;
            }
            return true;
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
            if (version.Large != null) large = Array.ConvertAll(version.Large, s => s.LoadedAt(module));
        }

        /// <summary>横向修正系数：画面宽高比相对 4:3 的倍数。</summary>
        public static float WideFactor(int width, int height)
        {
            double f = width / (double)height / (4.0 / 3.0);
            return f < 1.01 ? 1f : (float)Math.Min(f, 4);
        }

        /// <summary>
        /// 写入镜头高度、横向系数（1 表示不修正）、是否开全图、是否修复文字重叠。默认值即还原成原始字节。
        /// 四项各自核对：某一项有任何一处不认识，这一项就一个字节都不写，不影响其他项。
        /// </summary>
        public PatchResult Apply(float height, float wide, bool reveal = false, bool text = false)
        {
            if (!(height >= MinHeight && height <= MaxHeight)) throw new ArgumentOutOfRangeException("height");
            if (!(wide >= 1 && wide <= 4)) throw new ArgumentOutOfRangeException("wide");

            var r = new PatchResult();
            r.Height = Try(r, "视野高度", height != DefaultHeight, () => ApplyHeight(height));
            r.Wide = Try(r, "宽屏修正", wide > 1, () => ApplyWide(wide));
            r.Reveal = Try(r, "开全图", reveal, () =>
            {
                foreach (Swap s in version.Reveal) Check(s);
                foreach (Swap s in version.Reveal) Put(s.At, reveal ? s.On : s.Off);
            });
            r.Text = Try(r, "文字修复", text, () => ApplyText(text));
            return r;
        }

        private static bool Try(PatchResult r, string name, bool wanted, Action write)
        {
            try { write(); return true; }
            catch (UnsupportedGameException ex) { if (wanted) r.Problems.Add(name + "不可用：" + ex.Message); } // 没要求这一项时，别的工具改过也无妨
            catch (Win32Exception ex) { r.Errors.Add(name + "写入失败：" + ex.Message); }
            catch (IOException ex) { r.Errors.Add(name + "写入失败：" + ex.Message); }
            return false;
        }

        private void ApplyHeight(float height)
        {
            foreach (uint at in version.Heights)
            {
                float now = BitConverter.ToSingle(memory.Read(module + at, 4), 0);
                if (!(now >= MinHeight && now <= MaxHeight)) throw Unknown(at);
            }
            foreach (uint at in version.Heights) Put(at, BitConverter.GetBytes(height));
        }

        private void ApplyWide(float wide)
        {
            byte[] code = memory.Read(module + version.Code, version.Original.Length);
            byte[] constant = memory.Read(module + version.Constant, 4);
            if (!Same(code, patched) && !Same(code, version.Original)) throw Unknown(version.Code);
            float old = BitConverter.ToSingle(constant, 0);
            // 空位里只应是 CC；若是我们的常数（上次写到一半）也可以接着用。
            if (!Same(constant, Padding) && !(old >= 1 && old <= 4)) throw Unknown(version.Constant);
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

        private void ApplyText(bool text)
        {
            if (Enlarged) // 扩大时已经换成了 512 版的画字代码，不再动它
            {
                foreach (Swap s in large) if (!Same(memory.Read(module + s.At, s.On.Length), s.On)) throw Unknown(s.At);
                return;
            }
            Check(version.Text);
            Put(version.Text.At, text ? version.Text.On : version.Text.Off);
        }
        private void Check(Swap s)
        {
            byte[] now = memory.Read(module + s.At, s.Off.Length);
            if (!Same(now, s.Off) && !Same(now, s.On)) throw Unknown(s.At);
        }

        private void Put(uint at, byte[] data)
        {
            if (Same(memory.Read(module + at, data.Length), data)) return;
            memory.Write(module + at, data);
            if (!Same(memory.Read(module + at, data.Length), data)) throw new IOException("写入后核对不一致：" + at.ToString("X"));
        }

        private static UnsupportedGameException Unknown(uint at)
        {
            return new UnsupportedGameException("Game.dll 的 " + at.ToString("X") + " 处已被其他工具改过或内容不符");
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
    internal sealed class GameProcess : IGame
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
                        // 也可能正在被这段代码调用的清零函数里，马上要返回来：看栈顶附近的返回地址。
                        var stack = new byte[64];
                        IntPtr done;
                        if (ReadProcessMemory(handle, new IntPtr((long)BitConverter.ToUInt32(c, 196)), stack, new IntPtr(stack.Length), out done))
                            for (int i = 0; i < stack.Length; i += 4) if (inCode(BitConverter.ToUInt32(stack, i))) return false;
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

    /// <summary>画面功能的情况：还没到写入的时候；全部生效；有的没生效。</summary>
    public enum Health { Waiting, Good, Bad }

    /// <summary>
    /// 按设置把视野高度、宽屏修正、开全图和文字修复写进正在运行的游戏。
    /// 都关闭且没改过时，不会打开游戏进程。关闭工具时还原（扩大的字库缓存除外，见 Enlarged）。
    /// </summary>
    public sealed class GameView : IDisposable
    {
        private readonly Func<IntPtr> gameWindow;
        private readonly object gate = new object();
        private Timer timer;
        private Config config;
        private bool disposed;
        private volatile bool debugEnabled;

        private int pid;                    // 最近处理过的游戏进程
        private bool touched;               // 该进程当前带有我们的修改
        private float applied = ViewPatch.DefaultHeight; // 该进程当前的高度
        private int heightChanged;          // 高度已写入，但镜头还没移过去
        private bool written;               // 最近一次写入是否成功
        private string done;                // 已处理（成功或放弃）的设置，避免反复尝试
        private string failedJob;           // 最近写入失败的设置，以及连续失败的次数
        private int failures;
        internal const int MaxTries = 5;

        private volatile string status = "";
        private volatile bool needsAdmin, heightReady;
        private volatile Health health;

        private enum Outcome { Done, Wait, Failed } // 做完了（或再试也没用）；时机没到；读写失败

        internal Func<int, IGame> Open = id => new GameProcess(id, Launcher.HandleOf(id));

        public string Status { get { return status; } }
        public bool NeedsAdmin { get { return needsAdmin; } }
        public Health Health { get { return health; } }
        /// <summary>这一局游戏里能调节视野高度。不能时，Ctrl+滚轮应当原样交给游戏。</summary>
        public bool HeightReady { get { return heightReady; } }

        public GameView(Config config, Func<IntPtr> gameWindow)
        {
            this.config = config; this.gameWindow = gameWindow;
        }

        public void Start() { timer = new Timer(delegate { Refresh(); }, null, 500, 1000); }

        public void SetConfig(Config c) { lock (gate) { config = c; done = null; failures = 0; } }

        public void Refresh()
        {
            if (!Monitor.TryEnter(gate)) return; // 上一次还没做完
            try { if (!disposed) Update(); }
            catch (Exception ex) { Safety.Log("画面功能", ex); status = "出现意外错误，已写入 error.log"; } // 定时器里的异常会让整个程序退出
            finally { Monitor.Exit(gate); }
        }

        /// <summary>高度刚写入、需要让镜头移过去时返回 true，只返回一次。</summary>
        public bool TakeHeightChanged() { return Interlocked.Exchange(ref heightChanged, 0) == 1; }

        /// <summary>立即写入当前设置。</summary>
        public void ApplyNow()
        {
            lock (gate)
            {
                if (!disposed) Update();
            }
        }

        private void Update()
        {
            bool wanted = config.ViewHeightOn || config.WideFix || config.RevealMap || config.FixText;
            needsAdmin &= wanted;
            if (!wanted && !touched) { status = "未启用，不会读写游戏内存"; return; }

            IntPtr window = gameWindow();
            int now = 0;
            if (window != IntPtr.Zero) Native.GetWindowThreadProcessId(window, out now);
            if (now != pid) { pid = now; touched = false; applied = ViewPatch.DefaultHeight; heightChanged = 0; done = null; failures = 0; needsAdmin = heightReady = false; health = Health.Waiting; }
            if (pid == 0) { status = "已记住设置，等待游戏启动"; return; }

            Native.RECT r;
            if (Native.IsIconic(window) || !Native.GetClientRect(window, out r) || r.Right <= 0 || r.Bottom <= 0) return;
            float height = config.ViewHeightOn ? config.ViewHeight : ViewPatch.DefaultHeight;
            float wide = config.WideFix ? ViewPatch.WideFactor(r.Right, r.Bottom) : 1f;
            bool reveal = config.RevealMap, text = config.FixText;
            string job = height + "/" + wide + "/" + reveal + "/" + text;
            if (job == done) return;
            if (job != failedJob) failures = 0;
            Outcome outcome = Write(height, wide, reveal, text);
            health = outcome == Outcome.Wait ? Health.Waiting : written ? Health.Good : Health.Bad;
            switch (outcome)
            {
                case Outcome.Done: done = job; failures = 0; break;
                case Outcome.Failed:
                    failedJob = job;
                    if (++failures < MaxTries) { status += "；稍后自动重试"; break; }
                    done = job;
                    status += "；已试 " + MaxTries + " 次，重新保存设置可再试";
                    break;
            }
        }

        /// <summary>
        /// 刚用“启动游戏”打开游戏时调用：等 Game.dll 一加载就扩大字库缓存，要赶在游戏创建字体之前。
        /// </summary>
        public void GameStarting(int game)
        {
            lock (gate) if (disposed || !config.FixText || game == 0) return;
            new Thread(delegate() { EnlargeEarly(game); }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        }

        private void EnlargeEarly(int game)
        {
            try { EnterDebug(game); }
            catch (InvalidOperationException) { return; } // 游戏已退出
            for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 60; Thread.Sleep(3))
            {
                try
                {
                    lock (gate)
                    {
                        if (disposed) return;
                        using (IGame p = Open(game))
                        {
                            uint module = p.FindGameDll();
                            if (module == 0) continue;
                            var patch = new ViewPatch(p, module);
                            if (!patch.CanEnlarge) return;
                            if (!p.SuspendOutside(patch.InCode)) continue;
                            patch.Enlarge(); // 来不及也不再试，状态里会写明
                            return;
                        }
                    }
                }
                catch (UnsupportedGameException) { if (clock.Elapsed.TotalSeconds > 5) return; } // 可能还没加载完，过几毫秒再看
                catch (Win32Exception ex) { if (ex.NativeErrorCode == 5) return; }               // 没有权限，不用再试
                catch (IOException) { }
                catch (ArgumentException) { return; }         // 游戏已退出
                catch (InvalidOperationException) { return; }
                catch (Exception ex) { Safety.Log("扩大字库", ex); return; }
            }
        }

        private void EnterDebug(int game)
        {
            if (Launcher.HandleOf(game) != IntPtr.Zero) return; // 启动游戏时已经拿到句柄，用不上这个权限
            if (debugEnabled) return; // 管理员才有这个权限；没有也先试试能否直接打开
            try { Process.EnterDebugMode(); debugEnabled = true; }
            catch (Win32Exception) { }
        }

        private Outcome Write(float height, float wide, bool reveal, bool text)
        {
            needsAdmin = written = false;
            try
            {
                EnterDebug(pid);
                using (IGame game = Open(pid))
                {
                    uint module = game.FindGameDll();
                    if (module == 0) { status = "等待游戏加载"; return Outcome.Wait; }
                    var patch = new ViewPatch(game, module);
                    if (!game.SuspendOutside(patch.InCode)) { status = "游戏忙，稍后自动重试"; return Outcome.Wait; }
                    bool changing = height != ViewPatch.DefaultHeight || wide > 1 || reveal || text;
                    touched |= changing;
                    PatchResult r = patch.Apply(height, wide, reveal, text);
                    if (r.Errors.Count == 0) touched = changing; // 有没还原成功的，就仍算改过
                    written = r.Errors.Count == 0 && r.Problems.Count == 0 && !(text && patch.CanEnlarge && !patch.Enlarged);
                    heightReady = r.Height;
                    if (r.Height && height != applied) { applied = height; heightChanged = 1; }
                    status = Describe(patch, r, changing, height, wide, reveal, text);
                    return r.Errors.Count == 0 ? Outcome.Done : Outcome.Failed;
                }
            }
            catch (UnsupportedGameException ex) { status = ex.Message; heightReady = false; return Outcome.Done; }
            catch (Win32Exception ex)
            {
                heightReady = false;
                needsAdmin = ex.NativeErrorCode == 5 && !debugEnabled;
                status = needsAdmin ? "这次游戏不是用“启动游戏”打开的。点“以管理员身份重启”即可生效，游戏不用重开" : "无法访问游戏：" + ex.Message;
                return needsAdmin ? Outcome.Done : Outcome.Failed;
            }
            catch (IOException ex) { status = ex.Message; heightReady = false; return Outcome.Failed; }
            catch (ArgumentException) { status = "等待游戏启动"; heightReady = false; return Outcome.Wait; }         // 游戏刚好退出
            catch (InvalidOperationException) { status = "等待游戏启动"; heightReady = false; return Outcome.Wait; }
            catch (Exception ex) { Safety.Log("画面功能", ex); status = "出现意外错误，已写入 error.log"; heightReady = false; return Outcome.Failed; }
        }

        private static string Describe(ViewPatch patch, PatchResult r, bool changing, float height, float wide, bool reveal, bool text)
        {
            var on = new List<string>();
            if (height != ViewPatch.DefaultHeight && r.Height) on.Add("高度 " + height);
            if (wide > 1 && r.Wide) on.Add("宽屏修正 ×" + wide.ToString("0.00"));
            if (reveal && r.Reveal) on.Add("新图开全图");
            if (text && r.Text) on.Add(patch.Enlarged ? "文字修复，字库已扩大" : patch.CanEnlarge ? "文字修复（字库没扩大，请用“启动游戏”重开游戏）" : "文字修复");
            var bad = new List<string>(r.Problems);
            bad.AddRange(r.Errors);
            string s = (on.Count > 0 ? "已生效" : changing || bad.Count > 0 ? "没有生效" : "已还原") + "（" + patch.VersionName + "）";
            if (on.Count > 0) s += "：" + string.Join("，", on);
            return bad.Count == 0 ? s : s + "；" + string.Join("；", bad);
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
                if (current == pid) Write(ViewPatch.DefaultHeight, 1f, false, false); // 游戏还在才需要还原
            }
        }
    }
}

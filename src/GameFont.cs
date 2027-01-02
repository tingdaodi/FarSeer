using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace FarSeer
{
    /// <summary>
    /// 更换游戏里的中文字体。游戏目录里有 (teen) 文件时，游戏会加载 t.mpq，且优先级高于自带的资源包；
    /// 把字体放进 t.mpq 就能换掉，不改任何原有文件。
    /// </summary>
    internal static class GameFont
    {
        public const string RegistryKey = @"Software\Blizzard Entertainment\Warcraft III";
        public const string Entry = @"Fonts\dfst-m3u.ttf"; // 中文版界面用的字体
        private const string Switch = "Allow Local Files", Archive = "t.mpq", Trigger = "(teen)";

        /// <summary>换过字体后，游戏还会不会加载它：需要 (teen) 文件和注册表开关都在。</summary>
        public static bool Loads(string directory, string registryKey) { return File.Exists(Path.Combine(directory, Trigger)) && ReadSwitch(registryKey) == 1; }

        private const string Mark = "FarSeer font"; // 写在 t.mpq 和 (teen) 里，用来认出自己建的文件
        private const int NoteAt = 32, NoteSize = 256;

        internal sealed class State
        {
            public bool Installed;  // 正在使用本工具放入的字体
            public bool Foreign;    // 有别的程序放的 t.mpq
            public string Name = "";
            /// <summary>给人看的名称。</summary>
            public string Caption { get { return Installed ? Name : Foreign ? "别的程序放的字体" : "原来的字体"; } }
            public int OldSwitch = -1; // 安装前开关的值，-1 表示没有
        }

        public static State Read(string directory)
        {
            var s = new State();
            string path = Path.Combine(directory, Archive);
            if (!File.Exists(path)) return s;
            string[] note;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var b = new byte[NoteAt + NoteSize];
                int n = f.Read(b, 0, b.Length);
                note = Encoding.UTF8.GetString(b, Math.Min(n, NoteAt), Math.Max(0, n - NoteAt)).TrimEnd('\0').Split('\n');
            }
            if (note.Length < 3 || note[0] != Mark || !int.TryParse(note[1], out s.OldSwitch)) { s.Foreign = true; s.OldSwitch = -1; return s; }
            s.Installed = true; s.Name = note[2];
            return s;
        }

        /// <summary>这个游戏能不能换字体；能则返回 null，否则返回原因。</summary>
        public static string Unsupported(string directory)
        {
            string dll = Path.Combine(directory, "Game.dll");
            if (!File.Exists(dll)) return "游戏目录里没有 Game.dll";
            if (Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(dll)).IndexOf(Trigger + "\0", StringComparison.Ordinal) < 0) return "这个游戏版本不支持";
            foreach (string name in new[] { "War3Patch.mpq", "War3xLocal.mpq", "War3x.mpq", "War3.mpq" })
            {
                string path = Path.Combine(directory, name);
                if (File.Exists(path) && Mpq.Contains(path, Entry)) return null;
            }
            return "只支持简体中文版的游戏";
        }

        public static void Install(string directory, FontFile font, string registryKey)
        {
            if (font.Problem != null) throw new InvalidDataException(font.Problem);
            State before = Read(directory);
            if (before.Foreign) throw new InvalidDataException("游戏目录里已有别的程序放的 t.mpq，为避免覆盖，没有修改");
            string path = Path.Combine(directory, Archive), trigger = Path.Combine(directory, Trigger), tmp = path + ".tmp";
            int old = before.Installed ? before.OldSwitch : ReadSwitch(registryKey);
            try
            {
                string name = font.Name.Replace('\n', ' ');
                var note = new byte[NoteSize];
                byte[] text = Encoding.UTF8.GetBytes(Mark + "\n" + old + "\n" + (name.Length > 60 ? name.Substring(0, 60) : name) + "\n");
                text.CopyTo(note, 0);
                Mpq.Write(tmp, note, Entry, File.ReadAllBytes(font.Path));
                if (before.Installed) File.Replace(tmp, path, null); else File.Move(tmp, path);
                if (!File.Exists(trigger)) File.WriteAllText(trigger, Mark);
                WriteSwitch(registryKey, 1);
            }
            catch
            {
                File.Delete(tmp);
                if (!before.Installed) Remove(directory, registryKey);
                throw;
            }
        }

        /// <summary>恢复成更换前的字体。只删除本工具建的文件。</summary>
        public static void Remove(string directory, string registryKey)
        {
            State s = Read(directory);
            if (!s.Installed) return;
            File.Delete(Path.Combine(directory, Archive));
            string trigger = Path.Combine(directory, Trigger);
            if (File.Exists(trigger) && new FileInfo(trigger).Length == Mark.Length && File.ReadAllText(trigger) == Mark) File.Delete(trigger);
            if (ReadSwitch(registryKey) == 1) WriteSwitch(registryKey, s.OldSwitch); // 期间被别人改过就不动
        }

        private static int ReadSwitch(string registryKey)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(registryKey))
            {
                object v = k == null ? null : k.GetValue(Switch);
                if (v != null && !(v is int)) throw new InvalidDataException("注册表里的 " + Switch + " 类型不对，没有修改");
                return v == null ? -1 : (int)v;
            }
        }

        private static void WriteSwitch(string registryKey, int value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(registryKey))
            {
                if (value == -1) k.DeleteValue(Switch, false);
                else k.SetValue(Switch, value, RegistryValueKind.DWord);
            }
        }
    }

    /// <summary>游戏资源包（MPQ）：查有没有某个文件，以及生成只含一个文件的包。</summary>
    internal static class Mpq
    {
        private const int Slots = 16;
        private static readonly uint[] table = MakeTable();

        private static uint[] MakeTable()
        {
            var t = new uint[0x500];
            uint seed = 0x100001;
            for (int i = 0; i < 0x100; i++)
                for (int k = i; k < 0x500; k += 0x100)
                {
                    seed = (seed * 125 + 3) % 0x2AAAAB; uint high = (seed & 0xFFFF) << 16;
                    seed = (seed * 125 + 3) % 0x2AAAAB; t[k] = high | (seed & 0xFFFF);
                }
            return t;
        }

        private static uint Hash(string name, int type)
        {
            uint a = 0x7FED7FED, b = 0xEEEEEEEE;
            foreach (char ch in name.ToUpperInvariant()) { a = table[type * 0x100 + ch] ^ (a + b); b = ch + a + b + (b << 5) + 3; }
            return a;
        }

        private static void Crypt(uint[] data, string name, bool encrypt)
        {
            uint key = Hash(name, 3), seed = 0xEEEEEEEE;
            for (int i = 0; i < data.Length; i++)
            {
                seed += table[0x400 + (key & 0xFF)];
                uint before = data[i];
                data[i] ^= key + seed;
                key = ((~key << 21) + 0x11111111) | (key >> 11);
                seed = (encrypt ? before : data[i]) + seed + (seed << 5) + 3;
            }
        }

        public static bool Contains(string path, string name)
        {
            using (var r = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
            {
                if (r.BaseStream.Length < 32 || r.ReadUInt32() != 0x1A51504D) return false;
                r.BaseStream.Position = 16; uint at = r.ReadUInt32();
                r.BaseStream.Position = 24; uint count = r.ReadUInt32();
                if (count > 0x100000 || at + count * 16L > r.BaseStream.Length) return false;
                r.BaseStream.Position = at;
                var h = new uint[count * 4];
                Buffer.BlockCopy(r.ReadBytes(h.Length * 4), 0, h, 0, h.Length * 4);
                Crypt(h, "(hash table)", false);
                uint a = Hash(name, 1), b = Hash(name, 2);
                for (int i = 0; i < h.Length; i += 4) if (h[i] == a && h[i + 1] == b && h[i + 3] < 0xFFFFFFFE) return true;
                return false;
            }
        }

        /// <summary>文件不压缩。note 放在文件头之后，游戏不会读它。</summary>
        public static void Write(string path, byte[] note, string name, byte[] data)
        {
            var hash = new uint[Slots * 4];
            for (int i = 0; i < hash.Length; i++) hash[i] = 0xFFFFFFFF;
            int slot = (int)(Hash(name, 0) % Slots) * 4;
            hash[slot] = Hash(name, 1); hash[slot + 1] = Hash(name, 2); hash[slot + 2] = 0; hash[slot + 3] = 0;
            uint at = 32 + (uint)note.Length, size = (uint)data.Length, tables = at + size;
            var block = new uint[] { at, size, size, 0x80000000 };
            Crypt(hash, "(hash table)", true); Crypt(block, "(block table)", true);
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(0x1A51504D); w.Write(32); w.Write(tables + Slots * 16 + 16); w.Write((ushort)0); w.Write((ushort)3);
                w.Write(tables); w.Write(tables + Slots * 16); w.Write(Slots); w.Write(1);
                w.Write(note); w.Write(data);
                foreach (uint x in hash) w.Write(x);
                foreach (uint x in block) w.Write(x);
            }
        }
    }
}

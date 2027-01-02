using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace FarSeer
{
    /// <summary>
    /// 读取字体文件并判断游戏能不能用。游戏自带的字体组件很旧：打不开的字体会让它直接崩溃，所以必须先检查。
    /// </summary>
    internal sealed class FontFile
    {
        private const long MaxSize = 40 * 1024 * 1024; // 游戏是 32 位程序，会把整个字体读进内存
        private static readonly string[] Required = { "head", "hhea", "hmtx", "maxp", "loca", "glyf", "cmap" };
        private static readonly int[] Common = CommonHanzi();

        public string Path { get; private set; }
        public string Name { get; private set; }
        /// <summary>不能用的原因；null 表示可以用。</summary>
        public string Problem { get; private set; }
        /// <summary>基线以上部分占行高的比例。游戏按它定文字位置，原版字体是 0.86。</summary>
        public double Baseline { get; private set; }
        public bool Steady { get { return Baseline >= 0.84; } }

        private FontFile() { }

        public static FontFile Load(string path)
        {
            var f = new FontFile { Path = path, Name = System.IO.Path.GetFileNameWithoutExtension(path) };
            try { f.Problem = f.Read(); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is IndexOutOfRangeException)) throw;
                f.Problem = ex is UnauthorizedAccessException ? "没有权限读取" : "文件不完整或已损坏";
            }
            return f;
        }

        private string Read()
        {
            using (var s = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] head = Take(s, 0, 16);
                int start = 0;
                if (U32(head, 0) == 0x74746366) { start = (int)U32(head, 12); head = Take(s, start, 16); } // ttcf：字体合集，游戏用第一个
                uint kind = U32(head, 0);
                bool openType = kind == 0x4F54544F; // OTTO
                if (!openType && kind != 0x00010000 && kind != 0x74727565) return "不是 TrueType 字体";

                int count = U16(head, 4);
                byte[] dir = Take(s, start + 12, count * 16);
                var tables = new Dictionary<string, int[]>();
                for (int i = 0; i < count; i++)
                    tables[Encoding.ASCII.GetString(dir, i * 16, 4)] = new[] { (int)U32(dir, i * 16 + 8), (int)U32(dir, i * 16 + 12) };

                if (tables.ContainsKey("name")) ReadName(Take(s, tables["name"][0], tables["name"][1]));
                if (openType) return "OpenType（OTF）格式，游戏打不开";
                if (s.Length > MaxSize) return "文件太大（超过 40 MB）";
                if (tables.ContainsKey("fvar")) return "可变字体，游戏不支持";
                foreach (string t in Required) if (!tables.ContainsKey(t)) return "缺少必要的数据（" + t + "）";
                foreach (var t in tables.Values) if (t[0] < 0 || t[1] < 0 || (long)t[0] + t[1] > s.Length) return "文件不完整或已损坏";

                byte[] hhea = Take(s, tables["hhea"][0], 8);
                int up = (short)U16(hhea, 4), down = Math.Abs((int)(short)U16(hhea, 6));
                if (up <= 0) return "行高数据无效";
                Baseline = (double)up / (up + down);

                bool[] has = ReadCmap(Take(s, tables["cmap"][0], tables["cmap"][1]));
                if (has == null) return "没有游戏能用的 Unicode 编码表";
                int missing = Common.Count(c => !has[c]);
                if (missing == Common.Length) return "不包含中文";
                return missing > Common.Length / 100 ? "缺少 " + missing + " 个常用汉字" : null;
            }
        }

        /// <summary>取第一个 Unicode 编码表（格式 4），返回每个字符有没有字形。</summary>
        private static bool[] ReadCmap(byte[] b)
        {
            for (int i = 0, n = U16(b, 2); i < n; i++)
            {
                int platform = U16(b, 4 + i * 8), encoding = U16(b, 6 + i * 8), at = (int)U32(b, 8 + i * 8);
                if (!(platform == 3 && encoding == 1 || platform == 0) || U16(b, at) != 4) continue;
                var has = new bool[0x10000];
                int segments = U16(b, at + 6) / 2, end = at + 14, first = end + segments * 2 + 2, delta = first + segments * 2, range = delta + segments * 2;
                for (int k = 0; k < segments; k++)
                {
                    int last = U16(b, end + k * 2), from = U16(b, first + k * 2), add = U16(b, delta + k * 2), offset = U16(b, range + k * 2);
                    for (int c = from; c <= last && c < 0xFFFF; c++)
                    {
                        int glyph = c;
                        if (offset != 0)
                        {
                            glyph = U16(b, range + k * 2 + offset + (c - from) * 2);
                            if (glyph == 0) continue;
                        }
                        has[c] = ((glyph + add) & 0xFFFF) != 0;
                    }
                }
                return has;
            }
            return null;
        }

        /// <summary>优先取简体中文的完整名称，其次英文。</summary>
        private void ReadName(byte[] b)
        {
            int best = 0, strings = U16(b, 4);
            for (int i = 0, n = U16(b, 2); i < n; i++)
            {
                int r = 6 + i * 12, language = U16(b, r + 4), id = U16(b, r + 6);
                if (U16(b, r) != 3 || id != 4 && id != 1) continue;
                int score = (language == 0x804 ? 20 : language == 0x409 ? 10 : 5) + (id == 4 ? 1 : 0);
                if (score <= best) continue;
                string text = Encoding.BigEndianUnicode.GetString(b, strings + U16(b, r + 10), U16(b, r + 8)).Trim('\0', ' ');
                if (text.Length > 0) { Name = text; best = score; }
            }
        }

        /// <summary>这台电脑上安装的全部字体文件（系统的和当前用户的）。</summary>
        public static List<string> Installed()
        {
            var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            foreach (RegistryKey root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"))
                {
                    if (k == null) continue;
                    foreach (string name in k.GetValueNames())
                    {
                        string file = k.GetValue(name) as string;
                        if (string.IsNullOrEmpty(file) || file.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0) continue;
                        file = System.IO.Path.Combine(fonts, file);
                        if (File.Exists(file)) found.Add(file);
                    }
                }
            return found.ToList();
        }

        private static int[] CommonHanzi() // GB2312 的 6763 个汉字
        {
            var gb = Encoding.GetEncoding(936);
            var list = new List<int>();
            for (int a = 0xB0; a <= 0xF7; a++)
                for (int b = 0xA1; b <= 0xFE; b++)
                {
                    string s = gb.GetString(new[] { (byte)a, (byte)b });
                    if (s.Length == 1 && s[0] >= 0x4E00 && s[0] <= 0x9FFF) list.Add(s[0]);
                }
            return list.ToArray();
        }

        private static byte[] Take(Stream s, int at, int length)
        {
            if (at < 0 || length < 0 || (long)at + length > s.Length) throw new EndOfStreamException();
            var b = new byte[length];
            s.Position = at;
            for (int n = 0, k; n < length; n += k)
                if ((k = s.Read(b, n, length - n)) == 0) throw new EndOfStreamException();
            return b;
        }

        private static int U16(byte[] b, int i) { return b[i] << 8 | b[i + 1]; }
        private static uint U32(byte[] b, int i) { return (uint)b[i] << 24 | (uint)b[i + 1] << 16 | (uint)b[i + 2] << 8 | b[i + 3]; }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace FarSeer
{
    internal static class FontTests
    {
        private static Action<object, object, string> Eq;

        public static void Run(Action<object, object, string> eq)
        {
            Eq = eq;
            if (!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "simhei.ttf"))) { Console.WriteLine("SKIP 字体测试：这台电脑没有黑体"); return; }
            string dir = Path.Combine(Path.GetTempPath(), "farseer-font-" + Guid.NewGuid().ToString("N")), key = @"Software\FarSeer.Tests." + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(dir);
            try { Check(dir); Swap(dir, key); }
            finally { Directory.Delete(dir, true); Registry.CurrentUser.DeleteSubKeyTree(key, false); }
        }

        private static byte[] simhei;

        private static string Problem(string dir, byte[] data)
        {
            string p = Path.Combine(dir, "x.ttf");
            File.WriteAllBytes(p, data);
            return FontFile.Load(p).Problem;
        }

        // 把字体表目录里的某个表改名，相当于去掉它。
        private static byte[] Rename(byte[] font, string table, string to)
        {
            var b = (byte[])font.Clone();
            for (int i = 12; ; i += 16)
                if (Encoding.ASCII.GetString(b, i, 4) == table) { Encoding.ASCII.GetBytes(to).CopyTo(b, i); return b; }
        }

        private static void Check(string dir)
        {
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            FontFile f = FontFile.Load(Path.Combine(fonts, "simhei.ttf"));
            Eq(null, f.Problem, "SimHei usable"); Eq("黑体", f.Name, "Chinese name"); Eq(true, f.Steady, "SimHei line height matches the game");
            simhei = File.ReadAllBytes(f.Path);

            Eq("OpenType（OTF）格式，游戏打不开", Problem(dir, Encoding.ASCII.GetBytes("OTTO").Concat(simhei.Skip(4)).ToArray()), "OTF rejected");
            Eq("不包含中文", FontFile.Load(Path.Combine(fonts, "arial.ttf")).Problem, "Latin font rejected");
            Eq("可变字体，游戏不支持", Problem(dir, Rename(simhei, "name", "fvar")), "variable font rejected");
            Eq("缺少必要的数据（glyf）", Problem(dir, Rename(simhei, "glyf", "xxxx")), "font without outlines rejected");
            Eq("文件不完整或已损坏", Problem(dir, simhei.Take(simhei.Length / 2).ToArray()), "truncated font rejected");
            Eq("文件不完整或已损坏", Problem(dir, new byte[0]), "empty file rejected");
            Eq("不是 TrueType 字体", Problem(dir, Encoding.ASCII.GetBytes("this is just some text, not a font")), "text file rejected");
            Eq("文件不完整或已损坏", FontFile.Load(Path.Combine(dir, "missing.ttf")).Problem, "missing file rejected");
            Eq(true, FontFile.Installed().Any(p => p.EndsWith("simhei.ttf", StringComparison.OrdinalIgnoreCase)), "installed fonts listed");
        }

        private static object Switch(string key)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(key)) return k == null ? null : k.GetValue("Allow Local Files");
        }

        private static string Files(string dir) { return string.Join(",", Directory.GetFileSystemEntries(dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)); }
        private static string Fails(Action a) { try { a(); return "ok"; } catch (Exception ex) { return ex.GetType().Name; } }

        private static void Swap(string dir, string key)
        {
            string game = Path.Combine(dir, "game"), t = Path.Combine(game, "t.mpq"), teen = Path.Combine(game, "(teen)");
            Directory.CreateDirectory(game);
            Eq("游戏目录里没有 Game.dll", GameFont.Unsupported(game), "no game");
            File.WriteAllText(Path.Combine(game, "Game.dll"), "MZ other"); Eq("这个游戏版本不支持", GameFont.Unsupported(game), "other version");
            File.WriteAllText(Path.Combine(game, "Game.dll"), "MZ\0(teen)\0t.mpq\0"); Eq("只支持简体中文版的游戏", GameFont.Unsupported(game), "other language");
            Mpq.Write(Path.Combine(game, "War3Patch.mpq"), new byte[0], GameFont.Entry, new byte[] { 1 }); Eq(null, GameFont.Unsupported(game), "supported");
            Eq(false, Mpq.Contains(Path.Combine(game, "War3Patch.mpq"), "Fonts\\other.ttf"), "archive lookup is exact");
            const string original = "Game.dll,War3Patch.mpq", changed = "(teen),Game.dll,War3Patch.mpq,t.mpq";
            byte[] patch = File.ReadAllBytes(Path.Combine(game, "War3Patch.mpq"));

            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            FontFile hei = FontFile.Load(Path.Combine(fonts, "simhei.ttf")), kai = FontFile.Load(Path.Combine(fonts, "simkai.ttf"));
            foreach (object old in new object[] { null, 0, 1 })
            {
                string tag = " (switch was " + (old ?? "absent") + ")";
                using (var k = Registry.CurrentUser.CreateSubKey(key)) { k.DeleteValue("Allow Local Files", false); if (old != null) k.SetValue("Allow Local Files", old); }
                GameFont.Install(game, hei, key);
                Eq(changed, Files(game), "files added" + tag); Eq(1, Switch(key), "switch on" + tag);
                Eq("True False 黑体", State(game), "state" + tag);
                Eq(true, Mpq.Contains(t, GameFont.Entry), "font is in the archive" + tag);
                byte[] b = File.ReadAllBytes(t); Eq(true, b.Skip(288).Take(simhei.Length).SequenceEqual(simhei), "font stored unchanged" + tag);
                Eq(b.Length, BitConverter.ToInt32(b, 8), "archive size" + tag);
                if (kai.Problem == null) { GameFont.Install(game, kai, key); Eq("True False 楷体", State(game), "changed to another font" + tag); }
                GameFont.Remove(game, key);
                Eq(original, Files(game), "files removed" + tag); Eq(old, Switch(key), "switch restored" + tag);
            }
            Eq(true, patch.SequenceEqual(File.ReadAllBytes(Path.Combine(game, "War3Patch.mpq"))), "game archive untouched");

            // 别人的文件不动
            File.WriteAllText(t, "someone else"); Eq("False True ", State(game), "foreign archive");
            Eq("InvalidDataException", Fails(() => GameFont.Install(game, hei, key)), "foreign archive not overwritten");
            GameFont.Remove(game, key); Eq("someone else", File.ReadAllText(t), "foreign archive not removed"); File.Delete(t);
            File.WriteAllText(teen, "1"); GameFont.Install(game, hei, key); GameFont.Remove(game, key); Eq("1", File.ReadAllText(teen), "foreign trigger kept"); File.Delete(teen);

            // 中途失败时不留下半成品
            using (var k = Registry.CurrentUser.CreateSubKey(key)) k.DeleteValue("Allow Local Files", false);
            Directory.CreateDirectory(teen);
            Eq("UnauthorizedAccessException", Fails(() => GameFont.Install(game, hei, key)), "blocked install reports failure");
            Directory.Delete(teen); Eq(original, Files(game), "nothing left behind"); Eq(null, Switch(key), "switch untouched after failure");
            string bad = Path.Combine(dir, "bad.ttf"); File.WriteAllText(bad, "this is just some text, not a font");
            Eq("InvalidDataException", Fails(() => GameFont.Install(game, FontFile.Load(bad), key)), "unusable font refused"); Eq(original, Files(game), "nothing written for unusable font");
        }

        private static string State(string dir) { var s = GameFont.Read(dir); return s.Installed + " " + s.Foreign + " " + s.Name; }
    }
}

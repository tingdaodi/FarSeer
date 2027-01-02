using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FarSeer
{
    internal sealed class FakeActions : IActions
    {
        public readonly List<string> Log = new List<string>();
        public void ClickCell(int c, bool s, bool smart) { Log.Add("cell" + c + (smart ? "*" : "")); }
        public void UseItem(int i, bool s, bool smart) { Log.Add("item" + i + (smart ? "*" : "")); }
        public void NextProfile() { Log.Add("profile"); }
        public void UseProfile(string n) { Log.Add("use " + n); }
        public void TypeCheat() { Log.Add("cheat"); }
        public int Ignored;
        public void IgnoredWhilePaused() { Ignored++; }
        public void PreviewCells() { Log.Add("preview"); }
        public void CalibrationPoint() { Log.Add("cal"); }
        public void StateChanged(bool on) { Log.Add(on ? "on" : "off"); }
        public string Take() { string s = string.Join(",", Log); Log.Clear(); return s; }
    }

    internal static class Tests
    {
        private static int failed, passed;
        private const int Alt = 0xA4, Ctrl = 0xA2, Shift = 0xA0, Enter = 0x0D, Esc = 0x1B, Home = 0x24, Win = 0x5B;

        private static void Eq(object expected, object actual, string name)
        {
            if (Equals(expected, actual)) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL " + name + "\n  expected: " + expected + "\n  actual:   " + actual);
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            if (args.Length == 2 && args[0] == "--crash") { StabilityTests.Crash(args[1]); return 0; } // 由 StabilityTests 启动
            // 默认全部运行；--part logic|click|window 只运行一组。click 对时间敏感，不要和别的同时运行。
            int at = Array.IndexOf(args, "--part"); string part = at >= 0 && at + 1 < args.Length ? args[at + 1] : "";
            if (part == "" || part == "logic") { Keys_(); Grid(); Items(); ChatAndToggle(); Learn(); Misc(); Smart(); Profiles(); Resolution(); ConfigFile(); View(); Launch(); Icons(); FontTests.Run(Eq); }
            if (part == "" || part == "click") ClickTests.Run(Eq);
            if (args.Contains("--e2e")) E2E.Run(Eq);
            if (part == "" || part == "window") { FormTests.Run(Eq); StabilityTests.Run(Eq); TrayTests.Run(Eq); } // 会打开菜单，放在最后，以免影响上面测试窗口的焦点
            if (passed + failed == 0) { Console.WriteLine("没有这一组测试：" + part); return 1; }
            Console.WriteLine("passed " + passed + ", failed " + failed);
            return failed == 0 ? 0 : 1;
        }

        private static Engine Make(FakeActions a, Action<Config> edit = null)
        {
            var c = new Config { StartPaused = false };
            if (edit != null) edit(c);
            var e = new Engine(c, a);
            e.Activated(new int[0], true);
            return e;
        }

        private static bool Tap(Engine e, int vk, long t = 0)
        {
            bool s = e.OnKey(vk, true, t);
            Eq(s, e.OnKey(vk, false, t), "down/up swallowed together vk=" + vk);
            return s;
        }

        private static void Keys_()
        {
            foreach (string s in new[] { "Q", "Alt+Q", "Ctrl+Alt+Shift+F5", "Mouse4", "Num7", "NumPlus", "[", "=", "Space", "0" })
                Eq(s, KeyCombo.Parse(s).ToString(), "roundtrip " + s);
            Eq(null, KeyCombo.Parse(" "), "blank");
            bool threw = false;
            try { KeyCombo.Parse("Alt+Foo"); } catch (FormatException) { threw = true; }
            Eq(true, threw, "unknown key rejected");
            Eq(false, KeyCombo.IsBindable(Enter) || KeyCombo.IsBindable(Esc) || KeyCombo.IsBindable(1) || KeyCombo.IsBindable(Win), "reserved keys");
        }

        private static void Grid()
        {
            var a = new FakeActions(); var e = Make(a);
            foreach (char c in "MSHAGDFTQWER") { Eq(true, Tap(e, c), "grid swallow " + c); e.LeftClicked(); }
            Eq("cell0,cell1,cell2,cell3,cell4,cell5,cell6,cell7,cell8,cell9,cell10,cell11", a.Take(), "all 12 cells");
            e.OnKey('Q', true, 0); e.OnKey('Q', true, 0); e.OnKey('Q', true, 0); e.OnKey('Q', false, 0);
            Eq("cell8", a.Take(), "auto-repeat fires once");
            e.OnKey(Ctrl, true, 0); Eq(false, Tap(e, 'Q'), "Ctrl+Q passes"); Eq(false, Tap(e, '1'), "Ctrl+1 passes"); e.OnKey(Ctrl, false, 0);
            e.OnKey(Shift, true, 0); Eq(true, Tap(e, 'Q'), "Shift+Q queues"); e.OnKey(Shift, false, 0);
            Eq("cell8", a.Take(), "shift queue click");
            Eq(false, Tap(e, 'J'), "unbound passes");
        }

        private static void Items()
        {
            var a = new FakeActions(); var e = Make(a);
            e.OnKey(Alt, true, 0);
            foreach (char c in "QWASZX") Eq(true, Tap(e, c), "item " + c);
            e.OnKey(Alt, false, 0);
            Eq("item0,item1,item2,item3,item4,item5", a.Take(), "item slots");
            e = Make(a, c => { c.Items[0] = "Shift+Q"; c.Items[1] = "Mouse4"; });
            e.OnKey(Shift, true, 0); Tap(e, 'Q'); e.OnKey(Shift, false, 0); Tap(e, 5);
            Eq("item0,item1", a.Take(), "exact Shift beats extra Shift; mouse button");
        }

        private static void ChatAndToggle()
        {
            var a = new FakeActions(); var e = Make(a);
            e.OnKey(Enter, true, 0); e.OnKey(Enter, true, 0); e.OnKey(Enter, false, 0);
            Eq(true, e.Chat, "Enter repeat does not flip twice");
            Eq(false, Tap(e, 'Q'), "chat passes Q");
            e.OnKey(Alt, true, 0); Eq(false, Tap(e, 'Q'), "chat passes Alt+Q"); e.OnKey(Alt, false, 0);
            Tap(e, Enter); Eq(true, Tap(e, 'Q'), "remap after send");
            Tap(e, Enter); Tap(e, Esc); Eq(false, e.Chat, "Esc leaves chat");
            e.OnKey(Alt, true, 0); Tap(e, Enter); e.OnKey(Alt, false, 0); Eq(false, e.Chat, "Alt+Enter is not chat");
            a.Take();
            Tap(e, Enter); Tap(e, Home); Eq(true, e.On && !e.Chat, "toggle recovers from chat");
            Tap(e, Home); Eq(false, e.On, "toggle off"); Eq(false, Tap(e, 'Q'), "off passes"); Eq(1, a.Ignored, "ignored press reported"); Tap(e, 'J'); Eq(1, a.Ignored, "unbound not reported");
            Eq("on,off", a.Take(), "state events");
            e = Make(a, c => c.StartPaused = true); Eq(false, e.On, "new game starts paused");
            Tap(e, Home); e.Deactivated(); e.Activated(new int[0], false); Eq(true, e.On, "alt-tab keeps state");
            e.Activated(new int[0], true); Eq(false, e.On, "next game pauses again");
        }

        private static void Learn()
        {
            var a = new FakeActions(); var e = Make(a);
            Tap(e, 'T', 0); Tap(e, 'W', 100); Tap(e, 'W', 200); Eq("cell7,cell1,cell9", a.Take(), "learn then cast");
            Tap(e, 'T', 0); Tap(e, 'Q', 5000); Eq("cell7,cell8", a.Take(), "learn timeout");
            Tap(e, 'T', 0); Tap(e, Esc, 1); Tap(e, 'Q', 2); Eq("cell7,cell8", a.Take(), "Esc cancels learn");
            Tap(e, 'T', 0); e.LeftClicked(); Tap(e, 'Q', 2); Eq("cell7,cell8", a.Take(), "click cancels learn");
            e = Make(a, c => c.LearnRemap = false); Tap(e, 'T', 0); Tap(e, 'Q', 1); Eq("cell7,cell8", a.Take(), "learn remap off");
        }

        private static void Misc()
        {
            var a = new FakeActions(); var e = Make(a);
            Eq(true, Tap(e, Win), "Win blocked");
            Eq(false, Tap(Make(a, c => c.BlockWin = false), Win), "Win allowed");
            bool x, y;
            e.WantBars(out x, out y); Eq(false, x || y, "bars off");
            e.OnKey(Ctrl, true, 0); Tap(e, 0xDB); e.OnKey(Ctrl, false, 0);
            e.WantBars(out x, out y); Eq(true, x && !y, "ally bar toggled");
            Tap(e, Enter); e.WantBars(out x, out y); Eq(false, x || y, "bars released in chat"); Tap(e, Esc);
            e.Calibrating = true; Tap(e, 0x2D); Eq("cal", a.Take(), "calibration key");
            // System 进程（4）和 WAR3 一样拒绝被打开：必须仍能取得名称，且不误报为管理员。
            IntPtr system = Native.OpenProcess(0x1000, false, 4);
            if (system != IntPtr.Zero) { Native.CloseHandle(system); Console.WriteLine("SKIP 拒绝被打开的进程：当前权限能打开 System"); } // 例如自动构建的机器
            else
            {
                Eq("System", Native.ProcessName(4), "name of a process that refuses OpenProcess");
                Eq(false, Native.IsElevated(4), "refusal is not elevation");
            }
            e.OnKey(Alt, true, 0); e.Deactivated(); e.Activated(new int[0], false);
            Eq(true, Tap(e, 'Q'), "no stuck Alt"); Eq("cell8", a.Take(), "plain Q after alt-tab");
        }

        private static void Smart()
        {
            var a = new FakeActions();
            var e = Make(a, c => { c.SmartGrid[8] = true; c.SmartItems[1] = true; c.Items[1] = "2"; c.SmartItems[0] = true; });
            Tap(e, (int)Keys.Q); Tap(e, (int)Keys.W); Eq("cell8*,cell9", a.Take(), "smart only where enabled");
            e.OnKey(Shift, true, 0); Tap(e, (int)Keys.Q); e.OnKey(Shift, false, 0); Eq("cell8*", a.Take(), "smart with shift queue");
            e.OnKey(Ctrl, true, 0);
            Eq(true, Tap(e, (int)Keys.Q), "Ctrl = normal cast"); Eq(false, Tap(e, (int)Keys.W), "Ctrl+W still passes when not smart");
            Eq(false, Tap(e, 0x32), "Ctrl+2 stays control group even if smart");
            e.OnKey(Alt, true, 0); Tap(e, (int)Keys.Q); e.OnKey(Alt, false, 0); e.OnKey(Ctrl, false, 0);
            Eq("cell8,item0", a.Take(), "normal cast clicks without confirm");
            Tap(e, 0x32); Eq("item1*", a.Take(), "smart item");
            Tap(e, (int)Keys.T, 0); Tap(e, (int)Keys.Q, 1); Eq("cell7,cell0", a.Take(), "learning never auto-confirms");
            e.OnKey(Ctrl, true, 0); Tap(e, Home); Tap(e, 0x23); e.OnKey(Ctrl, false, 0); Eq("profile,cheat", a.Take(), "profile and cheat hotkeys");
            Tap(e, Home); a.Take(); e.OnKey(Ctrl, true, 0); Eq(true, Tap(e, 0x23), "cheat while paused"); Eq("cheat", a.Take(), "cheat while paused action");
            e.OnKey(Ctrl, false, 0); Tap(e, Enter); e.OnKey(Ctrl, true, 0); Eq(false, Tap(e, 0x23), "no cheat in chat"); e.OnKey(Ctrl, false, 0); Eq("", a.Take(), "no cheat in chat action");
            Tap(e, Enter); Tap(e, Home); a.Take();
            e.Typing = true; Eq(true, Tap(e, (int)Keys.J), "keys blocked while typing cheat"); e.Typing = false; Eq(false, Tap(e, (int)Keys.J), "keys pass again");
            Eq("True,True,False,False,False", string.Join(",", new[] { Runtime.IsTargetArea(.5, .5), Runtime.IsTargetArea(.1, .9), Runtime.IsTargetArea(.85, .9), Runtime.IsTargetArea(.5, .01), Runtime.IsTargetArea(1.2, .5) }), "target area");
        }

        private static void Profiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), "w3kh-" + Guid.NewGuid().ToString("N")), problem;
            Directory.CreateDirectory(dir);
            try
            {
                string p = Path.Combine(dir, "config.json"), x = Path.Combine(dir, "p.json");
                // V1.2 真实配置的样子：没有方案和智能施法字段
                File.WriteAllText(p, "{\"Grid\":[\"M\",\"S\",\"H\",\"A\",\"G\",\"D\",\"F\",\"T\",\"Q\",\"W\",\"E\",\"R\"],\"Items\":[\"\",\"2\",\"\",\"3\",\"\",\"4\"],\"ToggleKey\":\"Home\",\"AllyBarKey\":\"Ctrl+[\",\"EnemyBarKey\":\"Ctrl+]\",\"ClickDelayMs\":30,\"Version\":2}");
                var c = Config.Load(p, out problem);
                Eq(null, problem, "V1 config loads"); Eq("默认", c.ActiveProfile, "V1 keys become default profile"); Eq("2", c.Find("默认").Items[1], "V1 keys kept");
                c.Profiles.Add(c.Capture("五虎将后传")); c.Use("五虎将后传"); c.Grid[8] = "Z"; c.SmartGrid[8] = true; c.StoreActive(); c.Save(p);
                c = Config.Load(p, out problem);
                Eq("五虎将后传,Z,True", c.ActiveProfile + "," + c.Grid[8] + "," + c.SmartGrid[8], "active profile persists");
                c.Use("默认"); Eq("Q,False", c.Grid[8] + "," + c.SmartGrid[8], "profiles are independent");
                Config.ExportProfile(c.Find("五虎将后传"), x); var i = Config.ImportProfile(x);
                Eq("五虎将后传,Z", i.Name + "," + i.Grid[8], "export/import");
                File.WriteAllText(x, "{\"a\":1}"); bool threw = false; try { Config.ImportProfile(x); } catch (InvalidDataException) { threw = true; } Eq(true, threw, "bad profile file rejected");
                c.Profiles.Add(new Profile { Name = "坏" }); threw = false; try { c.Use("坏"); } catch (InvalidDataException) { threw = true; } Eq(true, threw, "incomplete profile rejected");
            }
            finally { Directory.Delete(dir, true); }

            // 改名和直达键
            var d = new Config { Version = 3 }; d.Normalize();
            d.Profiles.Add(new Config { DirectKey = "F2" }.Capture("B")); d.DirectKey = "F1"; d.StoreActive();
            Eq("False,False,False,True", d.Rename("默认", "B") + "," + d.Rename("默认", " ") + "," + d.Rename("没有", "C") + "," + d.Rename("默认", "A"), "rename refuses duplicate, blank and unknown");
            Eq("A,A,B", d.ActiveProfile + "," + string.Join(",", d.Profiles.Select(q => q.Name)), "renamed, still active");
            Eq("", string.Join("；", d.Validate(null)), "different direct keys allowed");
            d.Use("B"); Eq("F2", d.DirectKey, "direct key follows profile"); d.Use("A"); Eq("F1", d.DirectKey, "direct key back");
            d.DirectKey = "F2"; Eq(1, d.Validate(null).Count, "two profiles cannot share a direct key");
            d.DirectKey = "Q"; Eq(1, d.Validate(null).Count, "direct key cannot be a cell of its own profile");
            d.DirectKey = "F1"; d.Find("B").Items[2] = "F1"; Eq(1, d.Validate(null).Count, "direct key cannot be a cell of another profile"); d.Find("B").Items[2] = "";
            d.DirectKey = "Home"; Eq(1, d.Validate(null).Count, "direct key cannot be the toggle"); d.DirectKey = "F1"; d.StoreActive();

            var act = new FakeActions(); d.StartPaused = false; var en = new Engine(d, act); en.Activated(new int[0], true);
            Eq(true, Tap(en, 0x71) && Tap(en, 0x70), "direct keys swallowed"); Eq("use B,use A", act.Take(), "direct keys switch");
            Tap(en, Enter); Eq(false, Tap(en, 0x71), "direct key passes in chat"); Tap(en, Enter);
            Tap(en, Home); act.Take(); Eq(false, Tap(en, 0x71), "direct key passes while paused"); Eq("", act.Take(), "no switch while paused");
        }

        private static void Resolution()
        {
            string key = @"Software\FarSeer.Test." + Guid.NewGuid().ToString("N"); // 测试专用，不碰游戏设置；同时运行几份也不冲突
            try
            {
                Eq(Size.Empty, GameSettings.ReadResolution(key), "no setting");
                GameSettings.WriteResolution(key, new Size(1920, 1080)); Eq(new Size(1920, 1080), GameSettings.ReadResolution(key), "resolution roundtrip");
                var modes = GameSettings.SupportedResolutions();
                Console.WriteLine("modes: " + modes.Count + ", max " + (modes.Count > 0 ? modes[0].ToString() : "-"));
                Eq(true, modes.Count > 0 && modes.All(m => m.Width < 20000 && m.Height < 20000), "display modes sane");
            }
            finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, false); }
        }

        private static void ConfigFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "w3kh-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string p = Path.Combine(dir, "config.json"), problem;
                var c = new Config(); c.Grid[0] = "Ctrl+\\"; c.GridLeft = 0.5; c.Save(p); c.Save(p);
                var r = Config.Load(p, out problem);
                Eq(null, problem, "load ok"); Eq("Ctrl+\\", r.Grid[0], "saved key"); Eq(0.5, r.GridLeft, "saved number");
                Eq(0, new Config().Validate(null).Count, "defaults valid");
                c = new Config(); c.Grid[1] = "Q"; Eq(1, c.Validate(null).Count, "duplicate rejected");
                var w = new List<string>(); c = new Config(); c.Items[0] = "1"; c.Validate(w); Eq(1, w.Count, "digit warning");
                c = new Config { ClickDelayMs = 15 }; c.Save(p); r = Config.Load(p, out problem);
                Eq(30, r.ClickDelayMs, "old default delay migrated"); r.ClickDelayMs = 15; r.Save(p);
                Eq(15, Config.Load(p, out problem).ClickDelayMs, "chosen delay kept");
                foreach (bool on in new[] { true, false })
            {
                new Config { Version = 2, ViewHeightOn = on }.Save(p);
                Eq(on + ",3", Config.Load(p, out problem).FixText + "," + Config.Load(p, out problem).Version, "text fix follows older memory settings");
            }
            new Config { Version = 3, ViewHeightOn = true }.Save(p); Eq(false, Config.Load(p, out problem).FixText, "text fix stays off when turned off");
            File.WriteAllText(p, "{ broken"); Config.Load(p, out problem);
                Eq(true, problem != null && File.Exists(p + ".bad"), "corrupt file backed up");
            }
            finally { Directory.Delete(dir, true); }
        }

        private static void Icons()
        {
            Eq("Eye", new Config().Icon, "default icon"); Eq(AppIcon.Names.Length, AppIcon.Titles.Length, "every icon has a title");
            var seen = new HashSet<string>();
            foreach (string name in AppIcon.Names)
                foreach (int size in new[] { 16, 24, 32, 72, 256 })
                    using (var b = AppIcon.Draw(name, size))
                    {
                        Eq(size, b.Width, name + " size"); Eq(255, (int)b.GetPixel(size / 2, size / 2).A, name + " " + size + " opaque centre");
                        Eq(0, (int)b.GetPixel(0, 0).A, name + " " + size + " transparent corner");
                        if (size == 32) seen.Add(string.Join(",", from x in Enumerable.Range(0, 32) from y in Enumerable.Range(0, 32) select b.GetPixel(x, y).ToArgb()));
                    }
            Eq(AppIcon.Names.Length, seen.Count, "icons all differ");
            foreach (string bad in new[] { null, "", "eye", "..\\x" }) Eq("Eye", AppIcon.Valid(bad), "unknown icon falls back");

            string path = Path.Combine(Path.GetTempPath(), "FarSeer.icon." + Guid.NewGuid().ToString("N") + ".json"), problem;
            try
            {
                new Config { Icon = "Wolf" }.Save(path); Eq("Wolf", Config.Load(path, out problem).Icon, "icon saved"); Eq(null, problem, "icon config ok");
                File.WriteAllText(path, File.ReadAllText(path).Replace("\"Icon\"", "\"Other\"")); Eq("Eye", Config.Load(path, out problem).Icon, "older config gets default icon"); Eq(null, problem, "older config ok");
            }
            finally { File.Delete(path); }
        }

        private static void Launch()
        {
            string dir = Path.Combine(Path.GetTempPath(), "w3kh-" + Guid.NewGuid().ToString("N")), sub = Path.Combine(dir, "YY");
            Directory.CreateDirectory(sub);
            try
            {
                Eq("", Launcher.Resolve(dir), "no game"); Eq("", Launcher.Resolve(null), "no registry value"); Eq("", Launcher.Resolve("C:\\<bad>|"), "bad path");
                File.WriteAllText(Path.Combine(sub, "War3.exe"), ""); Eq(Path.Combine(sub, "War3.exe"), Launcher.Resolve(sub), "only choice");
                File.WriteAllText(Path.Combine(dir, "War3.exe"), ""); File.WriteAllText(Path.Combine(dir, "Game.dll"), "");
                Eq(Path.Combine(dir, "War3.exe"), Launcher.Resolve(sub + "\\"), "YY subfolder resolves to the real game folder");
            }
            finally { Directory.Delete(dir, true); }
            Console.WriteLine("detected game: " + Launcher.Detect());
        }

        private static string Bytes(FakeMemory m, int rva, int n) { return BitConverter.ToString(m.Data, rva, n); }
        private static string Rejected(Func<PatchResult> a) { try { return a().Problems.Count > 0 ? "rejected" : "accepted"; } catch (ArgumentOutOfRangeException) { return "range"; } }
        private static string Rejected(Action a) { try { a(); return "accepted"; } catch (UnsupportedGameException) { return "rejected"; } catch (ArgumentOutOfRangeException) { return "range"; } }

        private static FakeMemory Image(uint at, uint stamp, uint size, int[] heights, int code, string original, int constant)
        {
            var m = new FakeMemory(at, (int)size);
            BitConverter.GetBytes(0x100).CopyTo(m.Data, 60);
            BitConverter.GetBytes(stamp).CopyTo(m.Data, 0x108); BitConverter.GetBytes(size).CopyTo(m.Data, 0x150);
            foreach (int h in heights) BitConverter.GetBytes(1650f).CopyTo(m.Data, h);
            m.Put(code, original); m.Put(constant, "CC CC CC CC");
            return m;
        }

        private static void View()
        {
            const uint at = 0x10000000; // 故意不用默认加载地址
            var a = Image(at, 0x56BD0E1C, 0xCD8000, new[] { 0x9714D0, 0x3434D5, 0x344BD9 }, 0xD3267,
                "C7 46 0C 00 00 00 00 F3 0F 59 4D 0C C7 46 1C 00 00 00 00 C7 46 2C 00 00 80 3F C7 46 3C 00 00 00 00", 0xD32D4);
            var b = Image(at, 0x4B88323B, 0xBD4000, new[] { 0x9485BC }, 0x7B6EFE, "D8 4C 24 10 D9 5C 24 10 D9 44 24 10", 0x7B6F68);
            a.Put(0x1C82AA, "8B 46 30 8B 40 38 A8 08 77 5E A8 02 76 22"); b.Put(0x3B1552, "8B 46 30 8B 40 38 A8 08 77 5E A8 02 76 22");
            foreach (int f in new[] { 0x1E0B79, 0x1E0BAB }) a.Put(f, "FF 75 08 8B 49 34 E8");
            foreach (int f in new[] { 0x3BBD20, 0x3BBD50 }) b.Put(f, "8B 44 24 04 8B 0D");
            a.Put(0xE09C9, "89 4D 0C 39 4D 10 76 76 8B 47 44 3B C8 73 1E 8B 4D F0 8D 04 8D 00 00 00 00 50 6A 00 56 E8 CF 0C 69 00 83 C4 0C 81 C6 00 04 00 00 EB 42 75 43 8B 55 E8 03 D0 3B CA 73 3A 2B D1 03 CA 89 4D 0C 33 C0 39 47 28 76 1D 90 8A 0C 18 84 C9 74 0F 0F BE C9 C1 E1 18 81 C9 FF FF FF 00 89 0C 86 40 3B 47 28 72 E4 03 5D E4 81 C6 00 04 00 00 4A 75 D0 8B 4D 0C 41 89 4D 0C 3B 4D 10 72 8D 8B 55 18");
            b.Put(0x7C2544, "33 DB 85 C9 89 44 24 1C 76 76 8B FF 8B 47 44 3B D8 73 18 8B 4C 24 1C 51 6A 00 56 E8 FE F3 01 00 83 C4 0C 81 C6 00 04 00 00 EB 46 75 44 8B 54 24 20 03 C2 3B D8 73 3A 2B C3 8B D0 03 DA 33 C0 39 47 28 76 1E 8A 0C 28 84 C9 74 0F 0F BE C9 C1 E1 18 81 C9 FF FF FF 00 89 0C 86 83 C0 01 3B 47 28 72 E2 03 6C 24 24 81 C6 00 04 00 00 83 EA 01 75 CC 8B 4C 24 38 83 C3 01 3B D9 72 90 8B 54 24 34");
            byte[] a0 = (byte[])a.Data.Clone(), b0 = (byte[])b.Data.Clone();

            new ViewPatch(a, at).Apply(1650, 1); Eq(0, a.Writes, "defaults write nothing");
            new ViewPatch(a, at).Apply(2000, 1.5f);
            Eq(2000f, BitConverter.ToSingle(a.Data, 0x344BD9), "height written");
            Eq("33-C0-89-46-0C-F3-0F-59-4D-0C-F3-0F-59-0D-D4-32-0D-10-89-46-1C-C7-46-2C-00-00-80-3F-89-46-3C-66-90", Bytes(a, 0xD3267, 33), "1.27a code");
            Eq(1.5f, BitConverter.ToSingle(a.Data, 0xD32D4), "factor written");
            int w = a.Writes; new ViewPatch(a, at).Apply(2000, 1.5f); Eq(w, a.Writes, "same settings write nothing");
            new ViewPatch(a, at).Apply(3000, 1.2f); new ViewPatch(a, at).Apply(1650, 1);
            Eq(true, a.Data.SequenceEqual(a0), "1.27a restored byte for byte");

            new ViewPatch(b, at).Apply(2500, 1.3333f);
            Eq("D8-4C-24-10-D8-0D-68-6F-7B-10-66-90", Bytes(b, 0x7B6EFE, 12), "1.24e code");
            new ViewPatch(b, at).Apply(1650, 1); Eq(true, b.Data.SequenceEqual(b0), "1.24e restored byte for byte");

            foreach (var x in new[] { new { m = a, o = a0, rva = 0x1C82AA, fog = new[] { 0x1E0B79, 0x1E0BAB }, zero = "6A-00-90-8B-49-34-E8" }, new { m = b, o = b0, rva = 0x3B1552, fog = new[] { 0x3BBD20, 0x3BBD50 }, zero = "33-C0-66-90-8B-0D" } })
            {
                var patch = new ViewPatch(x.m, at); patch.Apply(1650, 1, true);
                Eq("8B-46-30-B0-04-90-A8-08-77-5E-A8-02-76-22", Bytes(x.m, x.rva, 14), "reveal code " + patch.VersionName);
                Eq("True,True,False,False", patch.InCode(at + (uint)x.rva) + "," + patch.InCode(at + (uint)x.rva + 13) + "," + patch.InCode(at + (uint)x.rva + 14) + "," + patch.InCode(at - 1), "reveal code range");
                foreach (int f in x.fog)
                {
                    Eq(x.zero, Bytes(x.m, f, (x.zero.Length + 1) / 3), "map script cannot turn fog back on " + patch.VersionName);
                    Eq("True,False", patch.InCode(at + (uint)f) + "," + patch.InCode(at + (uint)f - 1), "fog code range");
                }
                patch.Apply(1650, 1); Eq(true, x.m.Data.SequenceEqual(x.o), "reveal restored byte for byte");
            }

            foreach (var x in new[] { new { m = a, o = a0, rva = 0xE09C9, code = "57-56-8B-FE-83-7D-F4-00-74-03-83-EF-04-8B-55-10-85-D2-74-12-8B-4D-F0-33-C0-57-F3-AB-5F-81-C7-00-04-00-00-4A-EB-EA-5E-5F-8B-47-44-8B-55-10-2B-D0-76-39-3B-55-E8-76-03-8B-55-E8-C1-E0-0A-03-F0-85-D2-74-28-33-C0-3B-47-28-73-15-0F-B6-0C-18-C1-E1-18-74-09-81-C9-FF-FF-FF-00-89-0C-86-40-EB-E6-03-5D-E4-81-C6-00-04-00-00-4A-EB-D4-8B-55-18-90-90-90-90-90-90-90-90-90-90-90-90-90-90-90-90" }, new { m = b, o = b0, rva = 0x7C2544, code = "57-8B-FE-83-7C-24-4C-00-74-03-83-EF-04-8B-54-24-3C-85-D2-74-13-8B-4C-24-2C-33-C0-57-F3-AB-5F-81-C7-00-04-00-00-4A-EB-E9-5F-8B-47-44-8B-54-24-38-2B-D0-76-3C-3B-54-24-20-76-04-8B-54-24-20-C1-E0-0A-03-F0-85-D2-74-29-33-C0-3B-47-28-73-15-0F-B6-0C-28-C1-E1-18-74-09-81-C9-FF-FF-FF-00-89-0C-86-40-EB-E6-03-6C-24-24-81-C6-00-04-00-00-4A-EB-D3-8B-54-24-34-8B-4C-24-38-90-90-90-90-90-90-90-90" } })
            {
                int n = (x.code.Length + 1) / 3;
                var patch = new ViewPatch(x.m, at); patch.Apply(1650, 1, false, true);
                Eq(x.code, Bytes(x.m, x.rva, n), "text fix code " + patch.VersionName);
                Eq("False,True,True,False", patch.InCode(at + (uint)x.rva - 1) + "," + patch.InCode(at + (uint)x.rva) + "," + patch.InCode(at + (uint)(x.rva + n - 1)) + "," + patch.InCode(at + (uint)(x.rva + n)), "text code range");
                patch.Apply(1650, 1); Eq(true, x.m.Data.SequenceEqual(x.o), "text fix restored byte for byte");
            }

            // 扩大字库缓存：两处引用常数的指令里是地址，要随 Game.dll 的加载位置变化
            var big = Image(at, 0x56BD0E1C, 0xCD8000, new[] { 0x9714D0, 0x3434D5, 0x344BD9 }, 0xD3267, "C7 46 0C 00 00 00 00 F3 0F 59 4D 0C C7 46 1C 00 00 00 00 C7 46 2C 00 00 80 3F C7 46 3C 00 00 00 00", 0xD32D4);
            foreach (int r in new[] { 0x1C82AA, 0x1E0B79, 0x1E0BAB, 0xE09C9 }) Array.Copy(a0, r, big.Data, r, 126);
            big.Put(0xD8349, "BA 00 01 00 00"); big.Put(0xD902F, "B8 FF 00 00 00"); big.Put(0xD90DC, "F3 0F 10 0D 14 BE 95 10"); big.Put(0xD913A, "F3 0F 58 1D A4 65 B6 10 F3 0F 5C 15 A4 65 B6 10");
            big.Put(0xDA7C8, "B8 00 01 00 00"); big.Put(0xDA7E6, "C7 44 01 F0 00 01 00 00"); big.Put(0xDDA6A, "C1 E0 08 2D 00 01 00 00"); big.Put(0xDDB70, "8B 84 88 FC 03 00 00"); big.Put(0xDDBB2, "8B 84 88 04 04 00 00");
            big.Put(0xDDBF2, "8B BC 88 FC 07 00 00"); big.Put(0xDDC2C, "8B B4 88 00 08 00 00"); big.Put(0xDDC67, "8B 84 88 04 08 00 00"); big.Put(0xDDCB2, "8B 8C 91 00 04 00 00"); big.Put(0xDDCFB, "81 45 F8 00 01 00 00");
            big.Put(0xDDD17, "C1 E1 08"); big.Put(0xDDD58, "81 C3 00 04 00 00"); big.Put(0xE0910, "C7 00 00 04 00 00"); big.Put(0xE0965, "C1 E0 08"); big.Put(0xE11DC, "68 00 01 00 00 68 00 01 00 00");
            byte[] big0 = (byte[])big.Data.Clone(); var bp = new ViewPatch(big, at);
            BitConverter.GetBytes(0x1234560).CopyTo(big.Data, 0xB6655C); Eq("False,False", bp.Enlarge() + "," + bp.Enlarged, "too late once a font exists"); Eq(0, big.Writes, "too late writes nothing");
            BitConverter.GetBytes(unchecked((int)0x9049AAA7)).CopyTo(big.Data, 0xB6655C);
            big.Data[0xE11DD] ^= 1; Eq("rejected", Rejected(() => bp.Enlarge()), "odd font code rejected"); Eq(0, big.Writes, "odd font code: nothing written"); big.Data[0xE11DD] ^= 1;
            Eq("True,True", bp.Enlarge() + "," + bp.Enlarged, "font cache enlarged"); w = big.Writes; Eq(true, bp.Enlarge(), "enlarge twice"); Eq(w, big.Writes, "second time writes nothing");
            Eq("F3-0F-10-0D-A4-65-B6-10", Bytes(big, 0xD90DC, 8), "address follows module"); Eq("F3-0F-58-1D-D4-D4-95-10-F3-0F-5C-15-D4-D4-95-10", Bytes(big, 0xD913A, 16), "both addresses follow module");
            Eq("True,True,False", bp.InCode(at + 0xD8349) + "," + bp.InCode(at + 0xE11E5) + "," + bp.InCode(at + 0xE11E6), "font code range");
            byte[] big1 = (byte[])big.Data.Clone(); bp.Apply(2000, 1.5f, true, true); bp.Apply(1650, 1); Eq(true, big.Data.SequenceEqual(big1), "restore keeps the enlarged cache consistent");
            big.Data[0xDDD19] = 8; Eq("rejected", Rejected(() => bp.Apply(1650, 1, false, true)), "half enlarged rejected");
            Eq("rejected", Rejected(() => new ViewPatch(b, at).Enlarge()), "1.24e without the font code rejected"); Eq(true, b.Data.SequenceEqual(b0), "1.24e rejected: nothing changed");
            var old = Image(at, 0x4B88323B, 0xBD4000, new[] { 0x9485BC }, 0x7B6EFE, "D8 4C 24 10 D9 5C 24 10 D9 44 24 10", 0x7B6F68);
            foreach (int r in new[] { 0x3B1552, 0x3BBD20, 0x3BBD50, 0x7C2544 }) Array.Copy(b0, r, old.Data, r, 128);
            old.Put(0x7C3C60, "BA 00 01 00 00"); old.Put(0x7BD3B1, "B8 FF 00 00 00"); old.Put(0x7BC19C, "CC CC CC CC"); old.Put(0x7BC0F9, "DD 05 88 3A 95 10"); old.Put(0x7BC136, "D9 05 D4 2F AC 10");
            old.Put(0x7C53DC, "B8 00 01 00 00"); old.Put(0x7C5403, "C7 04 10 00 01 00 00"); old.Put(0x7BC2E2, "C1 E7 08"); old.Put(0x7C24C8, "C1 E6 08");
            foreach (int r in new[] { 0x7BC23F, 0x7BC2A6, 0x7BC3BE, 0x7BC45F }) old.Put(r, "C1 E0 08");
            foreach (int r in new[] { 0x7BC31F, 0x7BC40C, 0x7BC53B }) old.Put(r, "C1 E1 08");
            old.Put(0x7BC510, "81 44 24 20 00 01 00 00"); old.Put(0x7BC578, "81 C5 00 04 00 00"); old.Put(0x7C2482, "C7 00 00 04 00 00"); old.Put(0x7BC7AE, "68 00 01 00 00 68 00 01 00 00");
            var op = new ViewPatch(old, at); BitConverter.GetBytes(0x1234560).CopyTo(old.Data, 0xAC2ADC);
            Eq("True,False,False", op.CanEnlarge + "," + op.Enlarge() + "," + op.Enlarged, "1.24e too late once a font exists"); Eq(0, old.Writes, "1.24e too late writes nothing");
            BitConverter.GetBytes(unchecked((int)0x90000000)).CopyTo(old.Data, 0xAC2ADC);
            old.Data[0x7BC7B0] ^= 1; Eq("rejected", Rejected(() => op.Enlarge()), "1.24e odd font code rejected"); Eq(0, old.Writes, "1.24e odd font code: nothing written"); old.Data[0x7BC7B0] ^= 1;
            Eq("True,True", op.Enlarge() + "," + op.Enlarged, "1.24e font cache enlarged");
            Eq("D9-05-D4-2F-AC-10 D9-05-9C-C1-7B-10", Bytes(old, 0x7BC0F9, 6) + " " + Bytes(old, 0x7BC136, 6), "1.24e addresses follow module"); Eq(1 / 1024f, BitConverter.ToSingle(old.Data, 0x7BC19C), "1.24e half pixel");
            byte[] old1 = (byte[])old.Data.Clone(); op.Apply(2000, 1.5f, true, true); op.Apply(1650, 1); Eq(true, old.Data.SequenceEqual(old1), "1.24e restore keeps the enlarged cache consistent");
            old.Data[0x7BC2A8] = 8; Eq("rejected", Rejected(() => op.Apply(1650, 1, false, true)), "1.24e half enlarged rejected");

            w = a.Writes;
            a.Data[0xE09D0] ^= 1; Eq("rejected", Rejected(() => new ViewPatch(a, at).Apply(1650, 1, false, true)), "odd text code rejected"); a.Data[0xE09D0] ^= 1;
            a.Data[0x1C82AD] ^= 1; Eq("rejected", Rejected(() => new ViewPatch(a, at).Apply(1650, 1, true)), "odd visibility code rejected"); a.Data[0x1C82AD] ^= 1;
            a.Data[0x1E0BAB] ^= 1; Eq("rejected", Rejected(() => new ViewPatch(a, at).Apply(1650, 1, true)), "odd fog code rejected"); a.Data[0x1E0BAB] ^= 1;
            a.Data[0xD3270] ^= 1; Eq("rejected", Rejected(() => new ViewPatch(a, at).Apply(1650, 1.5f)), "changed code rejected"); a.Data[0xD3270] ^= 1;
            a.Data[0xD32D5] = 0; Eq("rejected", Rejected(() => new ViewPatch(a, at).Apply(1650, 1.5f)), "used padding rejected"); a.Data[0xD32D5] = 0xCC;
            a.Data[0x344BDC] = 0; Eq("rejected", Rejected(() => new ViewPatch(a, at).Apply(2000, 1)), "odd height rejected"); a.Data[0x344BDC] = 0x44;
            a.Data[0x108] ^= 1; Eq("rejected", Rejected(() => new ViewPatch(a, at)), "other version rejected"); a.Data[0x108] ^= 1;
            Eq("range", Rejected(() => new ViewPatch(a, at).Apply(float.NaN, 1)), "NaN rejected");
            Eq(w, a.Writes, "rejection never writes");
            StabilityTests.View(Eq, a, at);

            Eq(1f, ViewPatch.WideFactor(1024, 768), "4:3 factor"); Eq(1f, ViewPatch.WideFactor(1280, 1024), "narrow factor");
            Eq(1.3333f, (float)Math.Round(ViewPatch.WideFactor(3840, 2160), 4), "16:9 factor");
            var c = new Config(); Eq(false, c.ViewHeightOn || c.WideFix || c.RevealMap || c.FixText, "memory features off by default"); Eq(false, c.ViewWheel, "wheel off by default");
            c.ViewWheel = true; Eq(true, c.Clone().ViewWheel, "wheel setting kept");
            c.ViewHeight = 9000; Eq(1, c.Validate(null).Count, "silly height rejected");
            int looked = 0;
            using (var v = new GameView(new Config(), () => { looked++; return IntPtr.Zero; })) { v.Refresh(); Eq("0,False", looked + "," + v.NeedsAdmin, "off: game never looked at"); }
        }
    }
    /// <summary>只含文件头和待修改位置的假 Game.dll 映像。</summary>
    internal sealed class FakeMemory : IMemory
    {
        public readonly byte[] Data; public int Writes; private readonly uint at;
        public Func<int, bool> Broken = rva => false; // 哪些位置写不进去
        public FakeMemory(uint at, int size) { this.at = at; Data = new byte[size]; }
        public byte[] Read(uint a, int n) { return Data.Skip((int)(a - at)).Take(n).ToArray(); }
        public void Write(uint a, byte[] d) { if (Broken((int)(a - at))) throw new System.ComponentModel.Win32Exception(299); Writes++; d.CopyTo(Data, (int)(a - at)); }
        public void Put(int rva, string hex) { foreach (string h in hex.Split(' ')) Data[rva++] = Convert.ToByte(h, 16); }
    }
    /// <summary>真实钩子 + 真实 SendInput，目标是一个模拟的游戏窗口。</summary>
    internal static class E2E
    {
        private sealed class FakeGame : Form
        {
            public readonly List<string> Log = new List<string>();
            private Point hover;
            public FakeGame()
            {
                Text = "FarSeer 端到端测试窗口（请勿操作）"; ClientSize = new Size(1000, 750);
                StartPosition = FormStartPosition.CenterScreen; TopMost = true;
            }
            protected override void WndProc(ref Message m)
            {
                int vk = (int)(m.WParam.ToInt64() & 0xFFFF);
                if (m.Msg == 0x100 || m.Msg == 0x104) lock (Log) Log.Add("D" + vk.ToString("X"));
                if (m.Msg == 0x101 || m.Msg == 0x105) lock (Log) Log.Add("U" + vk.ToString("X"));
                if (m.Msg == 0x200) hover = PointToClient(Cursor.Position); // 与游戏一样：移动时读实时位置
                if (m.Msg == 0x201)
                {
                    if (Math.Abs(hover.X - (short)(m.LParam.ToInt64() & 0xFFFF)) > 3) lock (Log) Log.Add("MISS:" + (hover.X - (short)(m.LParam.ToInt64() & 0xFFFF)) + "," + (hover.Y - (short)(m.LParam.ToInt64() >> 16)));
                    int l = unchecked((int)m.LParam.ToInt64());
                    double x = (short)(l & 0xFFFF) / (double)ClientSize.Width, y = (short)(l >> 16) / (double)ClientSize.Height;
                    lock (Log) Log.Add("C" + Math.Round((x - 0.796) / 0.164 * 3) + "," + Math.Round((y - 0.812) / 0.146 * 2));
                }
                if (m.Msg == 0x102 && (m.LParam.ToInt64() & 0xFF0000) == 0) lock (Log) Log.Add("K" + (char)vk); // 不是键盘打出来的字符
                if (m.Msg == 0x20A) lock (Log) Log.Add("W" + (short)(m.WParam.ToInt64() >> 16) + ((m.WParam.ToInt64() & 8) != 0 ? "c" : ""));
                base.WndProc(ref m);
            }
            public string Take() { lock (Log) { string s = string.Join(" ", Log); Log.Clear(); return s; } }
        }

        private static IntPtr hwnd;
        // 只统计测试期间有没有人在动键鼠（次数），用于判断结果是否受干扰。
        private static int realMouse, realKeys;
        private static Native.HookProc watchKeys, watchMouse;

        private static void WatchUser()
        {
            watchKeys = (c, w, l) =>
            {
                if (c >= 0 && (((Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT))).flags & 0x10) == 0) realKeys++;
                return Native.CallNextHookEx(IntPtr.Zero, c, w, l);
            };
            watchMouse = (c, w, l) =>
            {
                if (c >= 0 && (((Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.MSLLHOOKSTRUCT))).flags & 1) == 0) realMouse++;
                return Native.CallNextHookEx(IntPtr.Zero, c, w, l);
            };
            IntPtr mod = Native.GetModuleHandle(null);
            Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, watchKeys, mod, 0);
            Native.SetWindowsHookEx(Native.WH_MOUSE_LL, watchMouse, mod, 0);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Native.POINT p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        private static string ClassOf(IntPtr h) { var sb = new System.Text.StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }

        private static void Key(int vk, bool down)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != hwnd)
            {
                int pid; Native.GetWindowThreadProcessId(fg, out pid);
                throw new Exception("发送 " + vk.ToString("X") + " 前测试窗口失去焦点，当前前台：" + Native.ProcessName(pid) + " [" + ClassOf(fg) + "] 句柄 " + fg + " 测试窗口 " + hwnd
                    + "；真实鼠标事件 " + realMouse + " 次，真实键盘事件 " + realKeys + " 次");
            }
            var i = new Native.INPUT { type = 1 };
            i.u.ki.wVk = (ushort)vk; i.u.ki.wScan = (ushort)Native.MapVirtualKey((uint)vk, 0); i.u.ki.dwFlags = down ? 0u : 2u;
            Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));
            Thread.Sleep(30);
        }
        private static void Tap(int vk) { Key(vk, true); Key(vk, false); Thread.Sleep(150); }
        private static void Wheel(int delta)
        {
            var i = new Native.INPUT { type = 0 }; i.u.mi.dwFlags = 0x0800; i.u.mi.mouseData = delta;
            Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT)));
            Thread.Sleep(60);
        }

        public static void Run(Action<object, object, string> eq)
        {
            FakeGame game = null;
            var shown = new ManualResetEvent(false);
            var t = new Thread(() => { game = new FakeGame(); game.Shown += delegate { hwnd = game.Handle; WatchUser(); game.Activate(); shown.Set(); }; Application.Run(game); });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
            shown.WaitOne(); Thread.Sleep(300);
            Native.POINT start; Native.GetCursorPos(out start);
            for (int i = 0; i < 10 && Native.GetForegroundWindow() != hwnd; i++)
            {   // 系统只允许刚产生过输入的程序切换前台，所以先发一个没有作用的键（0xE8）
                var k = new Native.INPUT { type = 1 }; k.u.ki.wVk = 0xE8; var up = k; up.u.ki.dwFlags = 2;
                Native.SendInput(2, new[] { k, up }, Marshal.SizeOf(typeof(Native.INPUT)));
                Native.SetForegroundWindow(hwnd);
                Thread.Sleep(100);
            }
            if (Native.GetForegroundWindow() != hwnd)
            {   // 后台启动的窗口拿不到焦点时，点一下自己；只点确实露在最上层的位置
                var spots = new List<Point>();
                game.Invoke((Action)(() =>
                {
                    for (int x = 50; x < 1000; x += 100) for (int y = 50; y < 750; y += 100) spots.Add(game.PointToScreen(new Point(x, y)));
                }));
                foreach (Point s in spots)
                {
                    if (WindowFromPoint(new Native.POINT { X = s.X, Y = s.Y }) != hwnd) continue;
                    Native.SetCursorPos(s.X, s.Y);
                    var d = new Native.INPUT { type = 0 }; d.u.mi.dwFlags = 2; var u = d; u.u.mi.dwFlags = 4;
                    Native.SendInput(2, new[] { d, u }, Marshal.SizeOf(typeof(Native.INPUT)));
                    Thread.Sleep(500);
                    break;
                }
            }
            if (Native.GetForegroundWindow() != hwnd)
            {
                IntPtr front = Native.GetForegroundWindow(); int owner; Native.GetWindowThreadProcessId(front, out owner);
                eq("focused", "not focused", "e2e 测试窗口拿不到焦点，未执行。当前前台：" + Native.ProcessName(owner) + " [" + ClassOf(front) + "]。请退出游戏后再试");
                game.Invoke((Action)game.Close);
                return;
            }
            var cfg = new Config { StartPaused = false, Sound = false, LockMouse = true, ProcessNames = new[] { "FarSeer.Tests" } };
            try
            {
                Key(0x24, true); // 进入游戏前 Home 已经按着：不得误触发总开关
                using (var rt = new Runtime(cfg))
                {
                    rt.Start(); Thread.Sleep(200);
                    eq(true, rt.Engine.On, "e2e key already down at start does not toggle"); Key(0x24, false); Thread.Sleep(100);
                    eq(true, rt.GameActive, "e2e game detected");
                    eq(true, rt.Engine.On, "e2e starts enabled; real keys=" + realKeys + "\n" + rt.Diagnostics());
                    game.Invoke((Action)(() => { var p = game.PointToScreen(new Point(300, 300)); Native.SetCursorPos(p.X, p.Y); }));
                    Native.POINT before, after; Native.GetCursorPos(out before); game.Take();

                    var clicks = new List<string>();
                    foreach (char c in "MSHAGDFQWERT") { Tap(c); clicks.Add(game.Take()); }
                    eq("C0,0 C1,0 C2,0 C3,0 C0,1 C1,1 C2,1 C0,2 C1,2 C2,2 C3,2 C3,1", string.Join(" ", clicks), "e2e 12 cells clicked");
                    Native.GetCursorPos(out after);
                    if (realMouse > 0) Console.WriteLine("SKIP e2e cursor restored：测试期间有人动了鼠标");
                    else eq(before.X + "," + before.Y, after.X + "," + after.Y, "e2e cursor restored");
                    Tap(0x1B); game.Take();

                    // 系统太忙时，迟到的移动会在放回之后又把指针带到格子旁边。这里直接制造这种情况。
                    Point cellE = game.PointToScreen(new Point((int)(1000 * (0.796 + 0.164 * 2 / 3)) + 6, (int)(750 * (0.812 + 0.146)) - 6));
                    foreach (int late in new[] { 5, 25, 50 })
                    {
                        Native.SetCursorPos(before.X, before.Y); Thread.Sleep(50); game.Take();
                        var drag = new Thread(() =>
                        {
                            for (int n = 0; n < 500; n++) { lock (game.Log) if (game.Log.Any(s => s.StartsWith("C"))) break; Thread.Sleep(1); }
                            Thread.Sleep(late); Native.SetCursorPos(cellE.X, cellE.Y);
                        }) { IsBackground = true };
                        drag.Start(); Tap('E'); drag.Join(); Thread.Sleep(40); game.Take();
                        Native.GetCursorPos(out after);
                        if (realMouse > 0) Console.WriteLine("SKIP e2e late move：测试期间有人动了鼠标");
                        else eq(before.X + "," + before.Y, after.X + "," + after.Y, "e2e pointer brought back after a late move, ms=" + late);
                    }
                    Native.SetCursorPos(cellE.X, cellE.Y); Thread.Sleep(120); Native.GetCursorPos(out after); // 过后自己移过去，不得再拉回
                    if (realMouse == 0) eq(cellE.X + "," + cellE.Y, after.X + "," + after.Y, "e2e pointer free to visit the cell later");
                    Native.SetCursorPos(before.X, before.Y); Thread.Sleep(50); game.Take();

                    // 压力测试：持续晃动鼠标的同时按键，点击必须仍然落在正确的格子。
                    bool stop = false;
                    var shaker = new Thread(() =>
                    {
                        for (int n = 0; !stop; n++)
                        {
                            var mv = new Native.INPUT { type = 0 };
                            mv.u.mi.dwFlags = 1; mv.u.mi.dx = n % 40 < 20 ? 9 : -9; mv.u.mi.dy = n % 30 < 15 ? 7 : -7;
                            mv.u.mi.dwExtraInfo = new IntPtr(0x1234);
                            Native.SendInput(1, new[] { mv }, Marshal.SizeOf(typeof(Native.INPUT)));
                            if (n % 4 == 0) Thread.Sleep(1);
                        }
                    }) { IsBackground = true };
                    shaker.Start();
                    clicks.Clear();
                    // 晃动本身会让指针漂移三百多像素，所以只看它有没有落进右下角的按钮区。
                    var astray = new List<string>(); Native.POINT where;
                    for (int round = 0; round < 8; round++)
                        foreach (char c in "MSHAGDFQWER")
                        {
                            Native.SetCursorPos(before.X, before.Y); // 晃动会让指针慢慢漂走，每次从同一处开始
                            Tap(c); clicks.Add(game.Take());
                            Native.GetCursorPos(out where);
                            int dx = where.X - before.X, dy = where.Y - before.Y;
                            if (dx > 420 && dy > 250) astray.Add(c + ":" + dx + "," + dy);
                        }
                    stop = true; shaker.Join();
                    if (realMouse > 0) Console.WriteLine("SKIP e2e pointer returns：测试期间有人动了鼠标");
                    else eq("", string.Join(" ", astray), "e2e pointer returns from the cell while mouse is moving");
                    Console.WriteLine("指针被再次放回 " + rt.Diagnostics().Split((char)10).Count(s => s.Contains("被带回")) + " 次（最近 60 条记录内）");
                    string once = "C0,0 C1,0 C2,0 C3,0 C0,1 C1,1 C2,1 C0,2 C1,2 C2,2 C3,2";
                    eq(string.Join(" ", Enumerable.Repeat(once, 8)), string.Join(" ", clicks), "e2e 88 clicks while mouse is moving");
                    game.Take();
                    if (Environment.GetCommandLineArgs().Contains("--shake")) return; // 只比较晃动时的表现

                    Key(0xA4, true); Tap('Q'); string log = game.Take(); Key(0xA4, false);
                    eq(true, log.Contains("U12 C-2,0 D12"), "e2e Alt+Q clicks item slot 1 without Alt: " + log);
                    eq(true, rt.Diagnostics().Contains("点击第 12 格"), "e2e diagnostics confirm the click");
                    eq(false, rt.NeedsAdmin, "e2e no false admin warning");
                    eq(false, log.Contains("D51"), "e2e Q hidden from game");
                    eq(true, Native.GetAsyncKeyState(0xA4) >= 0, "e2e Alt not stuck"); game.Take();

                    Tap(0x5B); eq("", game.Take(), "e2e Win blocked");

                    Key(0xA2, true); Tap(0xDB); Key(0xA2, false);
                    Thread.Sleep(150);
                    eq(true, Native.GetAsyncKeyState(0xDB) < 0, "e2e ally bar key held");
                    Tap(0x0D); log = game.Take();
                    eq(true, log.IndexOf("UDB") >= 0 && log.IndexOf("UDB") < log.IndexOf("DD"), "e2e bar released before chat opens: " + log);
                    Tap('Q'); eq("D51 U51", game.Take(), "e2e typing works in chat");
                    Tap(0x0D); Thread.Sleep(100);
                    eq(true, Native.GetAsyncKeyState(0xDB) < 0, "e2e bar re-held after chat");

                    Rectangle clip = Cursor.Clip, want = game.RectangleToScreen(game.ClientRectangle);
                    // 后台最小化的全屏游戏会不停解除锁定；工具每 50ms 重新锁一次，所以持续采样。
                    if (clip != want) Console.WriteLine("NOTE 有其它程序在解除鼠标锁定，改为采样检查");
                    for (int n = 0; n < 400 && clip != want; n++) { Thread.Sleep(1); clip = Cursor.Clip; }
                    eq(want, clip, "e2e mouse locked to client");

                    Tap((int)Keys.W); game.Take();
                    Config smart = cfg.Clone(); smart.SmartGrid[8] = true; rt.Engine.SetConfig(smart);
                    Native.SetCursorPos(before.X, before.Y); Thread.Sleep(50);
                    // 智能施法会真的点下去：有别的窗口盖在上面时绝不能点到它。
                    if (WindowFromPoint(before) != hwnd) throw new Exception("测试窗口被别的窗口盖住：[" + ClassOf(WindowFromPoint(before)) + "]，请移开后再试");
                    Tap((int)Keys.Q); Thread.Sleep(100); eq("C0,2 C-9,-6", game.Take(), "e2e smart cast confirms at cursor; real mouse=" + realMouse + ", front=" + (Native.GetForegroundWindow() == hwnd) + "\n" + string.Join("\n", rt.Diagnostics().Split((char)10).Reverse().Take(5).Reverse()));
                    Key(0xA2, true); Tap((int)Keys.Q); Thread.Sleep(100); Key(0xA2, false); log = game.Take();
                    eq(true, log.Contains("C0,2") && !log.Contains("C-9"), "e2e Ctrl gives normal cast: " + log);

                    eq(true, Native.GetAsyncKeyState(0xDB) < 0, "e2e bar held before cheat");
                    Key(0xA2, true); Key(0x23, true); Key(0x23, false); Key(0xA2, false); Thread.Sleep(1200);
                    Func<string> typed = () => string.Concat(game.Take().Split((char)32).Where(s => s == "DD" || s.StartsWith("K") || s.StartsWith("D4") || s.StartsWith("D5")).Select(s => s == "DD" ? "|" : s.Substring(1)));
                    eq("|iseedeadpeople|", typed(), "e2e cheat typed as characters, no letter keys");
                    Tap(0x24); game.Take(); eq(false, rt.Engine.On, "e2e paused");
                    Key(0xA2, true); Key(0x23, true); Key(0x23, false); Key(0xA2, false); Thread.Sleep(1000);
                    eq("|iseedeadpeople|", typed(), "e2e cheat works while paused");
                    Tap(0x24); Thread.Sleep(150); game.Take();
                    eq(true, Native.GetAsyncKeyState(0xDB) < 0, "e2e bar back after cheat");

                    // Ctrl+滚轮：未启用时原样交给游戏，启用后拦下并报告格数
                    int asked = 0; rt.HeightRequested += n => Interlocked.Add(ref asked, n);
                    Native.SetCursorPos(before.X, before.Y); rt.Engine.SetConfig(cfg); Thread.Sleep(50); game.Take();
                    Key(0xA2, true); Wheel(120); log = game.Take(); eq(true, log.Contains("W120") && asked == 0, "e2e Ctrl+wheel untouched when off: " + log);
                    Config high = cfg.Clone(); high.ViewHeightOn = true; rt.Engine.SetConfig(high);
                    Wheel(-120); Wheel(120); Wheel(-120); log = game.Take();
                    eq("False 0", log.Contains("W") + " " + asked, "e2e Ctrl+wheel does nothing when switched off: " + log);
                    Key(0xA2, false); Wheel(120); eq(true, game.Take().Contains("W120"), "e2e plain wheel still works when switched off"); Key(0xA2, true);
                    high = high.Clone(); high.ViewWheel = true; rt.Engine.SetConfig(high);
                    Wheel(-120); Wheel(-240); Wheel(60); Wheel(60); log = game.Take();
                    eq(false, log.Contains("W"), "e2e Ctrl+wheel hidden from game: " + log); eq(-2, asked, "e2e notches");
                    rt.NudgeZoom(); Thread.Sleep(500); log = game.Take();
                    eq("W120 W-120 W-120 W-120 W-120 W-120 W-120", string.Join(" ", log.Split((char)32).Where(s => s.StartsWith("W"))), "e2e nudge without Ctrl: " + log);
                    Key(0xA2, false); Thread.Sleep(50); eq(true, Native.GetAsyncKeyState(0xA2) >= 0, "e2e Ctrl not stuck"); game.Take();
                    Wheel(120); eq("W120", game.Take(), "e2e plain wheel reaches game");

                    rt.Engine.SetConfig(cfg);

                    // 另一个程序后装钩子，把按键截走、不往下传：总开关仍须有效，并自动抢回。
                    Native.HookProc thief = (c, w, l) => IntPtr.Zero;
                    IntPtr stolen = IntPtr.Zero;
                    game.Invoke((Action)(() => stolen = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, thief, Native.GetModuleHandle(null), 0)));
                    Thread.Sleep(350); game.Take();
                    Tap('Q'); eq("D51 U51", game.Take(), "e2e thief really steals keys");
                    Thread.Sleep(350);
                    eq(true, rt.Engine.On, "e2e on before"); Tap(0x24); Thread.Sleep(100);
                    eq(false, rt.Engine.On, "e2e toggle works although the hook was bypassed");
                    eq(true, rt.Diagnostics().Contains("已重装钩子"), "e2e bypass noted");
                    eq(true, Native.GetAsyncKeyState(0x24) >= 0, "e2e Home not stuck after recovery");
                    Tap(0x24); eq(true, rt.Engine.On, "e2e toggles exactly once after recovery; real keys=" + realKeys + "\n" + string.Join("\n", rt.Diagnostics().Split((char)10).Reverse().Take(8).Reverse())); game.Take();
                    Tap('Q'); eq("C0,2", game.Take(), "e2e remap works after recovery");
                    game.Invoke((Action)(() => Native.UnhookWindowsHookEx(stolen)));
                    GC.KeepAlive(thief);
                }
                Thread.Sleep(100);
                eq(true, Native.GetAsyncKeyState(0xDB) >= 0, "e2e bar released on exit");
                eq(true, Cursor.Clip.Contains(SystemInformation.VirtualScreen), "e2e mouse unlocked on exit");
                game.Take(); Tap('Q'); eq("D51 U51", game.Take(), "e2e keyboard normal after exit");
            }
            catch (Exception ex) { eq("no exception", ex.Message, "e2e"); }
            finally
            {
                Native.SetCursorPos(start.X, start.Y);
                game.Invoke((Action)game.Close);
            }
        }
    }
}

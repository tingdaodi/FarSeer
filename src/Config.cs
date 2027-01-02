using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FarSeer
{
    /// <summary>一套键位方案，通常对应一张地图。</summary>
    public sealed class Profile
    {
        public string Name { get; set; }
        public string[] Grid { get; set; }
        public string[] Items { get; set; }
        public bool[] SmartGrid { get; set; }
        public bool[] SmartItems { get; set; }
        public bool LearnRemap { get; set; }
        // 游戏里按这个键直接切到本方案；空表示没有。
        public string DirectKey { get; set; }

        public Profile() { DirectKey = ""; }
    }

    /// <summary>全部设置。以明文 JSON 存放在程序旁边的 config.json。</summary>
    public sealed class Config
    {
        // 技能栏 4x3，从左到右、从上到下。
        public string[] Grid { get; set; }
        // 包裹栏 2x3，从左到右、从上到下。
        public string[] Items { get; set; }
        // 智能施法：对应格子触发后，自动在鼠标位置点左键。
        public bool[] SmartGrid { get; set; }
        public bool[] SmartItems { get; set; }
        public string DirectKey { get; set; }
        // 上面几项和 LearnRemap 是当前方案的内容；所有方案保存在 Profiles。
        public string ActiveProfile { get; set; }
        public List<Profile> Profiles { get; set; }
        public string ToggleKey { get; set; }
        public string NextProfileKey { get; set; }
        public string CheatKey { get; set; }
        // 首次修改分辨率之前的值，0 表示没改过。
        public int OriginalWidth { get; set; }
        public int OriginalHeight { get; set; }
        // 需要修改游戏内存的功能，默认关闭。
        public bool ViewHeightOn { get; set; }
        public int ViewHeight { get; set; }
        // 允许在游戏里用 Ctrl+滚轮调节视野高度。默认关闭，防止误触。
        public bool ViewWheel { get; set; }
        public bool WideFix { get; set; }
        // 开新图时让游戏按“始终可见”开局（单人）。
        public bool RevealMap { get; set; }
        // 修正游戏的字体缓存：扩大容量，新字盖住旧字时先清空格子，文字不再重叠或变成别的字。
        public bool FixText { get; set; }
        // 窗口和托盘图标的名称，见 AppIcon.Names。
        public string Icon { get; set; }
        // 小窗口：风格和大小的名称（见 MiniStyle.Names、MiniSize.Names）；从托盘打开时要不要固定；现在是否固定显示着（下次启动照旧），以及左上角的位置（空表示放在右下角）。
        public string MiniStyle { get; set; }
        public string MiniSize { get; set; }
        public bool MiniKeep { get; set; }
        public bool MiniPinned { get; set; }
        public int? MiniX { get; set; }
        public int? MiniY { get; set; }
        // 启动游戏用的程序路径；空表示未找到。
        public string GamePath { get; set; }
        public bool GameWindowed { get; set; }
        // 键盘预览是否打开，以及上次拖到的位置（空表示放在主窗口旁边）。
        public bool KeyboardOn { get; set; }
        /// <summary>键盘预览左上角相对主窗口左上角的位置；null 表示自动贴在主窗口旁边。</summary>
        public int? KeyboardOffsetX { get; set; }
        public int? KeyboardOffsetY { get; set; }
        public string AllyBarKey { get; set; }
        public string EnemyBarKey { get; set; }
        public bool HoldAllyBar { get; set; }
        public bool HoldEnemyBar { get; set; }
        public bool BlockWin { get; set; }
        public bool LockMouse { get; set; }
        public bool LearnRemap { get; set; }
        public bool StartPaused { get; set; }
        public bool Sound { get; set; }
        public int ClickDelayMs { get; set; }
        // 左上格与右下格的中心点，占游戏画面宽高的比例。
        public double GridLeft { get; set; }
        public double GridTop { get; set; }
        public double GridRight { get; set; }
        public double GridBottom { get; set; }
        // 包裹栏左上格与右下格的中心点，含义同上。
        public double ItemLeft { get; set; }
        public double ItemTop { get; set; }
        public double ItemRight { get; set; }
        public double ItemBottom { get; set; }
        public string[] ProcessNames { get; set; }
        public int Version { get; set; }

        public static readonly string[] GridNames =
        {
            "移动", "停止", "保持", "攻击",
            "巡逻", "扩展1", "扩展2", "学习技能",
            "技能1", "技能2", "技能3", "技能4"
        };

        public Config()
        {
            Grid = new[] { "M", "S", "H", "A", "G", "D", "F", "T", "Q", "W", "E", "R" };
            Items = new[] { "Alt+Q", "Alt+W", "Alt+A", "Alt+S", "Alt+Z", "Alt+X" };
            SmartGrid = new bool[12];
            SmartItems = new bool[6];
            DirectKey = "";
            ToggleKey = "Home";
            NextProfileKey = "Ctrl+Home";
            CheatKey = "Ctrl+End";
            AllyBarKey = "Ctrl+[";
            EnemyBarKey = "Ctrl+]";
            BlockWin = true;
            LockMouse = true;
            LearnRemap = true;
            StartPaused = true;
            Sound = true;
            ClickDelayMs = 30;
            ViewHeight = 2000;
            GamePath = "";
            Icon = "Eye"; MiniStyle = "Eye"; MiniSize = "Medium"; MiniKeep = true;
            GridLeft = 0.798; GridTop = 0.817; GridRight = 0.959; GridBottom = 0.960;
            ItemLeft = 0.667; ItemTop = 0.841; ItemRight = 0.718; ItemBottom = 0.972;
            ProcessNames = new[] { "war3" };
        }

        /// <summary>补全方案列表；旧版配置的键位会成为“默认”方案。</summary>
        public void Normalize()
        {
            if (Profiles == null) Profiles = new List<Profile>();
            Profiles.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Name));
            if (Profiles.Count == 0) { ActiveProfile = "默认"; Profiles.Add(Capture(ActiveProfile)); }
            if (Find(ActiveProfile) == null) Use(Profiles[0].Name);
            StoreActive();
        }

        public Profile Find(string name) { return Profiles.Find(p => p.Name == name); }

        public Profile Capture(string name)
        {
            return new Profile
            {
                Name = name, LearnRemap = LearnRemap, DirectKey = DirectKey,
                Grid = (string[])Grid.Clone(), Items = (string[])Items.Clone(),
                SmartGrid = (bool[])SmartGrid.Clone(), SmartItems = (bool[])SmartItems.Clone()
            };
        }

        /// <summary>把当前键位写回当前方案。</summary>
        public void StoreActive()
        {
            int i = Profiles.FindIndex(p => p.Name == ActiveProfile);
            if (i >= 0) Profiles[i] = Capture(ActiveProfile);
        }

        /// <summary>切换到指定方案。内容残缺的方案会抛 InvalidDataException。</summary>
        public void Use(string name)
        {
            Profile p = Find(name);
            if (p == null || p.Grid == null || p.Grid.Length != 12 || p.Items == null || p.Items.Length != 6
                || p.SmartGrid == null || p.SmartGrid.Length != 12 || p.SmartItems == null || p.SmartItems.Length != 6)
                throw new InvalidDataException("方案“" + name + "”内容不完整");
            Grid = (string[])p.Grid.Clone(); Items = (string[])p.Items.Clone();
            SmartGrid = (bool[])p.SmartGrid.Clone(); SmartItems = (bool[])p.SmartItems.Clone();
            LearnRemap = p.LearnRemap; DirectKey = p.DirectKey ?? ""; ActiveProfile = name;
        }

        /// <summary>改名。已有同名方案时不改，返回 false。</summary>
        public bool Rename(string from, string to)
        {
            Profile p = Find(from);
            if (p == null || string.IsNullOrWhiteSpace(to) || Find(to) != null) return false;
            p.Name = to;
            if (ActiveProfile == from) ActiveProfile = to;
            return true;
        }

        /// <summary>每个方案的直达键。当前方案以正在编辑的值为准。</summary>
        public IEnumerable<KeyValuePair<string, string>> DirectKeys()
        {
            if (Profiles == null) yield break;
            foreach (Profile p in Profiles)
                if (p != null) yield return new KeyValuePair<string, string>(p.Name, p.Name == ActiveProfile ? DirectKey : p.DirectKey);
        }

        public string ToJson() { return new JavaScriptSerializer().Serialize(this); }

        public static void ExportProfile(Profile p, string path)
        {
            File.WriteAllText(path, Indent(new JavaScriptSerializer().Serialize(p)), new UTF8Encoding(false));
        }

        public static Profile ImportProfile(string path)
        {
            var p = new JavaScriptSerializer().Deserialize<Profile>(File.ReadAllText(path, Encoding.UTF8));
            if (p == null || string.IsNullOrWhiteSpace(p.Name)) throw new InvalidDataException("这不是有效的方案文件");
            p.DirectKey = ""; // 可能和这里已有的按键冲突，由用户自己设
            return p;
        }

        public Config Clone()
        {
            var js = new JavaScriptSerializer();
            return js.Deserialize<Config>(js.Serialize(this));
        }

        /// <summary>返回错误列表；为空表示可以使用。warnings 是不阻止保存的提醒。</summary>
        public List<string> Validate(List<string> warnings)
        {
            var errors = new List<string>();
            if (Grid == null || Grid.Length != 12) errors.Add("技能栏必须是 12 格");
            if (Items == null || Items.Length != 6) errors.Add("包裹栏必须是 6 格");
            if (SmartGrid == null || SmartGrid.Length != 12 || SmartItems == null || SmartItems.Length != 6) errors.Add("智能施法设置不完整");
            if (ProcessNames == null || ProcessNames.Length == 0) errors.Add("缺少游戏进程名");
            if (ClickDelayMs < 5 || ClickDelayMs > 100) errors.Add("点击延迟必须在 5 到 100 毫秒之间");
            if (ViewHeight < ViewPatch.MinHeight || ViewHeight > ViewPatch.MaxHeight) errors.Add("视野高度必须在 " + ViewPatch.MinHeight + " 到 " + ViewPatch.MaxHeight + " 之间");
            if (!(GridLeft >= 0 && GridTop >= 0 && GridRight <= 1 && GridBottom <= 1
                  && GridRight - GridLeft > 0.05 && GridBottom - GridTop > 0.05))
                errors.Add("技能栏位置无效，请重新校准");
            if (!(ItemLeft >= 0 && ItemTop >= 0 && ItemRight <= 1 && ItemBottom <= 1
                  && ItemRight > ItemLeft && ItemBottom > ItemTop))
                errors.Add("包裹栏位置无效");
            if (errors.Count > 0) return errors;

            var used = new Dictionary<string, string>();
            Action<string, string> check = (label, text) =>
            {
                KeyCombo k;
                try { k = KeyCombo.Parse(text); }
                catch (FormatException ex) { errors.Add(label + "：" + ex.Message); return; }
                if (k == null) return;
                string key = k.ToString(), other;
                if (used.TryGetValue(key, out other)) errors.Add(key + " 同时用于“" + other + "”和“" + label + "”");
                else used[key] = label;
                if (!k.Alt && k.Vk >= 0x30 && k.Vk <= 0x39 && warnings != null)
                    warnings.Add(key + "（" + label + "）会占用游戏的编队键");
            };
            for (int i = 0; i < 12; i++) check("技能栏·" + GridNames[i], Grid[i]);
            for (int i = 0; i < 6; i++) check("包裹栏·第" + (i + 1) + "格", Items[i]);
            check("总开关", ToggleKey);
            check("下一个方案", NextProfileKey);
            check("全图秘籍", CheatKey);
            check("友军血条", AllyBarKey);
            check("敌军血条", EnemyBarKey);
            foreach (var d in DirectKeys()) check("直达方案“" + d.Key + "”", d.Value);
            if (string.IsNullOrWhiteSpace(ToggleKey)) errors.Add("总开关不能为空");
            if (errors.Count == 0) CheckOtherProfiles(errors);
            return errors;
        }

        /// <summary>直达键在每个方案里都有效，所以也不能和其他方案的格子相同，否则切过去以后那一格就按不出来。</summary>
        private void CheckOtherProfiles(List<string> errors)
        {
            foreach (var d in DirectKeys())
            {
                KeyCombo direct = KeyCombo.Parse(d.Value);
                if (direct == null) continue;
                foreach (Profile p in Profiles)
                {
                    if (p == null || p.Name == ActiveProfile) continue; // 当前方案前面已经查过
                    foreach (string[] keys in new[] { p.Grid, p.Items })
                        foreach (string text in keys ?? new string[0])
                        {
                            KeyCombo k;
                            try { k = KeyCombo.Parse(text); }
                            catch (FormatException) { continue; } // 切到那个方案时会提示
                            if (k != null && k.ToString() == direct.ToString())
                                errors.Add(direct + " 是方案“" + d.Key + "”的直达键，但方案“" + p.Name + "”的格子也在用它");
                        }
                }
            }
        }

        /// <summary>读取配置。文件损坏时保留副本并使用默认值，原因写入 problem。</summary>
        public static Config Load(string path, out string problem)
        {
            problem = null;
            if (!File.Exists(path)) { var fresh = new Config { Version = 3 }; fresh.Normalize(); return fresh; }
            try
            {
                var c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(path, Encoding.UTF8));
                if (c == null) throw new InvalidDataException("文件为空");
                if (c.Version < 2)
                {
                    // 第一版的默认延迟太短，游戏来不及处理；用户自己改过的值不动。
                    if (c.ClickDelayMs == 15) c.ClickDelayMs = 30;
                    c.Version = 2;
                }
                if (c.Version < 3)
                {
                    // 旧设置里没有文字修复：已经同意修改游戏内存的，直接打开；其余保持关闭。
                    c.FixText |= c.ViewHeightOn || c.WideFix || c.RevealMap;
                    c.Version = 3;
                }
                var errors = c.Validate(null);
                if (errors.Count > 0) throw new InvalidDataException(string.Join("；", errors));
                c.Normalize();
                return c;
            }
            catch (Exception ex)
            {
                problem = "配置文件无效，已改用默认设置：" + ex.Message;
                try { File.Copy(path, path + ".bad", true); problem += "\n原文件已备份为 " + path + ".bad"; }
                catch (Exception e2) { problem += "\n备份原文件失败：" + e2.Message; }
                var fresh = new Config { Version = 3 };
                fresh.Normalize();
                return fresh;
            }
        }

        public void Save(string path)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, Indent(new JavaScriptSerializer().Serialize(this)), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        // 让每个顶层字段独占一行，方便手工查看。
        private static string Indent(string json)
        {
            var sb = new StringBuilder();
            bool str = false; int depth = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (str)
                {
                    sb.Append(ch);
                    if (ch == '\\') sb.Append(json[++i]);
                    else if (ch == '"') str = false;
                    continue;
                }
                if (ch == '"') str = true;
                if (ch == '{' || ch == '[') depth++;
                if (ch == '}' || ch == ']') { depth--; if (depth == 0) sb.Append("\r\n"); }
                sb.Append(ch);
                if (ch == ':') sb.Append(' ');
                if (depth == 1 && (ch == '{' || ch == ',')) sb.Append("\r\n  ");
                else if (ch == ',') sb.Append(' ');
            }
            return sb.ToString();
        }
    }
}

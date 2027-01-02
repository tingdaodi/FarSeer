using System.Collections.Generic;

namespace FarSeer
{
    /// <summary>引擎要求外部执行的动作。</summary>
    public interface IActions
    {
        void ClickCell(int cell, bool releaseShift, bool smart);
        void UseItem(int slot, bool releaseShift, bool smart);
        void NextProfile();
        void UseProfile(string name);
        void TypeCheat();
        void PreviewCells();
        void CalibrationPoint();
        void StateChanged(bool on);
        void IgnoredWhilePaused();
    }

    /// <summary>
    /// 改键的决策逻辑，不接触任何系统 API，便于测试。
    /// 只有游戏在前台时才会收到按键；只保存“当前按住哪些键”，不保存历史。
    /// </summary>
    public sealed class Engine
    {
        private const int LearnCell = 7, LearnTimeoutMs = 4000;
        private const int VkReturn = 0x0D, VkEscape = 0x1B, VkInsert = 0x2D;

        private readonly object gate = new object();
        private readonly IActions actions;
        private readonly HashSet<int> held = new HashSet<int>();
        private readonly HashSet<int> swallowed = new HashSet<int>();
        private readonly HashSet<int> mods = new HashSet<int>();

        private Config cfg;
        private KeyCombo[] grid, items;
        private List<KeyValuePair<string, KeyCombo>> direct; // 方案名和它的直达键
        private KeyCombo toggle, allyKey, enemyKey, profileKey, cheatKey;
        private bool on, chat, calibrating, typing, holdAlly, holdEnemy;
        private long learnUntil;

        public Engine(Config config, IActions actions)
        {
            this.actions = actions;
            SetConfig(config);
            on = !config.StartPaused;
        }

        public bool On { get { lock (gate) return on; } }
        public bool Chat { get { lock (gate) return chat; } }
        public bool Calibrating { get { lock (gate) return calibrating; } set { lock (gate) calibrating = value; } }
        /// <summary>正在自动输入秘籍：期间拦下手动按键，以免混进文字里。</summary>
        public bool Typing { set { lock (gate) typing = value; } }
        public Config Config { get { lock (gate) return cfg; } }

        public void SetConfig(Config c)
        {
            var g = System.Array.ConvertAll(c.Grid, KeyCombo.Parse);
            var it = System.Array.ConvertAll(c.Items, KeyCombo.Parse);
            var t = KeyCombo.Parse(c.ToggleKey);
            var a = KeyCombo.Parse(c.AllyBarKey);
            var e = KeyCombo.Parse(c.EnemyBarKey);
            var n = KeyCombo.Parse(c.NextProfileKey);
            var ch = KeyCombo.Parse(c.CheatKey);
            var d = new List<KeyValuePair<string, KeyCombo>>();
            foreach (var p in c.DirectKeys())
            {
                KeyCombo k = KeyCombo.Parse(p.Value);
                if (k != null) d.Add(new KeyValuePair<string, KeyCombo>(p.Key, k));
            }
            lock (gate)
            {
                // 设置没变时保留游戏中用热键切换过的血条状态。
                if (cfg == null || cfg.HoldAllyBar != c.HoldAllyBar) holdAlly = c.HoldAllyBar;
                if (cfg == null || cfg.HoldEnemyBar != c.HoldEnemyBar) holdEnemy = c.HoldEnemyBar;
                cfg = c; direct = d; grid = g; items = it; toggle = t; allyKey = a; enemyKey = e; profileKey = n; cheatKey = ch;
                learnUntil = 0;
            }
        }

        /// <summary>游戏切到前台：以系统实际状态重置修饰键。</summary>
        public void Activated(IEnumerable<int> modifiersDown, bool newGame)
        {
            lock (gate)
            {
                held.Clear(); swallowed.Clear(); mods.Clear();
                foreach (int m in modifiersDown) mods.Add(m);
                learnUntil = 0;
                if (newGame) { chat = false; if (cfg.StartPaused) on = false; }
            }
        }

        public void Deactivated()
        {
            lock (gate) { held.Clear(); swallowed.Clear(); mods.Clear(); learnUntil = 0; }
        }

        public void LeftClicked() { lock (gate) learnUntil = 0; }

        public bool IsModDown(int vk) { lock (gate) return mods.Contains(vk); }

        /// <summary>此刻是否应当按住友军/敌军血条键。</summary>
        public void WantBars(out bool ally, out bool enemy)
        {
            lock (gate)
            {
                bool ok = on && !chat && !typing;
                ally = ok && holdAlly; enemy = ok && holdEnemy;
            }
        }

        /// <summary>处理一次按键。返回 true 表示拦截，不交给游戏。</summary>
        public bool OnKey(int vk, bool down, long nowMs)
        {
            lock (gate)
            {
                if (!down)
                {
                    held.Remove(vk); mods.Remove(vk);
                    return swallowed.Remove(vk);
                }
                if (held.Contains(vk)) return swallowed.Contains(vk); // 长按产生的重复按下
                held.Add(vk);
                if (Decide(vk, nowMs)) { swallowed.Add(vk); return true; }
                return false;
            }
        }

        private bool IsBound(int vk, bool ctrl, bool alt, bool shift)
        {
            foreach (var k in items) if (k != null && k.Matches(vk, ctrl, alt, shift, true)) return true;
            foreach (var k in grid) if (k != null && k.Matches(vk, ctrl, alt, shift, true)) return true;
            return false;
        }

        /// <summary>总开关的按键；ctrl/alt/shift 用于核对修饰键是否一致。</summary>
        public bool IsToggle(int vk, bool ctrl, bool alt, bool shift)
        {
            lock (gate) return toggle != null && toggle.Matches(vk, ctrl, alt, shift, false);
        }
        private void Toggle()
        {
            on = chat || !on; chat = false; learnUntil = 0;
            actions.StateChanged(on);
        }

        /// <summary>
        /// 总开关绕过了钩子时代为切换。按下事件已经到了系统，所以松开事件也必须放行，
        /// 否则系统会以为这个键一直按着：只记入 held（忽略长按重复），不记入 swallowed。
        /// </summary>
        public void ToggleBypassed(int vk, bool stillDown)
        {
            lock (gate)
            {
                if (stillDown) held.Add(vk);
                Toggle();
            }
        }
        public int ToggleVk { get { lock (gate) return toggle == null ? 0 : toggle.Vk; } }

        private bool Decide(int vk, long now)
        {
            if (vk == 0x5B || vk == 0x5C) return cfg.BlockWin;
            if (vk >= 0xA0 && vk <= 0xA5) { mods.Add(vk); return false; }

            if (typing) return true;

            bool shift = mods.Contains(0xA0) || mods.Contains(0xA1);
            bool ctrl = mods.Contains(0xA2) || mods.Contains(0xA3);
            bool alt = mods.Contains(0xA4) || mods.Contains(0xA5);

            // 总开关：聊天暂停时按下视为“恢复改键”，用于纠正误判。
            if (toggle != null && toggle.Matches(vk, ctrl, alt, shift, false))
            {
                Toggle();
                return true;
            }
            if (calibrating && vk == VkInsert && !ctrl && !alt) { actions.CalibrationPoint(); return true; }
            if (vk == VkReturn && !alt) { chat = !chat; learnUntil = 0; return false; }
            if (vk == VkEscape) { chat = false; learnUntil = 0; return false; }
            // 与改键无关，所以改键暂停时也能用。
            if (!chat && cheatKey != null && cheatKey.Matches(vk, ctrl, alt, shift, false)) { learnUntil = 0; actions.TypeCheat(); return true; }
            if (!on || chat)
            {
                if (!on && !chat && IsBound(vk, ctrl, alt, shift)) actions.IgnoredWhilePaused();
                return false;
            }

            if (vk == VkInsert && ctrl && !alt) { actions.PreviewCells(); return true; }
            if (allyKey != null && allyKey.Matches(vk, ctrl, alt, shift, false)) { holdAlly = !holdAlly; return true; }
            if (enemyKey != null && enemyKey.Matches(vk, ctrl, alt, shift, false)) { holdEnemy = !holdEnemy; return true; }

            if (profileKey != null && profileKey.Matches(vk, ctrl, alt, shift, false)) { actions.NextProfile(); return true; }
            foreach (var d in direct)
                if (d.Value.Matches(vk, ctrl, alt, shift, false)) { actions.UseProfile(d.Key); return true; }

            // 先找完全一致的绑定，再允许多按 Shift，避免 Shift+Q 被 Q 抢走。
            // 最后一轮：多按着 Ctrl 且该格开了智能施法，表示这次用普通施法。数字键除外，Ctrl+数字是编队。
            bool digit = vk >= 0x30 && vk <= 0x39;
            for (int pass = 0; pass < (ctrl && !digit ? 3 : 2); pass++)
            {
                bool normal = pass == 2;
                for (int i = 0; i < items.Length; i++)
                    if (items[i] != null && (!normal || cfg.SmartItems[i]) && items[i].Matches(vk, ctrl && !normal, alt, shift, pass >= 1))
                    {
                        learnUntil = 0;
                        actions.UseItem(i, items[i].Shift, cfg.SmartItems[i] && !normal);
                        return true;
                    }
                for (int i = 0; i < grid.Length; i++)
                    if (grid[i] != null && (!normal || cfg.SmartGrid[i]) && grid[i].Matches(vk, ctrl && !normal, alt, shift, pass >= 1))
                    {
                        int cell = i;
                        if (i >= 8 && now < learnUntil) cell = i - 8; // 学习菜单的技能在上排
                        learnUntil = (i == LearnCell && cfg.LearnRemap) ? now + LearnTimeoutMs : 0;
                        // 学习技能时 cell 已改为上排，不能再补点左键。
                        actions.ClickCell(cell, grid[i].Shift, cfg.SmartGrid[i] && !normal && cell == i);
                        return true;
                    }
            }
            return false;
        }
    }
}

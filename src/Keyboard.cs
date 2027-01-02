using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FarSeer
{
    internal enum KeyKind { Skill, Item, Hot }

    /// <summary>某个按键的一个用途。Short 写在键盘图上。</summary>
    internal sealed class KeyUse
    {
        public readonly string Name, Short; public readonly KeyKind Kind;
        public KeyUse(string name, string brief, KeyKind kind) { Name = name; Short = brief; Kind = kind; }
    }

    /// <summary>每个按键组合用在哪里；同一个组合有两个以上用途就是冲突。</summary>
    internal sealed class KeyMap
    {
        private readonly Dictionary<string, List<KeyUse>> uses = new Dictionary<string, List<KeyUse>>();
        private static readonly KeyUse[] None = new KeyUse[0];

        public KeyMap(Config c)
        {
            for (int i = 0; i < 12; i++) Add(c.Grid[i], Config.GridNames[i], Config.GridNames[i] == "学习技能" ? "学习" : Config.GridNames[i], KeyKind.Skill);
            for (int i = 0; i < 6; i++) Add(c.Items[i], "包裹第 " + (i + 1) + " 格", "包裹" + (i + 1), KeyKind.Item);
            Add(c.ToggleKey, "总开关", "总开关", KeyKind.Hot);
            Add(c.AllyBarKey, "友军血条", "友血", KeyKind.Hot);
            Add(c.EnemyBarKey, "敌军血条", "敌血", KeyKind.Hot);
            Add(c.CheatKey, "全图秘籍", "秘籍", KeyKind.Hot);
            Add(c.NextProfileKey, "下一个方案", "换方案", KeyKind.Hot);
            foreach (var d in c.DirectKeys()) Add(d.Value, "直达“" + d.Key + "”", "直达", KeyKind.Hot);
        }

        private void Add(string text, string name, string brief, KeyKind kind)
        {
            string key = Normal(text);
            if (key == null) return;
            List<KeyUse> list;
            if (!uses.TryGetValue(key, out list)) uses[key] = list = new List<KeyUse>();
            list.Add(new KeyUse(name, brief, kind));
        }

        private static string Normal(string text)
        {
            try { KeyCombo k = KeyCombo.Parse(text); return k == null ? null : k.ToString(); }
            catch (FormatException) { return null; }
        }

        public IList<KeyUse> this[string text]
        {
            get { string k = Normal(text); List<KeyUse> list; return k != null && uses.TryGetValue(k, out list) ? (IList<KeyUse>)list : None; }
        }
        public bool Clash(string text) { return this[text].Count > 1; }
        public IEnumerable<string> Keys { get { return uses.Keys; } }
        public IEnumerable<string> Clashes { get { return uses.Where(u => u.Value.Count > 1).Select(u => u.Key + "（" + string.Join("、", u.Value.Select(x => x.Name)) + "）"); } }
    }

    /// <summary>画出键盘，标明每个键的用途。只看，不能改。</summary>
    internal sealed class KeyboardView : Control
    {
        private sealed class Key { public string Text; public int Vk; public float X, W; public int Row; public bool Side; }
        public static readonly string[] Layers = { "单键", "Alt 组合", "Ctrl 组合", "Shift 组合" };
        private const int KeyH = 42, Gap = 4, MainW = 610, SideW = 70;
        private static readonly Key[] All = Build();

        private KeyMap map; private int layer; private string current = "";
        public KeyMap Map { get { return map; } }
        public int Layer { get { return layer; } set { layer = value; Invalidate(); } }

        public KeyboardView()
        {
            Size = MinimumSize = new Size(MainW + 10 + SideW, 6 * KeyH + 5 * Gap); Margin = new Padding(0, 10, 0, 8);
            AccessibleName = "键盘上各键的用途"; AccessibleRole = AccessibleRole.Graphic;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        private static Key[] Build()
        {
            var list = new List<Key>();
            // 每行：键名，可带“:宽度”。名称用 KeyCombo 的写法；它不认识的（Esc 等）不能绑定。
            string[] rows =
            {
                "Esc F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12", "` 1 2 3 4 5 6 7 8 9 0 - = Back:1.6", "Tab:1.5 Q W E R T Y U I O P [ ] \\",
                "CapsLock:1.8 A S D F G H J K L ; ' Enter:1.8", "Shift:2.3 Z X C V B N M , . / Shift:2.3", "Ctrl:1.5 Alt:1.5 Space:5 Left Up Down Right"
            };
            for (int r = 0; r < rows.Length; r++)
            {
                var parts = rows[r].Split(' ').Select(t => t.Split(':')).Select(t => new { Name = t[0], Width = t.Length > 1 ? float.Parse(t[1], System.Globalization.CultureInfo.InvariantCulture) : 1F }).ToArray();
                float unit = (MainW - Gap * (parts.Length - 1)) / parts.Sum(p => p.Width), x = 0;
                foreach (var p in parts) { list.Add(new Key { Text = p.Name, Vk = Code(p.Name), X = x, W = unit * p.Width, Row = r }); x += unit * p.Width + Gap; }
            }
            string[] side = { "Insert", "Delete", "Home", "End", "PageUp", "PageDown" };
            for (int r = 0; r < side.Length; r++) list.Add(new Key { Text = side[r], Vk = Code(side[r]), X = MainW + 10, W = SideW, Row = r, Side = true });
            return list.ToArray();
        }

        private static int Code(string name)
        {
            if (name == "Tab") return 0; // 录入框里按 Tab 是换到下一格，所以设不了
            try { return KeyCombo.Parse(name).Vk; }
            catch (FormatException) { return 0; }
        }

        private static string Face(string name)
        {
            switch (name) { case "Left": return "←"; case "Up": return "↑"; case "Down": return "↓"; case "Right": return "→"; case "Space": return "空格"; case "CapsLock": return "Caps"; default: return name; }
        }

        private static string Combo(int vk, int layer) { return new KeyCombo(vk, layer == 2, layer == 1, layer == 3).ToString(); }

        /// <summary>选中的格子变了就翻到它所在的一层；同一格只是改了键，也跟着翻。</summary>
        public void Show(KeyMap m, string selected)
        {
            map = m;
            if (selected != current && !string.IsNullOrEmpty(selected)) { int n = LayerOf(selected); if (n >= 0) layer = n; }
            current = selected ?? "";
            Invalidate();
        }

        /// <summary>组合键画在哪一层；图上没有这个键，或同时用了两个修饰键时返回 -1。</summary>
        public static int LayerOf(string text)
        {
            KeyCombo k;
            try { k = KeyCombo.Parse(text); } catch (FormatException) { return -1; }
            if (k == null || !All.Any(x => x.Vk == k.Vk)) return -1;
            int n = (k.Ctrl ? 1 : 0) + (k.Alt ? 1 : 0) + (k.Shift ? 1 : 0);
            return n > 1 ? -1 : k.Alt ? 1 : k.Ctrl ? 2 : k.Shift ? 3 : 0;
        }

        /// <summary>数字键不按 Alt 时是游戏的编队键，能绑定但不算空着。</summary>
        private static bool Groups(Key k, int layer) { return layer != 1 && k.Vk >= 0x30 && k.Vk <= 0x39; }

        /// <summary>这一层还有几个键可以用。</summary>
        public int Free { get { return map == null ? 0 : All.Count(k => k.Vk != 0 && !Groups(k, layer) && map[Combo(k.Vk, layer)].Count == 0); } }
        public IEnumerable<string> NotShown { get { return map == null ? new string[0] : map.Keys.Where(k => LayerOf(k) < 0); } }

        /// <summary>键上写的用途；空着返回空字符串。</summary>
        public string UseOf(string key)
        {
            Key k = All.First(x => x.Text == key);
            if (k.Vk == 0) return "";
            var u = map[Combo(k.Vk, layer)];
            return u.Count > 1 ? "冲突" : u.Count == 1 ? u[0].Short : Groups(k, layer) ? "编队" : "";
        }

        public static Color ColorOf(KeyKind k) { return k == KeyKind.Skill ? Ui.Teal : k == KeyKind.Item ? Ui.Orange : Ui.Slate; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            if (map == null) return;
            float sx = Width / (float)(MainW + 10 + SideW), sy = Height / (float)(6 * KeyH + 5 * Gap);
            string held = layer == 1 ? "Alt" : layer == 2 ? "Ctrl" : layer == 3 ? "Shift" : "";
            using (var bold = new Font(Font.FontFamily, 8F, FontStyle.Bold))
            using (var small = new Font(Font.FontFamily, 8F))
                foreach (Key k in All)
                {
                    var r = Rectangle.Round(new RectangleF(k.X * sx, k.Row * (KeyH + Gap) * sy, k.W * sx, KeyH * sy));
                    string combo = k.Vk == 0 ? "" : Combo(k.Vk, layer);
                    var u = map[combo];
                    Color fill = u.Count > 1 ? Ui.Red : u.Count == 1 ? ColorOf(u[0].Kind) : k.Text == held ? Ui.Ink : k.Vk == 0 || Groups(k, layer) ? Ui.Line : Color.White;
                    Color text = u.Count > 0 || k.Text == held ? Color.White : Ui.Ink;
                    bool now = combo.Length > 0 && combo == current;
                    Ui.Box(g, r, 5, fill, now ? Color.FromArgb(0xFF, 0xB7, 0x03) : Color.Empty, 3);
                    int pad = Ui.S(5);
                    Ui.Text(g, Face(k.Text), bold, new Rectangle(r.X + pad, r.Y + Ui.S(4), r.Width - pad, bold.Height), text);
                    Ui.Text(g, UseOf(k.Text), small, new Rectangle(r.X + pad, r.Bottom - small.Height - Ui.S(3), r.Width - pad, small.Height), text, TextFormatFlags.NoClipping);
                }
        }
    }

    /// <summary>浮动的键盘预览。点它不会抢走主窗口的焦点，所以可以一边看一边改。</summary>
    internal sealed class KeyboardForm : Form
    {
        public readonly KeyboardView View = new KeyboardView();
        private readonly List<FlatButton> layers = new List<FlatButton>();
        private readonly Label note = new Label { AutoSize = true, MaximumSize = new Size(690, 0), Margin = new Padding(0, 4, 0, 0) };
        /// <summary>用户点了关闭。窗口只隐藏，由主窗口记住。</summary>
        public event Action Dismissed = delegate { };

        public KeyboardForm()
        {
            Text = "键盘预览"; Font = new Font("Microsoft YaHei UI", 9F); BackColor = Ui.Back;
            SuspendLayout(); // 控件都放好之后再统一缩放
            FormBorderStyle = FormBorderStyle.FixedToolWindow; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            for (int i = 0; i < KeyboardView.Layers.Length; i++)
            {
                int n = i;
                var b = new FlatButton(KeyboardView.Layers[i], Look.Chip, () => { View.Layer = n; Mark(); }, false);
                layers.Add(b); head.Controls.Add(b);
            }
            head.Controls.Add(Legend("技能栏", Ui.Teal, 18)); head.Controls.Add(Legend("包裹栏", Ui.Orange, 4)); head.Controls.Add(Legend("热键", Ui.Slate, 4)); head.Controls.Add(Legend("冲突", Ui.Red, 4));
            head.Controls.Add(new Label { Text = "■", AutoSize = true, ForeColor = Ui.Line, Anchor = AnchorStyles.Left, Margin = new Padding(4, 0, 0, 0) });
            head.Controls.Add(new Label { Text = "编队键或不能设置", AutoSize = true, ForeColor = Ui.Soft, Anchor = AnchorStyles.Left, Margin = new Padding(0) });
            var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(12, 10, 12, 10) };
            root.Controls.Add(head); root.Controls.Add(View);
            root.Controls.Add(new Label { Text = "只供查看，请在主窗口的格子里修改。", AutoSize = true, ForeColor = Ui.Soft, Margin = new Padding(0) });
            root.Controls.Add(note);
            Controls.Add(root);
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(true);
        }

        private static Label Legend(string text, Color color, int left)
        {
            return new Label { Text = "■ " + text, AutoSize = true, ForeColor = color, Anchor = AnchorStyles.Left, Margin = new Padding(left, 0, 0, 0) };
        }

        public void Show(KeyMap map, string selected, string profile)
        {
            Text = "键盘预览 - " + profile;
            View.Show(map, selected);
            Mark();
        }

        private void Mark()
        {
            for (int i = 0; i < layers.Count; i++) layers[i].Selected = i == View.Layer;
            string clash = Clashes, rest = string.Join("、", View.NotShown);
            note.Text = (clash.Length > 0 ? "冲突：" + clash : "这一层还有 " + View.Free + " 个键空着") + (rest.Length > 0 ? "。不在图上：" + rest : "");
            note.ForeColor = clash.Length > 0 ? Ui.Red : Ui.Ink;
        }

        private string Clashes { get { return View.Map == null ? "" : string.Join("；", View.Map.Clashes); } }
        internal string Note { get { return note.Text; } }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21 && ((int)m.LParam.ToInt64() & 0xFFFF) == 1) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE，点在内容上：不激活
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); Dismissed(); }
            base.OnFormClosing(e);
        }
    }
}
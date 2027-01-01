using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>选择、预览和恢复游戏字体。</summary>
    internal sealed class FontForm : Form
    {
        private const string Title = "更换游戏字体";
        private readonly string directory;
        private readonly Func<bool> gameRunning;
        private readonly List<FontFile> fonts;
        private readonly ListBox list = new ListBox { Width = 280, Height = 300, IntegralHeight = false };
        private readonly PictureBox preview = new PictureBox { Width = 520, Height = 210, BackColor = Color.Black, Margin = new Padding(3, 3, 3, 8) };
        private readonly Label current = new Label { AutoSize = true, Margin = new Padding(3, 3, 3, 8) };
        private readonly Label hint = new Label { AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Color.Gray };
        private readonly Button use = MakeButton("使用这个字体"), restore = MakeButton("恢复原来的字体");

        public FontForm(string directory, Func<bool> gameRunning)
        {
            this.directory = directory; this.gameRunning = gameRunning;
            Text = Title;
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

            // 黑体放最前：Windows 自带，行高和游戏原版一致。
            fonts = FontFile.Installed().Select(FontFile.Load).Where(f => f.Problem == null)
                .OrderBy(f => IsRecommended(f) ? 0 : 1).ThenBy(f => f.Name, StringComparer.CurrentCulture).ToList();
            foreach (FontFile f in fonts) list.Items.Add(Caption(f));

            var right = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(8, 0, 0, 0) };
            right.Controls.AddRange(new Control[] { current, preview, hint });
            var top = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            top.Controls.Add(list); top.Controls.Add(right);

            var browse = MakeButton("选择字体文件");
            var close = MakeButton("关闭");
            close.DialogResult = DialogResult.OK;
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
            buttons.Controls.AddRange(new Control[] { browse, restore, use, close });

            var root = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12) };
            root.Controls.Add(top);
            root.Controls.Add(new Label { AutoSize = true, Margin = new Padding(3, 8, 3, 0),
                Text = "下次启动游戏生效。列表里只有检查通过的字体，游戏打不开的已经隐藏。\n字体放在游戏目录新建的 t.mpq 里，原有文件不变；自带字体的地图仍显示自己的字体。" });
            root.Controls.Add(buttons);
            Controls.Add(root);
            CancelButton = close;

            list.SelectedIndexChanged += delegate { ShowSelected(); };
            preview.Paint += delegate(object sender, PaintEventArgs e) { if (list.SelectedIndex >= 0) DrawPreview(e.Graphics, preview.ClientSize, fonts[list.SelectedIndex].Path); };
            browse.Click += delegate { Browse(); };
            use.Click += delegate { Change(() => GameFont.Install(directory, fonts[list.SelectedIndex], GameFont.RegistryKey), "已换成“" + fonts[list.SelectedIndex].Name + "”，启动游戏后生效。"); };
            restore.Click += delegate { Change(() => GameFont.Remove(directory, GameFont.RegistryKey), "已恢复成更换前的字体，启动游戏后生效。"); };

            RefreshState();
            if (list.Items.Count > 0) list.SelectedIndex = Math.Max(0, fonts.FindIndex(f => f.Name == GameFont.Read(directory).Name));
            ShowSelected();
        }

        private static Button MakeButton(string text) { return new Button { Text = text, AutoSize = true, Padding = new Padding(6, 2, 6, 2) }; }
        private static bool IsRecommended(FontFile f) { return Path.GetFileName(f.Path).Equals("simhei.ttf", StringComparison.OrdinalIgnoreCase); }
        private static string Caption(FontFile f) { return f.Name + (IsRecommended(f) ? "（推荐）" : ""); }

        private void RefreshState()
        {
            GameFont.State s = GameFont.Read(directory);
            current.Text = "现在使用：" + (s.Installed ? s.Name : s.Foreign ? "别的程序放的字体" : "游戏里原来的字体");
            restore.Enabled = s.Installed;
        }

        private void ShowSelected()
        {
            int i = list.SelectedIndex;
            use.Enabled = i >= 0;
            hint.Text = i < 0 ? "没有找到能用的字体，可以点“选择字体文件”。"
                : fonts[i].Steady ? "行高和游戏原版接近，显示位置最稳。" : "行高比游戏原版大，文字在游戏里可能略微偏移或被切掉一点边。";
            preview.Invalidate();
        }

        private void Browse()
        {
            using (var d = new OpenFileDialog { Title = "选择字体文件", Filter = "TrueType 字体|*.ttf;*.ttc|全部文件|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                FontFile f = FontFile.Load(d.FileName);
                if (f.Problem != null) { MessageBox.Show(this, "“" + f.Name + "”不能用：" + f.Problem + "。", Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                fonts.Add(f);
                list.SelectedIndex = list.Items.Add(Caption(f));
            }
        }

        private void Change(Action action, string done)
        {
            if (gameRunning()) { MessageBox.Show(this, "请先退出游戏再更换字体。", Title); return; }
            try { action(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "没有成功：" + ex.Message + (ex is UnauthorizedAccessException ? "\n\n游戏目录不允许写入，可以用管理员身份运行本工具后再试。" : ""),
                    Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RefreshState();
                return;
            }
            RefreshState();
            MessageBox.Show(this, done, Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>按游戏里的配色画几行样例。</summary>
        internal static void DrawPreview(Graphics g, Size size, string path)
        {
            try
            {
                using (var c = new PrivateFontCollection())
                {
                    c.AddFontFile(path);
                    FontFamily family = c.Families[0];
                    FontStyle style = new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic }.First(family.IsStyleAvailable);
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    float u = size.Height / 210f;
                    using (var big = new Font(family, 30 * u, style, GraphicsUnit.Pixel))
                    using (var small = new Font(family, 20 * u, style, GraphicsUnit.Pixel))
                    {
                        g.DrawString("青龙偃月刀  攻击力 +1280", big, Brushes.Gold, 12 * u, 14 * u);
                        g.DrawString("增加 35% 攻击速度，冷却时间 12.5 秒\n对周围敌人造成每秒 300 点伤害，持续 8 秒\n魔法 300/1450    Lv.10  QWER", small, Brushes.White, 12 * u, 76 * u);
                    }
                }
            }
            catch (Exception ex) // 预览失败不影响使用：能不能用由 FontFile 判断
            {
                if (!(ex is ArgumentException || ex is FileNotFoundException || ex is InvalidOperationException || ex is System.Runtime.InteropServices.ExternalException)) throw;
                g.DrawString("这个字体无法预览", SystemFonts.DefaultFont, Brushes.White, 12, 12);
            }
        }
    }
}

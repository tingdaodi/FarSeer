using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>选择和恢复游戏分辨率的窗口。</summary>
    internal sealed class ResolutionForm : Dialog
    {
        private readonly Select list = new Select { Width = 200 };
        private readonly List<OptionCard> cards = new List<OptionCard>();
        private readonly List<Size> sizes = new List<Size>();
        private Size target;

        /// <summary>original 为首次修改前的分辨率；Empty 表示还没改过。</summary>
        public ResolutionForm(Size original, Func<bool> gameRunning, Action<Size> rememberOriginal) : base("游戏分辨率")
        {
            Size current = GameSettings.ReadResolution(GameSettings.VideoKey), screen = Screen.PrimaryScreen.Bounds.Size;
            var modes = GameSettings.SupportedResolutions();
            foreach (Size s in new[] { original, screen, current }) if (!s.IsEmpty && !modes.Contains(s)) modes.Insert(0, s);
            foreach (Size s in modes) list.Items.Add(Long(s));
            list.AccessibleName = "其他分辨率";
            target = current.IsEmpty ? screen : current;

            // 最常用的几个直接点；同一个分辨率只出现一次。
            Offer(current, current == screen ? "现在使用，和屏幕一致" : "现在使用");
            Offer(screen, "和屏幕一致");
            Offer(original, "原来的设置");

            Label to = Blocks.Words("", Ui.HighContrast ? Ui.Ink : Ui.Teal, Fonts.Title, true), arrow = Blocks.Words("", Ui.Soft);
            Control change = Blocks.Line(Space.Near, Blocks.Words("现在", Ui.Soft), Blocks.Words(current.IsEmpty ? "未找到" : GameSettings.Show(current), null, Fonts.Title, true), arrow, to);
            Control quick = Blocks.Grid(Math.Max(2, cards.Count), Space.Near, cards.ToArray());
            quick.MinimumSize = new Size(480, 0);
            const string busy = "请先退出游戏再修改，否则游戏退出时会覆盖这个设置。";
            bool running = gameRunning();
            Label note = running ? Blocks.Words(busy, Ui.Orange) : Blocks.Words("下次启动游戏生效。宽屏下人物会被拉宽，可以在“画面”页打开“宽屏修正”。", Ui.Soft);
            note.MaximumSize = new Size(480, 0);

            FlatButton ok = new FlatButton("保存", Look.Primary), restore = new FlatButton("恢复原来的分辨率", Look.Text), cancel = CloseButton("取消");
            restore.Enabled = !running && !original.IsEmpty && original != current;
            Action refresh = () =>
            {
                for (int i = 0; i < cards.Count; i++) cards[i].Checked = sizes[i] == target;
                list.SelectedIndex = modes.IndexOf(target);
                arrow.Text = target != current ? "改成" : "";
                to.Text = target != current ? GameSettings.Show(target) : "";
                ok.Enabled = !running && target != current;
            };
            for (int i = 0; i < cards.Count; i++)
            {
                Size s = sizes[i];
                cards[i].CheckedChanged += (sender, e) => { if (((OptionCard)sender).Checked && target != s) { target = s; refresh(); } };
            }
            list.SelectedIndexChanged += delegate { if (list.SelectedIndex >= 0 && target != modes[list.SelectedIndex]) { target = modes[list.SelectedIndex]; refresh(); } };
            refresh();

            Action<Size> write = s =>
            {
                if (gameRunning()) { Tell(this, "先退出游戏", busy, true); return; }
                try
                {
                    if (original.IsEmpty && !current.IsEmpty) rememberOriginal(current);
                    GameSettings.WriteResolution(GameSettings.VideoKey, s);
                }
                catch (Exception ex) { Tell(this, "分辨率没有保存", ex.Message, true); return; }
                DialogResult = DialogResult.OK;
            };
            ok.Click += delegate { write(target); };
            restore.Click += delegate { write(original); };
            Fill(new Control[] { change, quick, Blocks.Line(Space.Group, Blocks.Words("其他分辨率"), list), note }, new[] { restore }, cancel, ok);
            AcceptButton = ok; CancelButton = cancel;
            ActiveControl = cards.First(c => c.Checked); // 没选中的方块一得到焦点就会被选中，所以焦点从选中的开始
        }

        private void Offer(Size s, string detail)
        {
            if (s.IsEmpty || sizes.Contains(s)) return;
            sizes.Add(s); cards.Add(new OptionCard(GameSettings.Show(s), (GameSettings.Ratio(s) + "  " + detail).Trim()));
        }

        private static string Long(Size s) { string r = GameSettings.Ratio(s); return GameSettings.Show(s) + (r.Length > 0 ? "（" + r + "）" : ""); }
    }
}

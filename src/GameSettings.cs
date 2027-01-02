using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FarSeer
{
    /// <summary>读写游戏自己的分辨率设置（注册表，当前用户）。</summary>
    internal static class GameSettings
    {
        public const string VideoKey = @"Software\Blizzard Entertainment\Warcraft III\Video";

        public static Size ReadResolution(string key)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(key))
            {
                object w = k == null ? null : k.GetValue("reswidth"), h = k == null ? null : k.GetValue("resheight");
                return w is int && h is int ? new Size((int)w, (int)h) : Size.Empty;
            }
        }

        public static void WriteResolution(string key, Size s)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("reswidth", s.Width, RegistryValueKind.DWord);
                k.SetValue("resheight", s.Height, RegistryValueKind.DWord);
            }
        }

        /// <summary>主显示器支持的分辨率，从大到小。</summary>
        public static List<Size> SupportedResolutions()
        {
            var set = new HashSet<Size>();
            for (int i = 0; ; i++)
            {
                Size s;
                if (!Native.DisplayMode(i, out s)) break;
                if (s.Width >= 800 && s.Height >= 600) set.Add(s);
            }
            return set.OrderByDescending(s => s.Width).ThenByDescending(s => s.Height).ToList();
        }
    }

    internal sealed class ResolutionForm : Dialog
    {
        private readonly ComboBox list = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };

        /// <summary>original 为首次修改前的分辨率；Empty 表示还没改过。</summary>
        public ResolutionForm(Size original, Func<bool> gameRunning, Action<Size> rememberOriginal) : base("游戏分辨率")
        {

            Size current = GameSettings.ReadResolution(GameSettings.VideoKey);
            var modes = GameSettings.SupportedResolutions();
            if (!current.IsEmpty && !modes.Contains(current)) modes.Insert(0, current);
            foreach (Size s in modes) list.Items.Add(Show(s));
            list.SelectedIndex = Math.Max(0, modes.IndexOf(current));

            list.AccessibleName = "游戏分辨率"; list.Margin = new Padding(3, 8, 3, 8);
            var now = new Label { AutoSize = true, Text = "当前设置：" + (current.IsEmpty ? "未找到" : Show(current))
                + (original.IsEmpty ? "" : "\n修改前的原始设置：" + Show(original)) };
            var note = new Label { AutoSize = true, ForeColor = Ui.Soft, Text = "下次启动游戏生效。\n宽屏下画面会被横向拉伸，可在主窗口“画面”页打开“宽屏修正”。" };
            FlatButton ok = new FlatButton("保存", Look.Primary), restore = new FlatButton("恢复原来的分辨率") { Enabled = !original.IsEmpty }, cancel = CloseButton("取消");
            Action<Size> write = s =>
            {
                if (gameRunning())
                {
                    MessageBox.Show(this, "请先退出游戏再修改，否则游戏退出时会覆盖这个设置。", "游戏分辨率");
                    return;
                }
                try
                {
                    if (original.IsEmpty && !current.IsEmpty) rememberOriginal(current);
                    GameSettings.WriteResolution(GameSettings.VideoKey, s);
                }
                catch (Exception ex) { MessageBox.Show(this, "分辨率没有保存：" + ex.Message, "游戏分辨率"); return; }
                DialogResult = DialogResult.OK;
            };
            ok.Enabled = modes.Count > 0;
            ok.Click += delegate { write(modes[list.SelectedIndex]); };
            restore.Click += delegate { write(original); };
            Fill(new Control[] { now, list, note }, restore, ok, cancel);
            AcceptButton = ok; CancelButton = cancel;
        }

        private static string Show(Size s) { return s.Width + " × " + s.Height; }
    }
}

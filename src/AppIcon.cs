using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>内置的几款图标，来自 icons\*.ico，编译时打包进程序。</summary>
    internal static class AppIcon
    {
        // 名称写进 config.json，同时是资源名；第一个是默认值。
        public static readonly string[] Names = { "Eye", "Wolf", "Orb", "Keycap", "Bolt" };
        public static readonly string[] Titles = { "先知之眼", "灵狼", "水晶球", "键帽之眼", "闪电 F" };

        /// <summary>不认识的名称一律当作默认图标。</summary>
        public static string Valid(string name) { return Array.IndexOf(Names, name) >= 0 ? name : Names[0]; }

        /// <summary>包含全部尺寸的图标，由调用者释放。</summary>
        public static Icon Load(string name)
        {
            using (var s = typeof(AppIcon).Assembly.GetManifestResourceStream("FarSeer.icons." + Valid(name) + ".ico"))
                return new Icon(s);
        }

        /// <summary>取最接近的一档尺寸，再缩放到 size。</summary>
        public static Bitmap Draw(string name, int size)
        {
            var bmp = new Bitmap(size, size);
            using (var all = Load(name))
            using (var one = new Icon(all, size, size))
            using (var image = one.ToBitmap())
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(image, 0, 0, size, size);
            }
            return bmp;
        }
    }

    /// <summary>选择图标。点一款立即生效。</summary>
    internal sealed class IconForm : Dialog
    {
        public IconForm(string current, Func<string, bool> choose) : base("更换图标")
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            for (int i = 0; i < AppIcon.Names.Length; i++)
            {
                string name = AppIcon.Names[i];
                var b = new RadioButton
                {
                    Appearance = Appearance.Button, Text = AppIcon.Titles[i], Image = AppIcon.Draw(name, Ui.S(72)), FlatStyle = FlatStyle.Flat, BackColor = Color.White,
                    TextImageRelation = TextImageRelation.ImageAboveText, TextAlign = ContentAlignment.MiddleCenter,
                    AutoSize = true, MinimumSize = new Size(100, 110), Checked = name == AppIcon.Valid(current)
                };
                b.FlatAppearance.BorderColor = Ui.Edge; b.FlatAppearance.CheckedBackColor = Ui.Chosen; b.FlatAppearance.MouseOverBackColor = Ui.Tint;
                b.Click += delegate { if (!choose(name)) Close(); };
                row.Controls.Add(b);
            }
            var note = new Label { AutoSize = true, ForeColor = Ui.Soft, Margin = new Padding(3, 8, 3, 0),
                Text = "点一款立即生效，窗口、任务栏和托盘会一起更换。\nFarSeer.exe 文件和快捷方式的图标不变。" };
            FlatButton close = CloseButton();
            Fill(new Control[] { row, note }, close);
            AcceptButton = close; CancelButton = close;
        }
    }
}

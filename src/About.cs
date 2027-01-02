using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>版本号只在 AssemblyInfo.cs 里写一次，窗口标题和“关于”都从这里取。</summary>
    internal static class AppInfo
    {
        public const string Home = "https://github.com/tingdaodi/FarSeer";
        public static readonly string Version = Show(typeof(AppInfo).Assembly.GetName().Version);

        /// <summary>修复版显示三位，例如 V3.16.1；第三位是 0 时省略。</summary>
        internal static string Show(System.Version v) { return "V" + v.ToString(v.Build > 0 ? 3 : 2); }
    }

    /// <summary>“关于”窗口。本工具自己不联网，链接都交给浏览器打开。</summary>
    internal sealed class AboutForm : Form
    {
        private readonly Bitmap image;

        public AboutForm(string icon)
        {
            Text = "关于 FarSeer 先知";
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

            int size;
            using (var g = CreateGraphics()) size = (int)(64 * g.DpiX / 96);
            image = AppIcon.Draw(icon, size);

            var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(16) };
            root.Controls.Add(new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.AutoSize, Margin = new Padding(3, 3, 16, 3) }, 0, 0);

            var text = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
            text.Controls.Add(new Label { Text = "FarSeer 先知 " + AppInfo.Version, AutoSize = true, Font = new Font(Font.FontFamily, 14F, FontStyle.Bold) });
            text.Controls.Add(Line("魔兽争霸3 单机改键与画面助手"));
            text.Controls.Add(Line("修改画面的功能支持 1.27a 和 1.24e。仅供单机和本地游戏使用。"));
            text.Controls.Add(Line("开源软件，MIT 许可证。不联网，不记录按键内容。"));

            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 8) };
            links.Controls.Add(Link("使用说明", AppInfo.Home + "/blob/main/docs/usage.md"));
            links.Controls.Add(Link("查看新版本", AppInfo.Home + "/releases"));
            links.Controls.Add(Link("反馈问题", AppInfo.Home + "/issues"));
            links.Controls.Add(Link("项目主页", AppInfo.Home));
            text.Controls.Add(links);
            root.Controls.Add(text, 1, 0);

            var close = new Button { Text = "关闭", AutoSize = true, DialogResult = DialogResult.OK, Anchor = AnchorStyles.Right };
            root.Controls.Add(close, 1, 1);
            Controls.Add(root);
            AcceptButton = close; CancelButton = close;
            ActiveControl = close;
        }

        private static Label Line(string text) { return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 4, 3, 0) }; }

        private LinkLabel Link(string text, string url)
        {
            var l = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(3, 0, 12, 0) };
            l.LinkClicked += delegate
            {
                // 交给资源管理器打开：本工具以管理员身份运行时，浏览器也不会跟着拿到管理员权限。
                try { using (Process.Start("explorer.exe", url)) { } }
                catch (System.ComponentModel.Win32Exception ex) { MessageBox.Show(this, "打不开浏览器：" + ex.Message + "\n" + url, Text); }
            };
            return l;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && image != null) image.Dispose();
        }
    }
}

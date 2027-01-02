using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>版本号只在 AssemblyInfo.cs 里写一次，窗口标题和“关于”都从这里取。</summary>
    internal static class AppInfo
    {
        public const string Home = "https://github.com/tingdaodi/FarSeer";
        /// <summary>完整版本号，例如 4.0.0-rc.1，前面加 v 就是 Git 标签。</summary>
        public static readonly string Full = ((AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(AppInfo).Assembly, typeof(AssemblyInformationalVersionAttribute))).InformationalVersion;
        public static readonly string Version = Show(Full);

        /// <summary>预发布版原样显示，例如 V4.0.0-rc.1；正式版第三位是 0 时省略，例如 V4.0、V3.16.1。</summary>
        internal static string Show(string full) { return "V" + (!full.Contains("-") && full.EndsWith(".0") ? full.Substring(0, full.Length - 2) : full); }
    }

    /// <summary>“关于”窗口。本工具自己不联网，链接都交给浏览器打开。</summary>
    internal sealed class AboutForm : Dialog
    {
        private readonly Bitmap image;

        public AboutForm(string icon) : base("关于 FarSeer 先知")
        {
            StartPosition = FormStartPosition.CenterScreen; // 也可能从托盘打开，那时主窗口是隐藏的
            image = AppIcon.Draw(icon, Ui.S(64));

            Label title = Blocks.Words("FarSeer 先知 " + AppInfo.Version, null, Fonts.Hero, true);
            Control links = Blocks.Line(Space.Edge, Link("使用说明", AppInfo.Home + "/blob/main/docs/usage.md"), Link("查看新版本", AppInfo.Home + "/releases"),
                Link("反馈问题", AppInfo.Home + "/issues"), Link("项目主页", AppInfo.Home));
            Control lines = Blocks.Stack(Space.Tight, title, Blocks.Words("魔兽争霸3 单机改键与画面助手"),
                Blocks.Words("修改画面的功能支持 1.27a 和 1.24e。仅供单机和本地游戏使用。", Ui.Soft), Blocks.Words("开源软件，MIT 许可证。不联网，不记录按键内容。", Ui.Soft));
            TableLayoutPanel root = Blocks.Table(2);
            root.Controls.Add(new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.AutoSize, Margin = new Padding(Space.None, Space.None, Space.Edge, Space.None) }, 0, 0);
            root.Controls.Add(Blocks.Stack(Space.Group, lines, links), 1, 0);

            FlatButton close = CloseButton();
            Fill(new Control[] { root }, new FlatButton[0], close);
            AcceptButton = close; CancelButton = close;
            ActiveControl = close;
        }

        private FlatButton Link(string text, string url)
        {
            return new FlatButton(text, Look.Text, () =>
            {
                // 交给资源管理器打开：本工具以管理员身份运行时，浏览器也不会跟着拿到管理员权限。
                // 写完整路径，以免运行到别处的同名程序。
                try { using (Process.Start(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), url)) { } }
                catch (System.ComponentModel.Win32Exception ex) { Tell(this, "打不开浏览器", ex.Message + "\n" + url, true); }
            }) { MinimumSize = new Size(0, 24), Cursor = Cursors.Hand, AccessibleRole = AccessibleRole.Link };
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && image != null) image.Dispose();
        }
    }
}

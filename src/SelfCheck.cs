using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace FarSeer
{
    internal enum Level { Good, Info, Warn, Bad }

    internal sealed class CheckItem
    {
        public readonly Level Level; public readonly string Title, Detail;
        public CheckItem(Level level, string title, string detail) { Level = level; Title = title; Detail = detail; }
        public string Mark { get { return new[] { "✓", "·", "!", "✗" }[(int)Level]; } }
    }

    /// <summary>自检需要的、只有运行时才知道的情况。</summary>
    internal sealed class Situation
    {
        public bool GameRunning, InputBlocked, ViewNeedsAdmin, HooksReady, RemapOn, Chat, Unsaved;
        public Health View; public string ViewStatus = "";
        public Size Resolution;
        public string FontKey = GameFont.RegistryKey;
    }

    /// <summary>一键自检：逐项检查，说明哪里不对、该怎么办。只读取，不改任何设置。</summary>
    internal static class SelfCheck
    {
        public static List<CheckItem> Run(Config c, string configPath, Situation s)
        {
            var list = new List<CheckItem>();
            Action<Level, string, string> add = (level, title, detail) => list.Add(new CheckItem(level, title, detail));
            bool memory = c.ViewHeightOn || c.WideFix || c.RevealMap || c.FixText;

            // 游戏
            string folder = File.Exists(c.GamePath) ? Path.GetDirectoryName(c.GamePath) : null;
            string dll = folder == null ? null : Path.Combine(folder, "Game.dll");
            if (folder == null) add(Level.Bad, "游戏目录", "没有找到 War3.exe，请点“选择游戏目录”。");
            else if (!File.Exists(dll)) add(Level.Bad, "游戏目录", "这个目录里没有 Game.dll，可能选错了，请重新选择。");
            else
            {
                add(Level.Good, "游戏目录", "已找到 War3.exe 和 Game.dll。");
                string version = Report.DllVersion(dll), name = ViewPatch.NameOf(version);
                if (name != null) add(Level.Good, "游戏版本", name + "（" + version + "），支持全部功能。");
                else add(memory ? Level.Bad : Level.Info, "游戏版本", version + "：改键可以用；视野高度、宽屏修正、开全图和修复文字重叠只支持 1.27a 和 1.24e，在这个版本里不会生效。");
                Font(add, folder, s.FontKey);
            }
            add(s.GameRunning ? Level.Good : Level.Info, "游戏状态", s.GameRunning ? "正在运行。" : "没有运行。点“启动游戏”进入后再检查一次，结果更完整。");

            // 改键
            if (!s.HooksReady) add(Level.Bad, "改键", "键盘或鼠标钩子没有装上，可能被安全软件拦截。请重新打开本工具。");
            else if (s.InputBlocked) add(Level.Bad, "改键", "游戏以管理员身份运行，系统不让本工具向它发送按键。请点“以管理员身份重启”。");
            else if (!s.RemapOn) add(Level.Info, "改键", "已暂停。进入地图后按 " + c.ToggleKey + " 开启。");
            else if (s.Chat) add(Level.Info, "改键", "工具认为你正在聊天，所以暂停了。误判时按 " + c.ToggleKey + " 恢复。");
            else add(Level.Good, "改键", "已开启。");

            List<string> errors = c.Validate(null);
            if (errors.Count > 0) add(Level.Bad, "键位设置", string.Join("；", errors) + "。");
            else if (s.Unsaved) add(Level.Warn, "键位设置", "窗口里有未保存的修改，还没有生效。请点“保存并应用”。");
            else add(Level.Good, "键位设置", "没有冲突，已全部保存。");

            // 画面
            if (!memory) add(Level.Info, "画面功能", "都没有勾选，不会读写游戏内存。");
            else if (!s.GameRunning) add(Level.Info, "画面功能", "已勾选，用“启动游戏”进入后生效。");
            else if (s.ViewNeedsAdmin) add(Level.Bad, "画面功能", "游戏不是用“启动游戏”打开的。请点“以管理员身份重启”，游戏不用重开。");
            else if (s.View == Health.Good) add(Level.Good, "画面功能", s.ViewStatus + "。");
            else if (s.View == Health.Bad) add(Level.Bad, "画面功能", s.ViewStatus + "。");
            else add(Level.Info, "画面功能", "还没写入：请切到游戏里等两秒，再回来检查。");

            if (!s.Resolution.IsEmpty && ViewPatch.WideFactor(s.Resolution.Width, s.Resolution.Height) > 1 && !c.WideFix)
                add(Level.Info, "画面比例", "游戏分辨率是宽屏（" + s.Resolution.Width + " × " + s.Resolution.Height + "），人物会被横向拉宽。介意的话可以勾选“宽屏修正”。");

            // 工具自己
            string problem = Writable(Path.GetDirectoryName(configPath));
            if (problem == null) add(Level.Good, "保存设置", "程序所在的文件夹可以写入。");
            else add(Level.Bad, "保存设置", "程序所在的文件夹不能写入，设置存不下来。请把程序移到别的文件夹。（" + problem + "）");
            if (Safety.Last != null) add(Level.Warn, "意外错误", "这次运行中出过错：" + Safety.Last + "。反馈时请附上程序旁的 error.log。");
            return list;
        }

        private static void Font(Action<Level, string, string> add, string folder, string key)
        {
            try
            {
                GameFont.State f = GameFont.Read(folder);
                if (f.Foreign) add(Level.Info, "游戏字体", "游戏目录里有别的程序放的 t.mpq，本工具不会改动它，也不能更换字体。");
                else if (f.Installed && GameFont.Loads(folder, key)) add(Level.Good, "游戏字体", "已换成“" + f.Name + "”。");
                else if (f.Installed) add(Level.Warn, "游戏字体", "已换成“" + f.Name + "”，但让游戏加载它的文件或设置不见了。请在“更换字体”里重新选一次。");
            }
            catch (IOException ex) { add(Level.Warn, "游戏字体", "读取失败：" + ex.Message); }
            catch (UnauthorizedAccessException ex) { add(Level.Warn, "游戏字体", "读取失败：" + ex.Message); }
        }

        /// <summary>能写返回 null，否则返回原因。用一个随即删除的临时文件试。</summary>
        private static string Writable(string folder)
        {
            try
            {
                using (new FileStream(Path.Combine(folder, "FarSeer." + Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 16, FileOptions.DeleteOnClose)) { }
                return null;
            }
            catch (IOException ex) { return ex.GetType().Name; } // 原文里有路径，会被复制出去
            catch (UnauthorizedAccessException) { return "没有权限"; }
        }

        public static string Summary(List<CheckItem> list)
        {
            int bad = list.Count(i => i.Level == Level.Bad), warn = list.Count(i => i.Level == Level.Warn);
            return bad > 0 ? "发现 " + bad + " 个问题" + (warn > 0 ? "，另有 " + warn + " 处需要留意" : "") : warn > 0 ? "有 " + warn + " 处需要留意" : "没有发现问题";
        }

        public static string Text(List<CheckItem> list)
        {
            var s = new StringBuilder("自检：" + Summary(list) + "\r\n");
            foreach (CheckItem i in list) s.AppendLine(i.Mark + " " + i.Title + "：" + i.Detail);
            return s.ToString();
        }
    }

    internal sealed class CheckForm : Form
    {
        private readonly Func<List<CheckItem>> run;
        private readonly Label summary = new Label { AutoSize = true, Margin = new Padding(3, 3, 3, 10) };
        private readonly TableLayoutPanel table = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = new Padding(0) };
        private List<CheckItem> list;

        /// <param name="copy">把自检结果复制出去，由主窗口附上诊断信息。</param>
        public CheckForm(Func<List<CheckItem>> run, Action<string> copy)
        {
            this.run = run;
            Text = "一键自检";
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            summary.Font = new Font(Font.FontFamily, 12F, FontStyle.Bold);

            var again = new Button { Text = "重新检查", AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
            var all = new Button { Text = "复制结果", AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
            var close = new Button { Text = "关闭", AutoSize = true, Padding = new Padding(6, 2, 6, 2), DialogResult = DialogResult.OK };
            again.Click += delegate { Check(); };
            all.Click += delegate { copy(SelfCheck.Text(list)); };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 10, 0, 0) };
            buttons.Controls.AddRange(new Control[] { all, again, close });

            var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14) };
            root.Controls.Add(summary); root.Controls.Add(table); root.Controls.Add(buttons);
            Controls.Add(root);
            AcceptButton = close; CancelButton = close;
            Check();
        }

        private void Check()
        {
            list = run();
            table.SuspendLayout();
            while (table.Controls.Count > 0) table.Controls[0].Dispose();
            float scale = CurrentAutoScaleDimensions.Width / 96F; // 第一次在缩放之前，由窗口统一放大；之后要自己乘
            int width = (int)(560 * (IsHandleCreated ? scale : 1));
            for (int i = 0; i < list.Count; i++)
            {
                CheckItem item = list[i];
                Color color = new[] { Color.ForestGreen, Color.Gray, Color.DarkOrange, Color.Firebrick }[(int)item.Level];
                table.Controls.Add(new Label { Text = item.Mark, AutoSize = true, ForeColor = color, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 4, 3, 4) }, 0, i);
                table.Controls.Add(new Label { Text = item.Title, AutoSize = true, Margin = new Padding(3, 4, 12, 4) }, 1, i);
                table.Controls.Add(new Label { Text = item.Detail, AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = item.Level >= Level.Warn ? color : SystemColors.ControlText, Margin = new Padding(3, 4, 3, 4) }, 2, i);
            }
            table.ResumeLayout();
            summary.Text = SelfCheck.Summary(list);
        }
    }
}
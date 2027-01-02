using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>显示一键自检结果的窗口。</summary>
    internal sealed class CheckForm : Dialog
    {
        private readonly Func<List<CheckItem>> run;
        private readonly Label summary = Blocks.Words("", null, Fonts.Title, true);
        private readonly TableLayoutPanel table = Blocks.Table(3);
        private List<CheckItem> list;

        /// <param name="copy">把自检结果复制出去，由主窗口附上诊断信息；返回是否成功。</param>
        public CheckForm(Func<List<CheckItem>> run, Func<string, bool> copy) : base("一键自检")
        {
            this.run = run;
            FlatButton again = new FlatButton("重新检查", Look.Plain, Check), all = new FlatButton("复制结果"), close = CloseButton();
            all.Click += delegate { if (copy(SelfCheck.Text(list))) all.Flash("已复制 ✓"); };
            Check();
            Fill(new Control[] { summary, new Card(table) }, new[] { all }, again, close);
            AcceptButton = close; CancelButton = close;
        }

        private void Check()
        {
            list = run();
            table.SuspendLayout();
            while (table.Controls.Count > 0) table.Controls[0].Dispose();
            Func<int, int> size = n => IsHandleCreated ? Ui.S(n) : n; // 第一次在缩放之前，由窗口统一放大；之后要自己乘
            int line = size(Space.Tight);
            for (int i = 0; i < list.Count; i++)
            {
                CheckItem item = list[i];
                Color color = new[] { Ui.Green, Ui.Soft, Ui.Orange, Ui.Red }[(int)item.Level];
                Label mark = Blocks.Words(item.Mark, color, Fonts.Body, true), name = Blocks.Words(item.Title), detail = Blocks.Words(item.Detail, item.Level >= Level.Warn ? color : Ui.Ink);
                mark.Margin = new Padding(Space.None, line, size(Space.Near), line); name.Margin = new Padding(Space.None, line, size(Space.Edge), line); detail.Margin = new Padding(Space.None, line, Space.None, line);
                detail.MaximumSize = new Size(size(560), 0);
                table.Controls.Add(mark, 0, i); table.Controls.Add(name, 1, i); table.Controls.Add(detail, 2, i);
            }
            table.ResumeLayout();
            summary.Text = SelfCheck.Summary(list);
        }
    }
}

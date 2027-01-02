using System;
using System.Drawing;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>弹窗的公共样式，和主窗口一致。先放好内容，最后调用 Fill。</summary>
    internal class Dialog : Form
    {
        public Dialog(string title)
        {
            SuspendLayout(); // 控件都放好之后再统一缩放
            Text = title; Font = Fonts.Get(Fonts.Body); BackColor = Ui.Back; ForeColor = Ui.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        /// <summary>从上到下放内容，最下面一行是按钮。left 是靠左的次要操作，right 靠右，最右边的是主要操作。</summary>
        public void Fill(Control[] parts, FlatButton[] left, params FlatButton[] right)
        {
            var line = Blocks.Table(2);
            line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            line.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            line.Controls.Add(Blocks.Line(Space.Near, left), 0, 0); line.Controls.Add(Blocks.Line(Space.Near, right), 1, 0);
            line.Controls[0].Margin = new Padding(Space.None, Space.None, left.Length > 0 ? Space.Wide : Space.None, Space.None);
            var root = Blocks.Table(1);
            root.Padding = new Padding(Space.Wide);
            foreach (Control c in parts) { c.Margin = new Padding(Space.None, Space.None, Space.None, Space.Edge); root.Controls.Add(c); }
            root.Controls.Add(line);
            Controls.Add(root);
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(true);
        }

        public static FlatButton CloseButton(string text = "关闭") { return new FlatButton(text) { DialogResult = text == "关闭" ? DialogResult.OK : DialogResult.Cancel }; }

        /// <summary>显示一条消息，代替系统的消息框。warn 表示没有成功，会多一个感叹号和提示音。</summary>
        public static void Tell(IWin32Window owner, string title, string text, bool warn = false)
        {
            var ok = new FlatButton("知道了", Look.Primary) { DialogResult = DialogResult.OK };
            using (Dialog d = Message(title, text, warn, ok)) { d.CancelButton = ok; if (warn) System.Media.SystemSounds.Exclamation.Play(); d.Ask(owner); }
        }

        /// <summary>一段话加几个按钮，最后一个是默认的。</summary>
        public static Dialog Message(string title, string text, bool warn, params FlatButton[] right)
        {
            var d = new Dialog(title);
            Label words = Blocks.Words(text); words.MaximumSize = new Size(420, 0); words.MinimumSize = new Size(220, 0);
            FlatButton last = right[right.Length - 1];
            last.AccessibleDescription = text; // 读屏软件念到按钮时，把内容一起念出来
            d.Fill(new Control[] { warn ? (Control)Blocks.Line(Space.Group, new Alert(), words) : words }, new FlatButton[0], right);
            d.AcceptButton = last; d.ActiveControl = last;
            return d;
        }

        /// <summary>主窗口收在托盘里时，没有可以对齐的位置，就放在屏幕中间。</summary>
        public DialogResult Ask(IWin32Window owner)
        {
            var f = owner as Form;
            if (f != null && (!f.Visible || f.WindowState == FormWindowState.Minimized)) { StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true; }
            return ShowDialog(owner);
        }

        /// <summary>橙色圆点里的感叹号。</summary>
        private sealed class Alert : Control
        {
            public Alert() { Size = new Size(20, 20); SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Parent.BackColor);
                Ui.Box(e.Graphics, ClientRectangle, 10, Ui.Orange, Color.Empty);
                Ui.Text(e.Graphics, "!", Fonts.Get(Fonts.Body, true), ClientRectangle, Ui.Panel, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}

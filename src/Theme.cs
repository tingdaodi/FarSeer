using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>间距只有这几档，按两样东西的关系选。写法是 96 DPI 下的像素，由窗口统一缩放。测试会检查有没有用别的数值。</summary>
    internal static class Space
    {
        public const int None = 0;
        public const int Tight = 4;   // 同一件事：名称和它的说明
        public const int Near = 8;    // 同类并排：按钮之间、格子之间
        public const int Group = 12;  // 卡片之间，卡片上下的内边距
        public const int Edge = 16;   // 卡片左右的内边距、窗口边缘、文字和右侧控件
        public const int Wide = 20;   // 弹窗四周、每页最重要的卡片
        public static readonly int[] All = { None, Tight, Near, Group, Edge, Wide };
    }

    /// <summary>控件的固定尺寸和圆角，96 DPI 下的像素。</summary>
    internal static class Sizes
    {
        public const int Control = 32; // 按钮、下拉框、输入框
        public const int Nav = 40;     // 导航和方案列表
        public const int Row = 48;     // 一行设置
        public const int Round = 8;    // 控件的圆角
        public const int CardRound = 12;
    }

    /// <summary>字号，单位是磅。字体共用，不要释放。</summary>
    internal static class Fonts
    {
        public const float Small = 8F, Body = 9F, Row = 10.5F, Title = 12F, Hero = 14F;
        public static readonly float[] All = { Small, Body, Row, Title, Hero };
        private static readonly Dictionary<float, Font> plain = new Dictionary<float, Font>(), bold = new Dictionary<float, Font>();

        public static Font Get(float size, bool strong = false)
        {
            Dictionary<float, Font> d = strong ? bold : plain;
            Font f;
            if (!d.TryGetValue(size, out f)) d[size] = f = new Font("Microsoft YaHei UI", size, strong ? FontStyle.Bold : FontStyle.Regular);
            return f;
        }
    }

    /// <summary>颜色按用途取名。名字以 On 开头的是写在那种底色上的文字。</summary>
    internal static partial class Ui
    {
        public static bool HighContrast;
        public static Color Back, Panel, Ink, Soft, Line, Edge, CellEdge, Muted, Quiet,
            Dark, OnDark, DarkSoft, DarkEdge, Teal, OnTeal, Tint, Chosen, OnChosen, Gold, OnGold,
            Off, Red, Orange, Green, Amber, Slate, ItemKey, Mark;

        static Ui() { Load(SystemInformation.HighContrast); }

        private static Color Rgb(int v) { return Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255); }

        /// <summary>选用平时的颜色，或者 Windows 高对比度模式的系统颜色。程序启动时决定，之后切换要重新打开程序。</summary>
        internal static void Load(bool highContrast)
        {
            HighContrast = highContrast;
            if (!highContrast)
            {
                Back = Rgb(0xF3F5F5); Panel = Color.White; Ink = Rgb(0x16211F); Soft = Rgb(0x4A5856);
                Line = Rgb(0xE3E8E7);     // 行之间的细线
                Edge = Rgb(0x8A9795);     // 按钮和输入框的边
                CellEdge = Rgb(0xB4BFBD); // 按键格子的边：格子很多，淡一些
                Muted = Rgb(0xD5DCDB);    // 键盘图上不能用的键
                Quiet = Rgb(0xE9EEED);    // 没开的“智能”、加减按钮
                Dark = Rgb(0x0B3B47); OnDark = Color.White; DarkSoft = Rgb(0xBCD6DB); DarkEdge = Rgb(0x5E8690);
                Teal = Rgb(0x0B6A7C); OnTeal = Color.White; Tint = Rgb(0xE1EFF2); Chosen = Rgb(0xD3E6EA); OnChosen = Ink;
                Gold = Rgb(0xFFD166); OnGold = Ink;
                Off = Rgb(0x7F8C8A); Red = Rgb(0xB3261E); Orange = Rgb(0xB45309); Green = Rgb(0x0B8F6A);
                Amber = Rgb(0xD97706);    // 只用于状态圆点和图标，比 Orange 亮，和 Red 容易区分；文字用 Orange
                Slate = Rgb(0x3F4A4D); ItemKey = Orange; Mark = Rgb(0xFFB703);
                return;
            }
            Color back = SystemColors.Window, text = SystemColors.WindowText, fill = SystemColors.Highlight, on = SystemColors.HighlightText;
            Back = Panel = Muted = Quiet = Dark = Tint = back;
            Ink = Soft = Line = Edge = CellEdge = OnDark = DarkSoft = DarkEdge = Red = Orange = Green = Amber = Mark = text; // 状态都另有文字说明，不只靠颜色
            Teal = Chosen = Gold = Slate = ItemKey = fill; OnTeal = OnChosen = OnGold = on;
            Off = SystemColors.GrayText;
        }

        private static readonly float Factor = ReadFactor();
        private static float ReadFactor() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96F; }
        public static int S(int px, float zoom = 1) { return (int)Math.Round(px * Factor * zoom); }
    }
}

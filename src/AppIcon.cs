using System;
using System.Drawing;
using System.Drawing.Drawing2D;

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
}

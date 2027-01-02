using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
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

        public static string Show(Size s) { return s.Width + " × " + s.Height; }

        private static readonly Size[] Ratios = { new Size(5, 4), new Size(4, 3), new Size(3, 2), new Size(16, 10), new Size(5, 3), new Size(16, 9), new Size(21, 9), new Size(32, 9) };

        /// <summary>常见的宽高比，例如“16:9”；都不接近时返回空字符串。1366 × 768 这类不是整数比的，也算 16:9。</summary>
        public static string Ratio(Size s)
        {
            if (s.Width <= 0 || s.Height <= 0) return "";
            double r = (double)s.Width / s.Height;
            Size near = Ratios.OrderBy(x => Math.Abs(r * x.Height / x.Width - 1)).First();
            return Math.Abs(r * near.Height / near.Width - 1) < 0.03 ? near.Width + ":" + near.Height : "";
        }
    }
}

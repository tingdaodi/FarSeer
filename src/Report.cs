using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>“复制诊断信息”的内容。不含文件路径（可能带有用户名）、方案名称和聊天内容。</summary>
    internal static class Report
    {
        public static string Build(Config c, string viewStatus, bool gameElevated, string actions)
        {
            var s = new StringBuilder();
            s.AppendLine("FarSeer " + AppInfo.Version + (Native.IsElevated(Process.GetCurrentProcess().Id) ? "（管理员）" : "（普通权限）"));
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            float dpi;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX;
            s.AppendLine("系统：Windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " 64 位" : " 32 位")
                + "，主屏幕 " + screen.Width + "×" + screen.Height + "，缩放 " + Math.Round(dpi / 0.96) + "%");
            s.AppendLine("游戏：" + Game(c.GamePath) + "，分辨率设置 " + Resolution() + (c.GameWindowed ? "，窗口模式" : "") + (gameElevated ? "，权限高于本工具" : ""));
            s.AppendLine("内存功能：" + (string.IsNullOrEmpty(viewStatus) ? "还没有状态" : viewStatus));

            var on = new List<string>();
            Action<bool, string> add = (enabled, name) => { if (enabled) on.Add(name); };
            add(c.ViewHeightOn, "视野高度 " + c.ViewHeight); add(c.ViewHeightOn && c.ViewWheel, "Ctrl+滚轮"); add(c.WideFix, "宽屏修正");
            add(c.RevealMap, "开全图"); add(c.FixText, "修复文字重叠"); add(c.HoldAllyBar, "友军血条"); add(c.HoldEnemyBar, "敌军血条");
            add(c.BlockWin, "屏蔽 Win 键"); add(c.LockMouse, "锁定鼠标"); add(c.LearnRemap, "学习技能改点上排"); add(c.StartPaused, "新开游戏先暂停");
            s.AppendLine("已开启：" + (on.Count == 0 ? "无" : string.Join("、", on)));
            s.AppendLine("总开关 " + c.ToggleKey + "，延迟 " + c.ClickDelayMs + "ms，方案 " + c.Profiles.Count + " 个");
            s.AppendLine("技能栏位置 " + Area(c.GridLeft, c.GridTop, c.GridRight, c.GridBottom) + "，包裹栏位置 " + Area(c.ItemLeft, c.ItemTop, c.ItemRight, c.ItemBottom));
            if (Safety.Last != null) s.AppendLine("最近的意外错误：" + Safety.Last + "（详细内容在 error.log）");
            s.AppendLine();
            s.AppendLine("最近的动作：");
            s.Append(actions.Length == 0 ? "（还没有记录：请先进入游戏试几次）" : actions);
            return s.ToString();
        }

        private static string Game(string exe)
        {
            if (!File.Exists(exe)) return "没有找到 War3.exe";
            string dll = Path.Combine(Path.GetDirectoryName(exe), "Game.dll");
            return File.Exists(dll) ? "Game.dll " + DllVersion(dll) : "目录里没有 Game.dll";
        }

        /// <summary>文件版本，例如 1.27.0.52240；读不到时是“版本未知”。</summary>
        internal static string DllVersion(string dll)
        {
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(dll);
                return v.FileVersion == null ? "版本未知" : v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart + "." + v.FilePrivatePart;
            }
            catch (IOException) { return "版本未知"; }
        }

        private static string Resolution()
        {
            Size r = GameSettings.ReadResolution(GameSettings.VideoKey);
            return r.IsEmpty ? "未找到" : r.Width + "×" + r.Height;
        }

        private static string Area(double left, double top, double right, double bottom)
        {
            return left.ToString("0.000") + "," + top.ToString("0.000") + "-" + right.ToString("0.000") + "," + bottom.ToString("0.000");
        }
    }
}
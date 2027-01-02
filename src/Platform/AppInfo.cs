using System;
using System.Reflection;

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
}

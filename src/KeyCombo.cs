using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace FarSeer
{
    /// <summary>一个按键组合，例如 Q、Alt+Q、Mouse4。</summary>
    public sealed class KeyCombo
    {
        public readonly bool Ctrl, Alt, Shift;
        public readonly int Vk;

        private static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            {0x04, "Mouse3"}, {0x05, "Mouse4"}, {0x06, "Mouse5"},
            {0x20, "Space"}, {0x09, "Tab"}, {0x14, "CapsLock"}, {0x13, "Pause"}, {0x91, "ScrollLock"},
            {0x21, "PageUp"}, {0x22, "PageDown"}, {0x23, "End"}, {0x24, "Home"},
            {0x25, "Left"}, {0x26, "Up"}, {0x27, "Right"}, {0x28, "Down"},
            {0x2D, "Insert"}, {0x2E, "Delete"},
            {0x6A, "Num*"}, {0x6B, "NumPlus"}, {0x6D, "Num-"}, {0x6E, "Num."}, {0x6F, "Num/"},
            {0xBA, ";"}, {0xBB, "="}, {0xBC, ","}, {0xBD, "-"}, {0xBE, "."}, {0xBF, "/"},
            {0xC0, "`"}, {0xDB, "["}, {0xDC, "\\"}, {0xDD, "]"}, {0xDE, "'"}
        };
        private static readonly Dictionary<string, int> Codes = BuildCodes();

        private static Dictionary<string, int> BuildCodes()
        {
            for (int i = 0; i < 26; i++) Names[0x41 + i] = ((char)('A' + i)).ToString();
            for (int i = 0; i < 10; i++) { Names[0x30 + i] = i.ToString(); Names[0x60 + i] = "Num" + i; }
            for (int i = 1; i <= 24; i++) Names[0x6F + i] = "F" + i;
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Names) d[p.Value] = p.Key;
            return d;
        }

        public KeyCombo(int vk, bool ctrl, bool alt, bool shift)
        {
            Vk = vk; Ctrl = ctrl; Alt = alt; Shift = shift;
        }

        /// <summary>该键是否允许绑定。Enter/Esc/Win/左右键等保留给游戏和系统。</summary>
        public static bool IsBindable(int vk) { return Names.ContainsKey(vk); }

        /// <summary>空字符串返回 null（未绑定）；无法识别时抛 FormatException。</summary>
        public static KeyCombo Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            bool c = false, a = false, s = false;
            string rest = text.Trim();
            while (true)
            {
                if (rest.StartsWith("Ctrl+", StringComparison.OrdinalIgnoreCase)) { c = true; rest = rest.Substring(5); }
                else if (rest.StartsWith("Alt+", StringComparison.OrdinalIgnoreCase)) { a = true; rest = rest.Substring(4); }
                else if (rest.StartsWith("Shift+", StringComparison.OrdinalIgnoreCase)) { s = true; rest = rest.Substring(6); }
                else break;
            }
            int vk;
            if (!Codes.TryGetValue(rest, out vk)) throw new FormatException("无法识别的按键：" + text);
            return new KeyCombo(vk, c, a, s);
        }

        public override string ToString()
        {
            string n;
            if (!Names.TryGetValue(Vk, out n)) n = "?";
            return (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + n;
        }

        /// <summary>Ctrl/Alt 必须完全一致；allowExtraShift 时允许多按 Shift（排队施法）。</summary>
        public bool Matches(int vk, bool ctrl, bool alt, bool shift, bool allowExtraShift)
        {
            return vk == Vk && ctrl == Ctrl && alt == Alt && (shift == Shift || (allowExtraShift && shift));
        }
    }
}

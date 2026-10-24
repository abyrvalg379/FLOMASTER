using System;
using System.Windows.Input;

namespace FLOMASTER.Services
{
    public readonly record struct HotkeySpec(uint Modifiers, uint Vk, string Display);

    /// <summary>
    /// Сочетание глобального хоткея: строка канонического вида «Ctrl+Alt+F» ↔ пара
    /// (fsModifiers, vk) для RegisterHotKey. Обязателен хотя бы один модификатор —
    /// регистрация голой клавиши перехватывала бы обычный набор текста в любом приложении.
    /// Канонический порядок модификаторов: Ctrl+Alt+Shift+Win; поддержанные клавиши:
    /// A–Z, 0–9, F1–F12 (остальное не осмысленно для лаунчера).
    /// </summary>
    public static class HotkeyParser
    {
        public const string Default = "Ctrl+Alt+F";

        public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModWin = 0x8, ModNoRepeat = 0x4000;

        private static readonly (string Name, uint Flag)[] ModifierOrder =
        {
            ("Ctrl", ModControl), ("Alt", ModAlt), ("Shift", ModShift), ("Win", ModWin)
        };

        public static HotkeySpec DefaultSpec => Parse(Default)!.Value;

        /// <summary>«Ctrl+Alt+F», «alt+ctrl+f», «Shift+F12» → спек;
        /// пусто/мусор/только модификаторы/без модификаторов/две клавиши → null.</summary>
        public static HotkeySpec? Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            uint modifiers = 0, vk = 0;
            foreach (var raw in text.Split('+'))
            {
                var part = raw.Trim();
                if (part == "") return null; // пустой сегмент = «+» в начале/конце/подряд — кривой ввод
                var mod = Array.Find(ModifierOrder, m => string.Equals(m.Name, part, StringComparison.OrdinalIgnoreCase));
                if (mod.Name != null) { modifiers |= mod.Flag; continue; }
                if (vk != 0) return null;
                vk = KeyNameToVk(part);
                if (vk == 0) return null;
            }
            if (modifiers == 0 || vk == 0) return null;
            return new HotkeySpec(modifiers, vk, BuildDisplay(modifiers, vk));
        }

        /// <summary>Сочетание из события клавиатуры WPF (e.SystemKey при Alt!): null = нет
        /// записываемой клавиши (нажат только модификатор / неподдержанная клавиша)
        /// или нет ни одного модификатора.</summary>
        public static string FromWpf(Key key, ModifierKeys modifiers)
        {
            if (modifiers == ModifierKeys.None || IsModifierKey(key)) return null;
            var name = key switch
            {
                >= Key.A and <= Key.Z => ((char)('A' + (key - Key.A))).ToString(),
                >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
                >= Key.F1 and <= Key.F12 => "F" + ((int)key - (int)Key.F1 + 1),
                _ => null
            };
            if (name == null) return null;
            uint mods = 0;
            if (modifiers.HasFlag(ModifierKeys.Control)) mods |= ModControl;
            if (modifiers.HasFlag(ModifierKeys.Alt)) mods |= ModAlt;
            if (modifiers.HasFlag(ModifierKeys.Shift)) mods |= ModShift;
            if (modifiers.HasFlag(ModifierKeys.Windows)) mods |= ModWin;
            var vk = KeyNameToVk(name);
            return vk == 0 ? null : BuildDisplay(mods, vk);
        }

        /// <summary>Модификаторные и служебные клавиши — не записываемая часть сочетания.</summary>
        public static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.None;

        private static uint KeyNameToVk(string key)
        {
            if (key.Length == 1)
            {
                var c = char.ToUpperInvariant(key[0]);
                if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') return c;
                return 0;
            }
            if (key.Length >= 2 && (key[0] == 'F' || key[0] == 'f')
                && int.TryParse(key.Substring(1), out var n) && n >= 1 && n <= 12)
                return 0x70u + (uint)(n - 1);
            return 0;
        }

        private static string BuildDisplay(uint modifiers, uint vk)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var (name, flag) in ModifierOrder)
                if ((modifiers & flag) != 0)
                {
                    if (sb.Length > 0) sb.Append('+');
                    sb.Append(name);
                }
            sb.Append('+').Append(VkToName(vk));
            return sb.ToString();
        }

        private static string VkToName(uint vk) =>
            vk >= 0x70 && vk <= 0x7B ? "F" + (vk - 0x70 + 1) : ((char)vk).ToString();
    }
}

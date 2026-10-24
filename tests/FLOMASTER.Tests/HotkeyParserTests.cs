using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Парсер сочетания глобального хоткея: строка ↔ (fsModifiers, vk) для RegisterHotKey.</summary>
    public class HotkeyParserTests
    {
        [Fact]
        public void Default_IsCtrlAltF()
        {
            Assert.Equal("Ctrl+Alt+F", HotkeyParser.Default);
            var spec = HotkeyParser.Parse(HotkeyParser.Default);
            Assert.NotNull(spec);
            Assert.Equal(HotkeyParser.ModControl | HotkeyParser.ModAlt, spec.Value.Modifiers);
            Assert.Equal(0x46u, spec.Value.Vk); // 'F'
        }

        [Theory]
        [InlineData("Ctrl+Alt+F", "Ctrl+Alt+F")]
        [InlineData("ctrl+alt+f", "Ctrl+Alt+F")]          // регистр
        [InlineData(" alt + CTRL + f ", "Ctrl+Alt+F")]    // беспорядок и пробелы
        [InlineData("Alt+Ctrl+Shift+X", "Ctrl+Alt+Shift+X")] // канонический порядок модификаторов
        [InlineData("Shift+F12", "Shift+F12")]
        [InlineData("Ctrl+Shift+F1", "Ctrl+Shift+F1")]
        [InlineData("Alt+Q", "Alt+Q")]
        [InlineData("Ctrl+5", "Ctrl+5")]
        [InlineData("Win+Z", "Win+Z")]
        [InlineData("Ctrl+win+d", "Ctrl+Win+D")]
        public void Parse_Canonicalizes(string input, string expected)
        {
            var spec = HotkeyParser.Parse(input);
            Assert.NotNull(spec);
            Assert.Equal(expected, spec.Value.Display);
        }

        [Theory]
        [InlineData("Ctrl+Alt+F", 0x46u)]
        [InlineData("Shift+F1", 0x70u)]
        [InlineData("Shift+F12", 0x7Bu)]
        [InlineData("Ctrl+0", 0x30u)]
        [InlineData("Ctrl+9", 0x39u)]
        [InlineData("Alt+A", 0x41u)]
        [InlineData("Alt+Z", 0x5Au)]
        public void Parse_VkCodes(string input, uint expectedVk)
        {
            Assert.Equal(expectedVk, HotkeyParser.Parse(input).Value.Vk);
        }

        [Theory]
        [InlineData("")]            // пусто
        [InlineData("   ")]
        [InlineData("Ctrl")]        // только модификатор
        [InlineData("Ctrl+Alt")]    // только модификаторы
        [InlineData("Ctrl++Alt+F")] // пустой сегмент между плюсами — не две клавиши, но и не сочетание
        [InlineData("F")]           // без модификатора: перекрыл бы набор текста
        [InlineData("F12")]
        [InlineData("Ctrl+F+G")]    // две клавиши
        [InlineData("Ctrl+Foo")]    // неизвестная клавиша
        [InlineData("CapsLock+A")]  // вне поддержанного набора
        [InlineData("Ctrl+F13")]    // F13+ не существует на клавиатуре
        [InlineData("Ctrl+Ф")]      // кириллица
        public void Parse_Rejects(string input)
        {
            Assert.Null(HotkeyParser.Parse(input));
        }

        [Fact]
        public void FromWpf_BuildsCanonicalString()
        {
            Assert.Equal("Ctrl+Alt+F",
                HotkeyParser.FromWpf(System.Windows.Input.Key.F,
                    System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt));
            Assert.Equal("Shift+F1",
                HotkeyParser.FromWpf(System.Windows.Input.Key.F1, System.Windows.Input.ModifierKeys.Shift));
            Assert.Equal("Ctrl+5",
                HotkeyParser.FromWpf(System.Windows.Input.Key.D5, System.Windows.Input.ModifierKeys.Control));
            // модификаторы в любом порядке → один канонический вид
            Assert.Equal(HotkeyParser.FromWpf(System.Windows.Input.Key.P,
                    System.Windows.Input.ModifierKeys.Alt | System.Windows.Input.ModifierKeys.Control),
                HotkeyParser.FromWpf(System.Windows.Input.Key.P,
                    System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt));
        }

        [Fact]
        public void FromWpf_RejectsIncomplete()
        {
            var m = System.Windows.Input.ModifierKeys.Control;
            // без модификатора
            Assert.Null(HotkeyParser.FromWpf(System.Windows.Input.Key.F, System.Windows.Input.ModifierKeys.None));
            // нажат только модификатор
            Assert.Null(HotkeyParser.FromWpf(System.Windows.Input.Key.LeftCtrl, m));
            Assert.Null(HotkeyParser.FromWpf(System.Windows.Input.Key.RightAlt, System.Windows.Input.ModifierKeys.Alt));
            Assert.Null(HotkeyParser.FromWpf(System.Windows.Input.Key.LWin, System.Windows.Input.ModifierKeys.Windows));
            // неподдержанная клавиша
            Assert.Null(HotkeyParser.FromWpf(System.Windows.Input.Key.OemMinus, m));
            Assert.Null(HotkeyParser.FromWpf(System.Windows.Input.Key.Space, m));
        }

        [Fact]
        public void Config_DefaultHotkey_IsParsable()
        {
            var config = new FLOMASTER.Models.Config();
            Assert.Equal("Ctrl+Alt+F", config.Hotkey);
            Assert.NotNull(HotkeyParser.Parse(config.Hotkey));
        }
    }
}

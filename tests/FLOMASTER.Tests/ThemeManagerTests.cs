#nullable enable
using System;
using System.IO;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Кастомный слот темы (custom_theme.json): частичный мерж над базой, тихий игнор битого файла.</summary>
    public class ThemeManagerTests : IDisposable
    {
        private readonly string _dir;
        private readonly string _file;

        public ThemeManagerTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "flm_theme_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _file = Path.Combine(_dir, "custom_theme.json");
        }

        public void Dispose()
        {
            ThemeManager.LoadCustomTheme(Path.Combine(_dir, "absent.json")); // сброс слота до дефолтной семёрки
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void LoadCustomTheme_MissingFile_NoSlot()
        {
            ThemeManager.LoadCustomTheme(_file);
            Assert.DoesNotContain(ThemeManager.CustomThemeKey, ThemeManager.ThemeOrder);
        }

        [Fact]
        public void LoadCustomTheme_PartialJson_MergesBaseAndRegisters()
        {
            File.WriteAllText(_file, "{\"basedOn\":\"maya\",\"accent\":\"#123456\"}");

            ThemeManager.LoadCustomTheme(_file);

            Assert.Contains(ThemeManager.CustomThemeKey, ThemeManager.ThemeOrder);
            var t = ThemeManager.Themes[ThemeManager.CustomThemeKey];
            Assert.Equal("#123456", t.Accent);
            Assert.Equal(ThemeManager.Themes["maya"].Bg, t.Bg); // незаданное поле — из базы
            Assert.Equal("Custom", t.Name); // имя не задано — дефолт слота
        }

        [Fact]
        public void LoadCustomTheme_UnknownBasedOn_FallsBackToBlender()
        {
            File.WriteAllText(_file, "{\"basedOn\":\"nonexistent\",\"bg\":\"#010101\"}");

            ThemeManager.LoadCustomTheme(_file);

            var t = ThemeManager.Themes[ThemeManager.CustomThemeKey];
            Assert.Equal("#010101", t.Bg);
            Assert.Equal(ThemeManager.Themes["blender"].Accent, t.Accent);
        }

        [Fact]
        public void LoadCustomTheme_BrokenJson_NoSlotQuietly()
        {
            File.WriteAllText(_file, "{ not json at all");

            ThemeManager.LoadCustomTheme(_file);

            Assert.DoesNotContain(ThemeManager.CustomThemeKey, ThemeManager.ThemeOrder);
        }

        [Fact]
        public void LoadCustomTheme_Reload_ResetsSlot()
        {
            File.WriteAllText(_file, "{\"accent\":\"#123456\"}");
            ThemeManager.LoadCustomTheme(_file);
            Assert.Contains(ThemeManager.CustomThemeKey, ThemeManager.ThemeOrder);

            File.Delete(_file);
            ThemeManager.LoadCustomTheme(_file); // идемпотентно: повторный вызов перечитывает

            Assert.DoesNotContain(ThemeManager.CustomThemeKey, ThemeManager.ThemeOrder);
        }
    }
}

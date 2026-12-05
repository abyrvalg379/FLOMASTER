using System;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Хелперы дашборда: мета размер/дата, хвост версии _vNNN, режимы адаптивной раскладки.</summary>
    public class OverlayHelpersTests
    {
        [Theory]
        [InlineData(512, "512 B")]
        [InlineData(2048, "2 KB")]
        [InlineData(12 * 1024 * 1024 + 512 * 1024, "12.5 MB")]
        [InlineData(3L * 1024 * 1024 * 1024, "3.0 GB")]
        public void FormatSize_UsesBToGb_WithOneDecimalForMbPlus(long bytes, string expected)
        {
            Assert.Equal(expected, UiHelper.FormatSize(bytes));
        }

        [Fact]
        public void FileDateLabel_CurrentYearShort_OlderWithYear()
        {
            var now = DateTime.Now;
            Assert.Equal(now.ToString("dd.MM"), UiHelper.FileDateLabel(now));
            Assert.Equal("15.06.24", UiHelper.FileDateLabel(new DateTime(2024, 6, 15)));
            Assert.Equal("", UiHelper.FileDateLabel(DateTime.MinValue));
        }

        [Theory]
        [InlineData("scene_v003.blend", "scene", "_v003")]
        [InlineData("rig_v12.ma", "rig", "_v12")]
        [InlineData("scene.blend", "scene", "")]
        // версия не перед расширением — не подсвечиваем
        [InlineData("scene_v003draft.blend", "scene_v003draft", "")]
        [InlineData("v003_scene.blend", "v003_scene", "")]
        // регистр не важен
        [InlineData("scene_V003.blend", "scene", "_V003")]
        // путь не участвует в разборе
        [InlineData(@"C:\proj\scene_v003.blend", "scene", "_v003")]
        public void SplitVersionSuffix_SplitsTailBeforeExtension(string file, string head, string version)
        {
            var (baseName, versionSuffix) = UiHelper.SplitVersionSuffix(file);
            Assert.Equal(head, baseName);
            Assert.Equal(version, versionSuffix);
        }

        [Fact]
        public void ComputeLayoutMode_Thresholds()
        {
            // два режима: wide >= 1100 / narrow < 1100 (Medium убран)
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(1920));
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(1100));
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(1099));
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(600));
        }

        [Fact]
        public void ComputeLayoutMode_Hysteresis_NoJitterOnBorder()
        {
            // порог 1100: в полосе ±20 режим держится, за ней — переключается сразу
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(1085, "wide"));     // < 1100, но внутри полосы
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(1075, "wide"));   // за нижней границей
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(1115, "narrow")); // внутри полосы — держим
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(1125, "narrow"));   // за верхней границей
        }

        [Fact]
        public void ComputeLayoutMode_SwitchesImmediately_FarFromBorder()
        {
            // резкий драг/максимизация — цель сразу по порогу, без застревания
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(465, "wide"));
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(2560, "narrow"));
        }

        [Fact]
        public void ShouldWrapRunningChips_Threshold()
        {
            // соседняя раскладка: поле >= 160 остаётся рядом с чипами
            Assert.False(UiHelper.ShouldWrapRunningChips(800, 200));  // поле 592
            Assert.False(UiHelper.ShouldWrapRunningChips(368, 200));  // поле 160 — ровно в пороге
            Assert.True(UiHelper.ShouldWrapRunningChips(367, 200));   // поле 159 — перенос
            Assert.True(UiHelper.ShouldWrapRunningChips(418, 400));   // чипы съели всё
            Assert.False(UiHelper.ShouldWrapRunningChips(0, 200));    // до первого layout — не переносим
            // Wide: поле фиксировано MinWidth=420 — перенос раньше, чтобы не наезжало на чипы
            Assert.False(UiHelper.ShouldWrapRunningChips(1028, 580, minField: 420)); // поле 440 ≥ 420
            Assert.True(UiHelper.ShouldWrapRunningChips(1028, 620, minField: 420));  // поле 400 < 420
        }
    }
}

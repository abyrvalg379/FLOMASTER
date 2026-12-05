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
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(1920));
            Assert.Equal("medium", UiHelper.ComputeLayoutMode(1000));
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(600));
        }

        [Fact]
        public void ComputeLayoutMode_Hysteresis_NoJitterOnBorder()
        {
            // вблизи порога wide/medium (1250) режим держится, пока не ушли за ±20
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(1235, "wide"));   // < 1250, но внутри полосы
            Assert.Equal("medium", UiHelper.ComputeLayoutMode(1225, "wide")); // уже за нижней границей
            Assert.Equal("medium", UiHelper.ComputeLayoutMode(1265, "medium")); // ещё не дотянули до верхней
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(1275, "medium"));   // за верхней границей

            // порог medium/narrow (820)
            Assert.Equal("medium", UiHelper.ComputeLayoutMode(810, "medium"));
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(795, "medium"));
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(835, "narrow"));  // внутри полосы
            Assert.Equal("medium", UiHelper.ComputeLayoutMode(845, "narrow"));   // за верхней границей
        }

        [Fact]
        public void ComputeLayoutMode_SkipsMiddleMode_OnHugeResize()
        {
            // maximize/свёртка перескакивают промежуточный режим за один вызов (блокер live-возврата)
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(2560, "narrow"));
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(480, "wide"));
            Assert.Equal("wide", UiHelper.ComputeLayoutMode(2560, "medium"));
            Assert.Equal("narrow", UiHelper.ComputeLayoutMode(465, "medium"));
        }
    }
}

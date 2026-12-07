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

        [Fact]
        public void ShouldWrapRunningChips_Hysteresis_HoldsState()
        {
            // свёрнутое состояние держится до уверенного запаса (+24) — порог не «флопает»
            // при тяге края и правая колонка (чипы) не дёргается туда-сюда
            Assert.True(UiHelper.ShouldWrapRunningChips(391, 200, currentlyWrapped: true));   // поле 183 < 184
            Assert.False(UiHelper.ShouldWrapRunningChips(392, 200, currentlyWrapped: true));  // поле 184 = 160+24
            Assert.False(UiHelper.ShouldWrapRunningChips(368, 200, currentlyWrapped: false)); // 160 — не сворачиваемся
            Assert.True(UiHelper.ShouldWrapRunningChips(367, 200, currentlyWrapped: false));  // 159 — сворачиваемся
        }

        [Fact]
        public void ComputeCompactBounds_EdgeDerived()
        {
            var wa = new System.Windows.Rect(0, 0, 1920, 1040);
            // дефолт: полоса 420 у правого края, высота = рабочая область
            var r = UiHelper.ComputeCompactBounds(wa);
            Assert.Equal(1500, r.Left);   // 1920 − 420
            Assert.Equal(0, r.Top);
            Assert.Equal(420, r.Width);
            Assert.Equal(1040, r.Height);
            // отступы: окно отъезжает от края, высота поджимается
            var m = UiHelper.ComputeCompactBounds(wa, marginVertical: 8, marginRight: 16, width: 500);
            Assert.Equal(1404, m.Left);   // 1920 − 16 − 500
            Assert.Equal(8, m.Top);
            Assert.Equal(500, m.Width);
            Assert.Equal(1024, m.Height); // 1040 − 2·8
            // монитор левее primary (отрицательные X); мусорная ширина → дефолт 420
            var l = UiHelper.ComputeCompactBounds(new System.Windows.Rect(-1920, 0, 1920, 1040), width: 0);
            Assert.Equal(-420, l.Left);
            Assert.Equal(420, l.Width);
        }

        [Fact]
        public void IsCompactBoundsValid_FitAndOverflow()
        {
            var wa = new System.Windows.Rect(0, 0, 2560, 1392);
            var areas = new[] { wa };
            Assert.True(UiHelper.IsCompactBoundsValid(new System.Windows.Rect(2140, 0, 420, 1392), areas));
            // фул-скрин rect (баг: затирал конфиг) — невалиден: шире и выше work area
            Assert.False(UiHelper.IsCompactBoundsValid(new System.Windows.Rect(2140, 0, 2574, 1454), areas));
            Assert.False(UiHelper.IsCompactBoundsValid(new System.Windows.Rect(2140, 0, 420, 1500), areas));
            Assert.False(UiHelper.IsCompactBoundsValid(new System.Windows.Rect(3000, 0, 420, 800), areas)); // за экраном
            Assert.False(UiHelper.IsCompactBoundsValid(new System.Windows.Rect(2140, 0, 0, 800), areas));   // нулевая ширина
            // валидность спасает ЛЮБОЙ монитор, на котором rect помещается целиком
            var two = new[] { wa, new System.Windows.Rect(2560, 0, 2560, 1392) };
            Assert.True(UiHelper.IsCompactBoundsValid(new System.Windows.Rect(4700, 0, 420, 1392), two));
        }

        [Fact]
        public void ResolveCompactBounds_SavedOrEdgeDefault()
        {
            var wa = new System.Windows.Rect(0, 0, 2560, 1392);
            var areas = new[] { wa };
            // expand сохранил — collapse восстановил: валидный saved возвращается как есть
            var saved = new System.Windows.Rect(2140, 0, 420, 1392);
            Assert.Equal(saved, UiHelper.ResolveCompactBounds(saved, areas, wa));
            // мусорный (фул-скрин) или отсутствующий — дефолтная полоса у правого края
            var fromJunk = UiHelper.ResolveCompactBounds(new System.Windows.Rect(2140, 0, 2574, 1454), areas, wa);
            Assert.Equal(2140, fromJunk.Left);
            Assert.Equal(420, fromJunk.Width);
            Assert.Equal(UiHelper.ComputeCompactBounds(wa), UiHelper.ResolveCompactBounds(null, areas, wa));
        }

        [Fact]
        public void VersionGroupKey_And_Number()
        {
            // стем без _vNNN + расширение, регистр не важен; одиночный файл без _vNNN — без группы
            Assert.Equal("name.blend", UiHelper.VersionGroupKey("name_v012.blend"));
            Assert.Equal("name.blend", UiHelper.VersionGroupKey("NAME_V001.BLEND"));
            Assert.Equal("shot.ma", UiHelper.VersionGroupKey("shot_v003.ma"));
            Assert.Null(UiHelper.VersionGroupKey("readme.txt"));
            Assert.Equal(12, UiHelper.VersionNumber("name_v012.blend"));
            Assert.Equal(1, UiHelper.VersionNumber("name_v001.blend"));
            Assert.Equal(0, UiHelper.VersionNumber("readme.txt"));
        }

        [Fact]
        public void VersionGroupKey_MidNameSegment_OwnerConvention()
        {
            // конвенция владельца: версия в середине имени, юзер-суффикс после
            Assert.Equal("ovfx_w03_roto_mkovalev.nk", UiHelper.VersionGroupKey("ovfx_w03_roto_v008_mkovalev.nk"));
            Assert.Equal(8, UiHelper.VersionNumber("ovfx_w03_roto_v008_mkovalev.nk"));
            // юзеры одного шота — отдельные группы (стем несёт юзер-суффикс)
            Assert.NotEqual(
                UiHelper.VersionGroupKey("ovfx_w03_roto_v008_mkovalev.nk"),
                UiHelper.VersionGroupKey("ovfx_w03_roto_v002_akrasnovitskii.nk"));
            // а версии одного юзера — одна группа
            Assert.Equal(
                UiHelper.VersionGroupKey("ovfx_w03_roto_v008_mkovalev.nk"),
                UiHelper.VersionGroupKey("ovfx_w03_roto_v007_mkovalev.nk"));
        }

        [Fact]
        public void VersionGroupKey_BorderCases_NotVersions()
        {
            // хвостовые буквы после цифр и v в начале имени — не версии (как и раньше)
            Assert.Null(UiHelper.VersionGroupKey("shot_v003draft.ma"));
            Assert.Null(UiHelper.VersionGroupKey("v003_scene.ma"));
            Assert.Equal(0, UiHelper.VersionNumber("shot_v003draft.ma"));
        }

        [Fact]
        public void SplitVersionRuns_TailAndMidName()
        {
            // хвостовой кейс — как раньше: head + акцентный _vNNN + расширение
            var tail = UiHelper.SplitVersionRuns("name_v012.blend");
            Assert.Equal(("name", "_v012", ".blend"), tail!.Value);
            // конвенция владельца: сегмент в середине, остаток с юзер-суффиксом — третий Run
            var mid = UiHelper.SplitVersionRuns("ovfx_w03_roto_v008_mkovalev.nk");
            Assert.Equal(("ovfx_w03_roto", "_v008", "_mkovalev.nk"), mid!.Value);
            Assert.Null(UiHelper.SplitVersionRuns("readme.txt"));
        }

        [Fact]
        public void FindDeepestProjectRoot_NestingCaseSlashes()
        {
            var roots = new[] { @"D:\shows\alpha", @"D:\shows\alpha\shots", @"E:\other" };
            // вложенный корень побеждает (глубже = приоритет)
            Assert.Equal(@"D:\shows\alpha\shots",
                UiHelper.FindDeepestProjectRoot(@"D:\shows\alpha\shots\s010\f.ma", roots));
            // файл в родителе, не в вложенном — родитель
            Assert.Equal(@"D:\shows\alpha",
                UiHelper.FindDeepestProjectRoot(@"D:\shows\alpha\ref\x.png", roots));
            // регистр и прямые слэши
            Assert.Equal(@"D:\shows\alpha",
                UiHelper.FindDeepestProjectRoot("d:/shows/ALPHA/file.blend", new[] { @"D:\shows\alpha" }));
            // вне всех корней / пустой корень
            Assert.Null(UiHelper.FindDeepestProjectRoot(@"D:\temp\x.ma", roots));
            Assert.Null(UiHelper.FindDeepestProjectRoot(@"D:\shows\alpha\x.ma", new[] { "" }));
        }

        [Fact]
        public void EaseGlide_EndpointsClamped_UniformSpeed()
        {
            Assert.Equal(0, UiHelper.EaseGlide(0), 6);
            Assert.Equal(1, UiHelper.EaseGlide(1), 6);
            Assert.Equal(0, UiHelper.EaseGlide(-1), 6); // вне диапазона клампится
            Assert.Equal(1, UiHelper.EaseGlide(2), 6);
            Assert.Equal(0.5, UiHelper.EaseGlide(0.5), 6); // середина — ровно в полпути
            // равномерность: за первую четверть пройдено ~0.22 (±20% от линейного 0.25),
            // зеркальная симметрия второй половины
            double q = UiHelper.EaseGlide(0.25);
            Assert.InRange(q, 0.18, 0.25);
            Assert.Equal(1 - q, UiHelper.EaseGlide(0.75), 6);
        }

        [Fact]
        public void LerpRect_EndpointsExact_MidpointLinear()
        {
            var a = new System.Windows.Rect(2140, 0, 420, 1392); // компакт у правого края
            var b = new System.Windows.Rect(0, 0, 2560, 1392);   // дашборд — рабочая область
            Assert.Equal(a, UiHelper.LerpRect(a, b, 0));
            Assert.Equal(b, UiHelper.LerpRect(a, b, 1));
            Assert.Equal(a, UiHelper.LerpRect(a, b, -1)); // кламп к краям
            Assert.Equal(b, UiHelper.LerpRect(a, b, 2));
            var m = UiHelper.LerpRect(a, b, 0.5);
            Assert.Equal(1070, m.X, 3);
            Assert.Equal(1490, m.Width, 3);
            Assert.Equal(0, m.Y, 3);
            Assert.Equal(1392, m.Height, 3);
        }
    }
}

#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using FLOMASTER.Models;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Nuke — нативная интеграция OCIO вместо env-лока (scope B).</summary>
    public class NukeOcioTests : IDisposable
    {
        private readonly string _dir;

        public NukeOcioTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "flm_nuke_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        private string ScriptPath => Path.Combine(_dir, "init.py");
        private string ScriptCopyPath => Path.Combine(_dir, NukeOcioService.ScriptCopyName);

        // ---- Детект Nuke-пресета по имени exe ----

        [Theory]
        [InlineData(@"C:\Program Files\Nuke17.1v2\Nuke17.1.exe", true)]
        [InlineData(@"C:\Program Files\Nuke17.1v2\NukeX17.1.exe", true)]
        [InlineData("nuke.exe", true)]
        [InlineData("NukeStudio.exe", true)]
        [InlineData("NUKEASSIST15.0.EXE", true)]
        [InlineData(@"C:\apps\blender.exe", false)]
        [InlineData(@"C:\Program Files\Maya2025\maya.exe", false)]
        [InlineData(@"C:\tools\nukescanner.exe", true)] // nuke*.exe — детект по префиксу (семейство)
        public void IsNukeExe_DetectsByExeName(string exePath, bool expected)
        {
            Assert.Equal(expected, NukeOcioService.IsNukeExe(exePath));
        }

        [Fact]
        public void IsNukeExe_NullOrEmpty_False()
        {
            Assert.False(NukeOcioService.IsNukeExe(null));
            Assert.False(NukeOcioService.IsNukeExe(""));
        }

        // ---- Генератор скрипта ----

        [Fact]
        public void GenerateInitScript_GuardsAndRootKnobs()
        {
            var script = NukeOcioService.GenerateInitScript(@"C:\ocio\config.ocio");

            Assert.Contains("os.path.exists", script); // guard: стёртый конфиг = no-op
            Assert.Contains("customOCIOConfigPath", script);
            Assert.Contains("colorManagement", script);
            Assert.Contains("OCIO_config", script);
            Assert.Contains("addOnCreate", script); // живёт и для новых скриптов
            Assert.Contains("except", script); // старый Nuke без knobs не валит старт
        }

        [Fact]
        public void GenerateInitScript_EscapesPath()
        {
            // бэкслэши нормализуются в прямые (Nuke/Tcl подъедают обратные — грабля 07.12),
            // кавычки и unicode уходят в экранирование python-литерала
            var script = NukeOcioService.GenerateInitScript("C:\\my \"pipe\"\\конфиг\\config.ocio");

            Assert.Contains("C:/my ", script);        // слэши прямые
            Assert.DoesNotContain("C:\\my", script);  // сырых бэкслэшей в литерале нет
            Assert.Contains("\\\"", script);          // " → \"
            Assert.Contains("\\u043a", script);       // к → \u043a
        }

        [Fact]
        public void GenerateInitScript_Idempotent()
        {
            var a = NukeOcioService.GenerateInitScript(@"C:\ocio\config.ocio");
            var b = NukeOcioService.GenerateInitScript(@"C:\ocio\config.ocio");
            Assert.Equal(a, b);
        }

        [Fact]
        public void GenerateInitScript_WritesConfigNameComment()
        {
            // в Nuke виден только путь (config.ocio — безымянный канон) — имя конфига комментарием
            var script = NukeOcioService.GenerateInitScript(@"C:\ocio\config.ocio", "ACES 1.2");
            Assert.Contains("# config: ACES 1.2", script);
        }

        // ---- Инжект в env запуска (построитель) ----

        [Fact]
        public void Inject_SetsNukePath_WithoutEnvOcio()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };
            var configPath = Path.Combine(_dir, "config.ocio");
            File.WriteAllText(configPath, "ocio_profile_version: 1");

            NukeOcioService.Inject(psi, configPath, _dir);

            Assert.False(psi.EnvironmentVariables.ContainsKey("OCIO")); // env-лока больше нет
            var dir = Assert.IsType<string>(psi.EnvironmentVariables["NUKE_PATH"]);
            Assert.Equal(_dir, Path.GetDirectoryName(dir));
            Assert.True(File.Exists(Path.Combine(dir, "init.py")));
            Assert.True(File.Exists(Path.Combine(dir, NukeOcioService.ScriptCopyName)));
        }

        [Fact]
        public void Inject_AppendsToExistingNukePath()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };
            psi.EnvironmentVariables["NUKE_PATH"] = @"D:\pipe\nuke";

            NukeOcioService.Inject(psi, @"C:\ocio\config.ocio", _dir);

            Assert.StartsWith(@"D:\pipe\nuke;" + _dir + Path.DirectorySeparatorChar, psi.EnvironmentVariables["NUKE_PATH"]);
        }

        [Fact]
        public void Inject_DoesNotDuplicateDir()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };
            psi.EnvironmentVariables["NUKE_PATH"] = _dir + @";D:\pipe\nuke";

            NukeOcioService.Inject(psi, @"C:\ocio\config.ocio", _dir);

            var first = Assert.IsType<string>(psi.EnvironmentVariables["NUKE_PATH"]);
            NukeOcioService.Inject(psi, @"C:\ocio\config.ocio", _dir);
            Assert.Equal(first, psi.EnvironmentVariables["NUKE_PATH"]);
            Assert.Equal(2, first.Split(';').Length);
            Assert.StartsWith(@"D:\pipe\nuke;" + _dir + Path.DirectorySeparatorChar, first);
        }

        [Fact]
        public void EnsureInitScript_IdempotentWrite()
        {
            var configPath = Path.Combine(_dir, "config.ocio");
            File.WriteAllText(configPath, "x");

            NukeOcioService.EnsureInitScript(configPath, ScriptPath);
            var first = File.ReadAllText(ScriptPath);
            var mtime = File.GetLastWriteTimeUtc(ScriptPath);

            NukeOcioService.EnsureInitScript(configPath, ScriptPath);

            Assert.Equal(first, File.ReadAllText(ScriptPath));
            Assert.Equal(mtime, File.GetLastWriteTimeUtc(ScriptPath)); // повтор не переписывает файл
            Assert.Equal(first, File.ReadAllText(ScriptCopyPath)); // копия — то же содержимое
        }

        // ---- Ветка ApplyOcio (тумблер + No OCIO + не-Nuke) ----

        private static OcioConfig Cfg => new() { Name = "ACES 1.2", Path = @"C:\ocio\config.ocio" };

        [Fact]
        public void ApplyOcio_Nuke_InjectsAndSkipsEnvOcio()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };

            new OcioService().ApplyOcio(psi, Cfg, @"C:\Nuke\Nuke17.1.exe", null, nukeInject: true);

            Assert.False(psi.EnvironmentVariables.ContainsKey("OCIO"));
        }

        [Fact]
        public void ApplyOcio_Nuke_ToggleOff_OldEnvBehavior()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };

            new OcioService().ApplyOcio(psi, Cfg, @"C:\Nuke\Nuke17.1.exe", null, nukeInject: false);

            Assert.Equal(@"C:\ocio\config.ocio", psi.EnvironmentVariables["OCIO"]);
            Assert.False(psi.EnvironmentVariables.ContainsKey("NUKE_PATH"));
        }

        [Fact]
        public void ApplyOcio_Nuke_NoOcio_CleanStart()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };
            psi.EnvironmentVariables["OCIO"] = @"C:\inherited\config.ocio";

            new OcioService().ApplyOcio(psi, new OcioConfig { Name = "No OCIO", IsNoOcio = true },
                @"C:\Nuke\Nuke17.1.exe", null, nukeInject: true);

            Assert.False(psi.EnvironmentVariables.ContainsKey("OCIO")); // унаследованный снят
            Assert.False(psi.EnvironmentVariables.ContainsKey("NUKE_PATH")); // инжект не выполнялся
        }

        [Fact]
        public void ApplyOcio_NonNuke_SetsEnvOcio_AsBefore()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };

            new OcioService().ApplyOcio(psi, Cfg, @"C:\apps\blender.exe", null, nukeInject: true);

            Assert.Equal(@"C:\ocio\config.ocio", psi.EnvironmentVariables["OCIO"]);
        }

        // ---- PrepareNamedConfig: имя конфига видно в поле пути Nuke ----

        [Fact]
        public void PrepareNamedConfig_NamedCopy_AbsolutizesSearchPath()
        {
            var srcDir = Path.Combine(_dir, "src");
            Directory.CreateDirectory(srcDir);
            var src = Path.Combine(srcDir, "config.ocio");
            File.WriteAllText(src, "ocio_profile_version: 2\nsearch_path: luts\nroles:\n  scene_linear: acescg\n");

            var target = NukeOcioService.PrepareNamedConfig(src, "ACES 1.2", _dir);

            Assert.Equal(Path.Combine(_dir, "configs", "ACES 1.2.ocio"), target);
            var text = File.ReadAllText(target);
            Assert.Contains("search_path: " + (srcDir + "/luts").Replace('\\', '/'), text);
        }

        [Fact]
        public void PrepareNamedConfig_KeepsAbsoluteAndEnvEntries()
        {
            var srcDir = Path.Combine(_dir, "src2");
            Directory.CreateDirectory(srcDir);
            var src = Path.Combine(srcDir, "c.ocio");
            File.WriteAllText(src, "search_path: C:/shared/luts;$PIPE/luts;luts\n");

            var target = NukeOcioService.PrepareNamedConfig(src, "ACES 1.2", _dir);
            var text = File.ReadAllText(target);

            Assert.Contains("search_path: C:/shared/luts;$PIPE/luts;", text); // абсолютная и $ — как есть
            Assert.Contains((srcDir + "/luts").Replace('\\', '/'), text);      // относительная → абсолютной
        }

        [Fact]
        public void PrepareNamedConfig_MissingSource_ReturnsOriginal()
        {
            var target = NukeOcioService.PrepareNamedConfig(@"C:\missing\config.ocio", "ACES 1.2", _dir);
            Assert.Equal(@"C:\missing\config.ocio", target); // guard: init.py откатится на чистый старт
        }

        [Fact]
        public void PrepareNamedConfig_Idempotent_SanitizedName()
        {
            var src = Path.Combine(_dir, "c.ocio");
            File.WriteAllText(src, "search_path: luts\n");

            var a = NukeOcioService.PrepareNamedConfig(src, "ACES 2.0: Studio?", _dir);
            var first = File.ReadAllText(a);
            var mtime = File.GetLastWriteTimeUtc(a);
            var b = NukeOcioService.PrepareNamedConfig(src, "ACES 2.0: Studio?", _dir);

            Assert.Equal(a, b);
            Assert.Equal(Path.Combine(_dir, "configs", "ACES 2.0_ Studio_.ocio"), a); // : и ? → _
            Assert.Equal(first, File.ReadAllText(b));
            Assert.Equal(mtime, File.GetLastWriteTimeUtc(b)); // повтор не переписывает файл
        }

        [Fact]
        public void Inject_ConcurrentSameLabelPreservesBothSnapshots()
        {
            var a = Path.Combine(_dir, "a.ocio");
            var b = Path.Combine(_dir, "b.ocio");
            File.WriteAllText(a, "first");
            File.WriteAllText(b, "second");
            var dirs = new string[32];
            System.Threading.Tasks.Parallel.For(0, dirs.Length, i =>
            {
                var psi = new ProcessStartInfo { UseShellExecute = false };
                psi.EnvironmentVariables.Remove("NUKE_PATH");
                NukeOcioService.Inject(psi, i % 2 == 0 ? a : b, _dir, "ACES");
                dirs[i] = Assert.IsType<string>(psi.EnvironmentVariables["NUKE_PATH"]);
            });
            Assert.NotEqual(dirs[0], dirs[1]);
            File.WriteAllText(a, "third");
            var next = new ProcessStartInfo { UseShellExecute = false };
            next.EnvironmentVariables["NUKE_PATH"] = dirs[0];
            NukeOcioService.Inject(next, a, _dir, "ACES");
            Assert.DoesNotContain(dirs[0], next.EnvironmentVariables["NUKE_PATH"]);
            for (int i = 0; i < dirs.Length; i++)
            {
                Assert.Equal(dirs[i % 2], dirs[i]);
                var copy = Path.Combine(dirs[i], "configs", "ACES.ocio");
                Assert.Equal(i % 2 == 0 ? "first" : "second", File.ReadAllText(copy));
                Assert.Equal(NukeOcioService.GenerateInitScript(copy, "ACES"),
                    File.ReadAllText(Path.Combine(dirs[i], "init.py")));
            }
        }

        [Fact]
        public void Inject_PointsInitScriptAtNamedCopy()
        {
            var src = Path.Combine(_dir, "config.ocio");
            File.WriteAllText(src, "search_path: luts\n");
            var psi = new ProcessStartInfo { UseShellExecute = false };

            NukeOcioService.Inject(psi, src, _dir, "ACES 1.2");

            var dir = Assert.IsType<string>(psi.EnvironmentVariables["NUKE_PATH"]);
            var script = File.ReadAllText(Path.Combine(dir, "init.py"));
            var expected = Path.Combine(dir, "configs", "ACES 1.2.ocio").Replace('\\', '/');
            Assert.Contains(expected, script); // путь в скрипте = именованная копия
            Assert.Contains("# config: ACES 1.2", script);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using FLOMASTER.Models;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Герметичные тесты хранилища конфига: temp-папка, битый JSON, аддитивность.</summary>
    public class ConfigManagerTests : IDisposable
    {
        private readonly string _dir;

        public ConfigManagerTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "flm_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        private string ConfigPath => Path.Combine(_dir, "launcher_config.json");

        [Fact]
        public void MissingPrimaryRestoresBackup()
        {
            File.WriteAllText(ConfigPath + ".bak", """{"theme":"maya"}""");
            Assert.Equal("maya", new ConfigManager(_dir).Load().Theme);
            Assert.Contains("maya", File.ReadAllText(ConfigPath));
            Assert.Contains("maya", File.ReadAllText(ConfigPath + ".bak"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LockedSettingsNeverReplaced(bool lockBackup)
        {
            var store = new ConfigManager(_dir);
            File.WriteAllText(ConfigPath + ".bak", """{"theme":"old"}""");
            if (!lockBackup) File.WriteAllText(ConfigPath, """{"theme":"new"}""");
            using (File.Open(lockBackup ? ConfigPath + ".bak" : ConfigPath, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.ThrowsAny<IOException>(() => store.Load());
            Assert.Equal(!lockBackup, File.Exists(ConfigPath));
            Assert.Equal(lockBackup ? "old" : "new", store.Load().Theme);
        }

        [Fact]
        public void NullCollectionsKeepValidSettings()
        {
            File.WriteAllText(ConfigPath, """{"theme":"maya","presets":[null],"recentFiles":null,"recentOpened":null,"profiles":null,"ocioConfigs":null}""");
            var config = new ConfigManager(_dir).Load();
            Assert.Equal("maya", config.Theme);
            Assert.Empty(config.Presets);
            Assert.Empty(config.RecentFiles);
            Assert.Empty(config.Profiles);
        }

        [Fact]
        public void FailedSaveKeepsPreviousBackup()
        {
            var store = new ConfigManager(_dir);
            store.Save(new Config { Theme = "maya" });
            store.Save(new Config { Theme = "blender" });
            using (File.Open(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.None))
                store.Save(new Config { Theme = "houdini" });
            Assert.Contains("maya", File.ReadAllText(ConfigPath + ".bak"));
            Assert.Contains("blender", File.ReadAllText(ConfigPath));
            Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        }

        [Fact]
        public void RotationReplacesExistingBackup()
        {
            var store = new ConfigManager(_dir);
            foreach (var theme in new[] { "maya", "blender", "houdini" })
                store.Save(new Config { Theme = theme });
            Assert.Contains("blender", File.ReadAllText(ConfigPath + ".bak"));
            Assert.Contains("houdini", File.ReadAllText(ConfigPath));
        }

        [Fact]
        public void Load_NoFile_CreatesDefaultAndSaves()
        {
            var store = new ConfigManager(_dir);
            var config = store.Load();

            Assert.NotNull(config);
            Assert.Equal("blender", config.Theme);
            Assert.True(File.Exists(ConfigPath)); // дефолт сразу сохранён
        }

        [Fact]
        public void Load_BrokenJson_BackupsAndReturnsDefault()
        {
            File.WriteAllText(ConfigPath, "{ not valid json at all");

            var store = new ConfigManager(_dir);
            var config = store.Load();

            Assert.Equal("blender", config.Theme);
            var backups = Directory.GetFiles(_dir, "launcher_config.json.backup_*");
            Assert.NotEmpty(backups);
        }

        [Fact]
        public void Load_NullJson_ReturnsDefault()
        {
            File.WriteAllText(ConfigPath, "null");

            var config = new ConfigManager(_dir).Load();
            Assert.NotNull(config);
            Assert.Equal("blender", config.Theme);
        }

        [Fact]
        public void SaveLoad_RoundTripsNewFields()
        {
            var config = new Config
            {
                Theme = "houdini",
                AnimationEnabled = false,
                TopMostEnabled = true,
                CheckUpdates = false,
                ProjectRoots = new() { @"E:\0.Project\Work\Pipeline\STL" },
                RecentFiles = new() { new RecentEntry { Path = @"E:\somewhere\shot_042.blend", LastOpened = new DateTime(2026, 12, 1, 12, 0, 0) } },
                Profiles = new()
                {
                    new Profile { Name = "Show A", PresetName = "Blender 5.2", OcioName = "ACES 1.2", Args = "--factory-startup" }
                },
                Presets = new()
                {
                    new Preset
                    {
                        Name = "Blender 5.2",
                        Exe = @"C:\apps\blender.exe",
                        RoleOverrides = new Dictionary<string, string> { { "scene_linear", "acescg" } }
                    }
                }
            };

            var store = new ConfigManager(_dir);
            store.Save(config);
            var loaded = store.Load();

            Assert.Equal("houdini", loaded.Theme);
            Assert.False(loaded.AnimationEnabled);
            Assert.True(loaded.TopMostEnabled);
            Assert.False(loaded.CheckUpdates);
            Assert.Equal(@"E:\0.Project\Work\Pipeline\STL", loaded.ProjectRoots[0]);
            Assert.Single(loaded.Profiles);
            Assert.Equal("Show A", loaded.Profiles[0].Name);
            Assert.Equal("--factory-startup", loaded.Profiles[0].Args);
            Assert.Single(loaded.Presets);
            Assert.Equal("acescg", loaded.Presets[0].RoleOverrides["scene_linear"]);
            Assert.Equal(@"E:\somewhere\shot_042.blend", loaded.RecentFiles[0].Path);
            Assert.Equal(new DateTime(2026, 12, 1, 12, 0, 0), loaded.RecentFiles[0].LastOpened);
        }

        [Fact]
        public void SaveLoad_OldConfigWithoutNewKeys_LoadsAsEmpty()
        {
            // конфиг времён v2.2: без profiles/projectRoots/checkUpdates — аддитивность
            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"presets\": [],\n  \"recentFiles\": [],\n  \"scanPaths\": []\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.Equal("maya", loaded.Theme);
            Assert.Empty(loaded.Profiles);
            Assert.Empty(loaded.ProjectRoots);
            Assert.True(loaded.CheckUpdates); // initializer-дефолт
        }

        [Fact]
        public void Load_ConfigWithoutProjectRootOcioField_NormalizedToEmptyMap()
        {
            // блокер приёмки B2: конфиг без поля (свежая установка / миграция) давал NRE
            // в GetProjectRootOcio — дашборд падал на старте
            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"presets\": [],\n  \"recentFiles\": [],\n  \"scanPaths\": []\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.NotNull(loaded.ProjectRootOcio);
            Assert.Empty(loaded.ProjectRootOcio);
        }

        [Fact]
        public void Load_ProjectRootOcioExplicitNull_NormalizedToEmptyMap()
        {
            // десериализатор кладёт явный null поверх инициализатора — тот же NRE
            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"projectRootOcio\": null\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.NotNull(loaded.ProjectRootOcio);
            Assert.Empty(loaded.ProjectRootOcio);
        }

        [Fact]
        public void Load_EmptyOcioPath_FixedFromBaseDirectoryAndPersisted()
        {
            // регресс: сидинг без ocio рядом с exe дал Path = null, NormalizePaths его
            // не чинил — «ACES 1.2» вечно запускалась без OCIO (кейс стороннего пользователя)
            var ocioDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ocio");
            var ocioFile = Path.Combine(ocioDir, "config.ocio");
            bool created = !File.Exists(ocioFile);
            Directory.CreateDirectory(ocioDir);
            if (created) File.WriteAllText(ocioFile, "ocio_profile_version: 1\nroles:\n  scene_linear: raw\n");

            try
            {
                File.WriteAllText(ConfigPath,
                    "{\n  \"theme\": \"maya\",\n  \"ocioConfigs\": [ { \"name\": \"ACES 1.2\", \"path\": null } ],\n  \"defaultOcio\": \"ACES 1.2\",\n  \"presets\": [],\n  \"recentFiles\": [],\n  \"scanPaths\": []\n}");

                var loaded = new ConfigManager(_dir).Load();

                Assert.False(string.IsNullOrEmpty(loaded.OcioConfigs[0].Path));

                // починка персистится: в json на диске путь уже не null
                var json = File.ReadAllText(ConfigPath);
                Assert.DoesNotContain("null", json);
            }
            finally
            {
                if (created) try { Directory.Delete(ocioDir, true); } catch { }
            }
        }

        // ---- Канон следует за установкой (кейс второго ПК: сохранённый путь ----
        // ---- законсервировал старую копию конфига навсегда) ----

        private string PlantShippedOcio()
        {
            // ocio\config.ocio рядом с exe тест-раннера = «установка» для FindOcioConfig
            var ocioDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ocio");
            var ocioFile = Path.Combine(ocioDir, "config.ocio");
            Directory.CreateDirectory(ocioDir);
            File.WriteAllText(ocioFile, "ocio_profile_version: 1\nroles:\n  scene_linear: raw\n  default_byte: raw\n");
            return ocioFile;
        }

        [Fact]
        public void Load_CanonEntryFollowsShippedConfig_EvenWhenStoredPathExists()
        {
            // главный регресс: старый путь СУЩЕСТВУЕТ (старая копия) — прежний код его не трогал
            var shipped = PlantShippedOcio();
            var staleDir = Path.Combine(_dir, "old_install", "ocio");
            Directory.CreateDirectory(staleDir);
            var staleFile = Path.Combine(staleDir, "config.ocio");
            File.WriteAllText(staleFile, "ocio_profile_version: 1\nroles:\n  scene_linear: raw\n"); // старье без default_byte

            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"ocioConfigs\": [ { \"name\": \"ACES 1.2\", \"path\": \"" +
                staleFile.Replace("\\", "\\\\").ToLowerInvariant() + "\", \"isCanon\": true } ],\n" +
                "\"defaultOcio\": \"ACES 1.2\",\n  \"presets\": [],\n  \"recentFiles\": [],\n  \"scanPaths\": []\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.True(loaded.OcioConfigs[0].IsCanon);
            Assert.Equal(shipped, loaded.OcioConfigs[0].Path); // перепривязан к установке
            var json = File.ReadAllText(ConfigPath);
            Assert.Contains("ocio\\\\config.ocio", json); // персистится
        }

        [Fact]
        public void Load_LegacyAcesEntryWithoutFlag_MigratesToCanonAndRepoints()
        {
            // конфиг от старой версии FLOMASTER: «ACES 1.2» без isCanon — миграция + перепривязка
            var shipped = PlantShippedOcio();
            var staleFile = Path.Combine(_dir, "somewhere", "config.ocio");
            Directory.CreateDirectory(Path.GetDirectoryName(staleFile)!);
            File.WriteAllText(staleFile, "legacy junk");

            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"ocioConfigs\": [ { \"name\": \"ACES 1.2\", \"path\": \"" +
                staleFile.Replace("\\", "\\\\") + "\" } ],\n" +
                "\"defaultOcio\": \"ACES 1.2\",\n  \"presets\": [],\n  \"recentFiles\": [],\n  \"scanPaths\": []\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.True(loaded.OcioConfigs[0].IsCanon);
            Assert.Equal(shipped, loaded.OcioConfigs[0].Path);
        }

        [Fact]
        public void Load_CustomNamedEntry_PreservesOfflinePath()
        {
            var shipped = PlantShippedOcio();
            var staleFile = Path.Combine(_dir, "gone", "my.ocio"); // не существует

            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"ocioConfigs\": [ { \"name\": \"My Film Config\", \"path\": \"" +
                staleFile.Replace("\\", "\\\\") + "\" } ],\n" +
                "\"defaultOcio\": \"My Film Config\",\n  \"presets\": [],\n  \"recentFiles\": [],\n  \"scanPaths\": []\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.False(loaded.OcioConfigs[0].IsCanon); // не канон и не стал им
            Assert.Equal(staleFile, loaded.OcioConfigs[0].Path);
            new ConfigManager(_dir).Save(loaded);
            Directory.CreateDirectory(Path.GetDirectoryName(staleFile)!);
            File.WriteAllText(staleFile, "ocio_profile_version: 1");
            Assert.Equal(staleFile, new ConfigManager(_dir).Load().OcioConfigs[0].Path);
        }

        // ---- Атомарность записи + роллинг-бэкап (прецедент «конфиг терялся») ----

        [Fact]
        public void Save_RotatesBackup_PreviousGoodCopyKept()
        {
            var store = new ConfigManager(_dir);
            store.Save(new Config { Theme = "houdini" });
            store.Save(new Config { Theme = "maya" });

            Assert.True(File.Exists(ConfigPath + ".bak"));
            Assert.Contains("\"houdini\"", File.ReadAllText(ConfigPath + ".bak")); // .bak = предыдущая копия
            Assert.Contains("\"maya\"", File.ReadAllText(ConfigPath));
        }

        [Fact]
        public void Save_LeavesNoTmpBehind()
        {
            new ConfigManager(_dir).Save(new Config { Theme = "maya" });
            Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        }

        [Fact]
        public void Save_FirstTime_CreatesNoBackup()
        {
            new ConfigManager(_dir).Save(new Config { Theme = "maya" });
            Assert.False(File.Exists(ConfigPath + ".bak")); // предыдущей копии нет — бэкапить нечего
        }

        [Fact]
        public void Load_Corrupted_RecoversFromBackup_WithoutPoisoningIt()
        {
            var store = new ConfigManager(_dir);
            store.Save(new Config { Theme = "houdini" }); // первый сейв: .bak нет
            store.Save(new Config { Theme = "maya" });    // .bak = houdini
            File.WriteAllText(ConfigPath, "{ truncated garbage");

            var recovered = store.Load();

            Assert.Equal("houdini", recovered.Theme); // откат на последнюю хорошую копию
            Assert.Contains("\"houdini\"", File.ReadAllText(ConfigPath + ".bak")); // .bak не отравлен битым файлом
            Assert.DoesNotContain("garbage", File.ReadAllText(ConfigPath)); // живой файл вылечен
        }

        [Fact]
        public void Load_Corrupted_NoBackup_UsesDefaultsAndHealsFile()
        {
            File.WriteAllText(ConfigPath, "{ not valid json at all");

            var config = new ConfigManager(_dir).Load();

            Assert.Equal("blender", config.Theme);
            Assert.DoesNotContain("not valid json", File.ReadAllText(ConfigPath)); // вылечен дефолтом
        }

        [Fact]
        public void Load_ProjectRootEnvMissingOrNull_NormalizedToEmptyMap()
        {
            // та же грабля NRE, что с projectRootOcio: поле может отсутствовать или быть null
            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"projectRootEnv\": null\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.NotNull(loaded.ProjectRootEnv);
            Assert.Empty(loaded.ProjectRootEnv);
        }

        // ---- Legacy-совместимость recentFiles (бомба старых сборок, инцидент 07.12) ----

        [Fact]
        public void Save_RecentFiles_WrittenAsLegacyStrings()
        {
            // старые сборки ≤2.6.x читают List<string>: объекты в recentFiles объявлялись
            // «битым конфигом» и дурability-восстановление затирало проекты (07.12)
            var store = new ConfigManager(_dir);
            var cfg = new Config();
            cfg.RecentFiles.Add(new RecentEntry
                { Path = @"D:\p\a.nk", LastOpened = new DateTime(2026, 12, 5, 7, 29, 36) });
            store.Save(cfg);

            var json = File.ReadAllText(ConfigPath);
            Assert.Contains("\"recentFiles\":[\"D:\\\\p\\\\a.nk\"]", json.Replace(" ", "").Replace("\r", "").Replace("\n", ""));
            Assert.DoesNotContain("lastOpened", json); // объектов в legacy-ключе нет
            Assert.Contains("recentOpened", json);     // метки времени — параллельным ключом
        }

        [Fact]
        public void SaveLoad_RoundTrip_KeepsLastOpened_ViaRecentOpened()
        {
            var store = new ConfigManager(_dir);
            var cfg = new Config();
            var ts = new DateTime(2026, 12, 5, 7, 29, 36);
            cfg.RecentFiles.Add(new RecentEntry { Path = @"D:\p\a.nk", LastOpened = ts });
            cfg.RecentFiles.Add(new RecentEntry { Path = @"D:\p\b.blend" }); // без метки
            store.Save(cfg);

            var loaded = new ConfigManager(_dir).Load();

            Assert.Equal(2, loaded.RecentFiles.Count);
            Assert.Equal(@"D:\p\a.nk", loaded.RecentFiles[0].Path);
            Assert.Equal(ts, loaded.RecentFiles[0].LastOpened); // метка вернулась из recentOpened
            Assert.Equal(DateTime.MinValue, loaded.RecentFiles[1].LastOpened);
        }

        // ---- Зафиксированные роли Blender (self-heal, канон blender52-ocio-defaults) ----

        [Fact]
        public void Load_BlenderPresetWithoutOverrides_GetsRoleDefaults()
        {
            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"presets\": [ { \"name\": \"Blender 5.3\", \"exe\": \"C:\\\\blender\\\\blender.exe\" } ]\n}");

            var loaded = new ConfigManager(_dir).Load();

            var overrides = loaded.Presets[0].RoleOverrides;
            Assert.NotNull(overrides);
            Assert.Equal("acescg", overrides["default_byte"]);
            Assert.Equal("acescg", overrides["texture_paint"]);
            Assert.Equal("acescg", overrides["matte_paint"]);
        }

        [Fact]
        public void Load_PresetWithCustomOverrides_Untouched()
        {
            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"presets\": [ { \"name\": \"Blender 5.3\", \"exe\": \"C:\\\\blender\\\\blender.exe\", \"roleOverrides\": { \"default_byte\": \"raw\" } } ]\n}");

            var loaded = new ConfigManager(_dir).Load();

            var overrides = loaded.Presets[0].RoleOverrides;
            Assert.Single(overrides); // ручная правка юзера главная — self-heal не раздувает
            Assert.Equal("raw", overrides["default_byte"]);
        }

        [Fact]
        public void Load_NonBlenderPreset_OverridesNotForced()
        {
            File.WriteAllText(ConfigPath,
                "{\n  \"theme\": \"maya\",\n  \"presets\": [ { \"name\": \"Maya 2025\", \"exe\": \"C:\\\\maya\\\\maya.exe\" } ]\n}");

            var loaded = new ConfigManager(_dir).Load();

            Assert.Null(loaded.Presets[0].RoleOverrides);
        }

        [Fact]
        public void DashboardColumnWeights_RoundTripCustomValues()
        {
            var config = new Config { DashboardColumnWeights = new() { 1.75, 0.9, 0.6 } };
            new ConfigManager(_dir).Save(config);

            var loaded = new ConfigManager(_dir).Load();

            Assert.Equal(3, loaded.DashboardColumnWeights.Count);
            Assert.Equal(1.75, loaded.DashboardColumnWeights[0]);
            Assert.Equal(0.9, loaded.DashboardColumnWeights[1]);
            Assert.Equal(0.6, loaded.DashboardColumnWeights[2]);
        }

        [Theory]
        [InlineData("{\"theme\":\"blender\",\"dashboardColumnWeights\":[1.0,-2.0,0.0]}")]
        [InlineData("{\"theme\":\"blender\",\"dashboardColumnWeights\":[1.0,2.0]}")]
        [InlineData("{\"theme\":\"blender\",\"dashboardColumnWeights\":null}")]
        public void DashboardColumnWeights_InvalidOrMissing_NormalizedToDefault(string json)
        {
            File.WriteAllText(ConfigPath, json);

            var loaded = new ConfigManager(_dir).Load();

            Assert.Equal(new[] { 1.25, 1.0, 1.0 }, loaded.DashboardColumnWeights);
        }
    }
}

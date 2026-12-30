#nullable enable
using System;
using System.Collections.Generic;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Аргументы сторожа раскладки: список процессов = пресеты лаунчера + классика
    /// Houdini/Maya (юзер 08.12: «расширить на все остальные приложения», НЕ на весь Windows).</summary>
    public class EnLayoutArgsTests
    {
        private sealed class FakeConfigStore : IConfigStore
        {
            public Config Config = new();
            public Config Load() => Config;
            public void Save(Config config) { }
        }

        private sealed class FakeOcioService : IOcioService
        {
            public (List<KeyValuePair<string, string>>, Dictionary<string, string>) Parse(string ocioPath) =>
                (new List<KeyValuePair<string, string>>(), new Dictionary<string, string>());
            public OcioValidationReport Validate(string ocioPath) => new();
            public string? BuildVariant(string basePath, Dictionary<string, string> overrides, string presetName) => null;
            public void ApplyOcio(System.Diagnostics.ProcessStartInfo psi, OcioConfig ocio, string exePath, string? variantPath = null, bool nukeInject = true) { }
            public bool AddOcioConfig(Config config, string name, string path) => true;
            public bool RemoveOcioConfig(Config config, OcioConfig selected) => true;
        }

        private sealed class FakeLaunchService : ILaunchService
        {
            public string? Launch(string exePath, string presetName, OcioConfig ocio, Dictionary<string, string> roleOverrides, string args, string env = "", bool nukeInject = true, string? workingDir = null, FileLaunchContext? context = null) => null;
        }

        private static MainViewModel BuildVm(Action<Config> mutate)
        {
            var store = new FakeConfigStore();
            store.Config.CheckUpdates = false; // без сети
            mutate(store.Config);
            return new MainViewModel(store, new FakeOcioService(), new FakeLaunchService());
        }

        [Fact]
        public void AllApps_MergesLegacyAndPresetProcessNames()
        {
            var vm = BuildVm(c =>
            {
                c.EnLayoutEnabled = true;
                c.NumLockEnabled = true;
                c.EnLayoutAllApps = true;
                c.Presets.Add(new Preset { Name = "Blender 5.3", Exe = @"C:\blender\blender.exe" });
                c.Presets.Add(new Preset { Name = "Substance Painter", Exe = @"C:\Adobe\Adobe Substance 3D Painter.exe" });
            });

            var args = EnLayoutService.BuildGuardArgs(vm);

            Assert.Contains("--numlock", args);
            Assert.DoesNotContain("--nolayout", args);
            // классика Houdini/Maya остаётся («расширить», не «заменить»)
            Assert.Contains("maya", args);
            Assert.Contains("houdini", args);
            Assert.Contains("mplay", args);
            // приложения лаунчера добавлены; имена с пробелами — в кавычках
            Assert.Contains("blender", args);
            Assert.Contains("\"adobe substance 3d painter\"", args);
        }

        [Fact]
        public void AllAppsOff_KeepsGuardDefaultList()
        {
            var vm = BuildVm(c =>
            {
                c.EnLayoutEnabled = true;
                c.NumLockEnabled = false;
                c.EnLayoutAllApps = false;
                c.Presets.Add(new Preset { Name = "Blender 5.3", Exe = @"C:\blender\blender.exe" });
            });

            var args = EnLayoutService.BuildGuardArgs(vm);

            // список процессов не передаётся — сторож остаётся на своём дефолте (Houdini/Maya)
            Assert.DoesNotContain("blender", args);
            Assert.DoesNotContain("maya", args);
            Assert.DoesNotContain("--nolayout", args);
        }

        [Fact]
        public void LayoutOff_OnlyNumLock_PassesNoLayoutFlag()
        {
            var vm = BuildVm(c =>
            {
                c.EnLayoutEnabled = false;
                c.NumLockEnabled = true;
                c.EnLayoutAllApps = true;
                c.Presets.Add(new Preset { Name = "Maya 2025", Exe = @"C:\maya\maya.exe" });
            });

            var args = EnLayoutService.BuildGuardArgs(vm);

            Assert.Contains("--nolayout", args);
            Assert.Contains("--numlock", args);
            Assert.Contains("maya", args); // NumLock тоже живёт на списке приложений
        }
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Shot-контекст: env-блоки корней проектов + токены %PROJECT_ROOT%/%FILE%/%FILE_DIR%.</summary>
    public class ProjectContextTests
    {
        private sealed class FakeConfigStore : IConfigStore
        {
            public Config Config = new();
            public int Saves;
            public Config Load() => Config;
            public void Save(Config config) => Saves++;
        }

        private sealed class FakeOcioService : IOcioService
        {
            public (List<KeyValuePair<string, string>>, Dictionary<string, string>) Parse(string ocioPath) =>
                (new List<KeyValuePair<string, string>>(), new Dictionary<string, string>());
            public OcioValidationReport Validate(string ocioPath) => new();
            public string? BuildVariant(string basePath, Dictionary<string, string> overrides, string presetName) => null;
            public void ApplyOcio(ProcessStartInfo psi, OcioConfig ocio, string exePath, string? variantPath = null, bool nukeInject = true) { }
            public bool AddOcioConfig(Config config, string name, string path) => true;
            public bool RemoveOcioConfig(Config config, OcioConfig selected) => true;
        }

        private sealed class FakeLaunchService : ILaunchService
        {
            public string? Launch(string exePath, string presetName, OcioConfig ocio, Dictionary<string, string> roleOverrides, string args, string env = "", bool nukeInject = true, string? workingDir = null, FileLaunchContext? context = null) => null;
        }

        private static (MainViewModel vm, FakeConfigStore store) Build()
        {
            var store = new FakeConfigStore();
            // непустые пресеты — чтобы ctor не пошёл в реальный автоскан; CheckUpdates=false — без сети
            store.Config.CheckUpdates = false;
            store.Config.Presets.Add(new Preset { Name = "Blender 5.3", Exe = @"C:\blender\blender.exe" });
            store.Config.OcioConfigs.Add(new OcioConfig { Name = "ACES 1.2", Path = @"C:\ocio\config.ocio" });
            store.Config.DefaultOcio = "ACES 1.2";
            store.Config.Theme = "blender";

            var vm = new MainViewModel(store, new FakeOcioService(), new FakeLaunchService());
            return (vm, store);
        }

        // ---- Токены ----

        [Fact]
        public void ExpandProjectTokens_ReplacesRootFileAndDir()
        {
            var t = LaunchService.ExpandProjectTokens(
                "%PROJECT_ROOT%|%FILE%|%FILE_DIR%", @"E:\proj", @"E:\proj\shots\a.blend");
            Assert.Equal(@"E:\proj|E:\proj\shots\a.blend|E:\proj\shots", t);
        }

        [Fact]
        public void ExpandProjectTokens_NoContext_EmptiesTokens()
        {
            var t = LaunchService.ExpandProjectTokens("x=%PROJECT_ROOT%,y=%FILE%,z=%FILE_DIR%", null, null);
            Assert.Equal("x=,y=,z=", t);
        }

        [Fact]
        public void ApplyEnv_ExpandsTokensInValues()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };
            LaunchService.ApplyEnv(psi,
                "PIPE=%PROJECT_ROOT%\\pipe\nCUR=%FILE_DIR%",
                @"E:\shots\w03", @"E:\shots\w03\scene_v001.blend");
            Assert.Equal(@"E:\shots\w03\pipe", psi.EnvironmentVariables["PIPE"]);
            Assert.Equal(@"E:\shots\w03", psi.EnvironmentVariables["CUR"]);
        }

        [Fact]
        public void ApplyEnv_AppendSemanticsStillWorksWithTokens()
        {
            var psi = new ProcessStartInfo { UseShellExecute = false };
            psi.EnvironmentVariables["HFS"] = "base";
            LaunchService.ApplyEnv(psi, "HFS=%PROJECT_ROOT%\\h;&", @"E:\proj", null);
            Assert.Equal(@"E:\proj\h;base", psi.EnvironmentVariables["HFS"]);
        }

        // ---- Env-блоки корней (VM) ----

        [Fact]
        public void GetProjectRootEnv_NullMap_SurvivesInsteadOfNre()
        {
            // та же грабля, что с projectRootOcio: конфиг без поля → null → NRE на старте
            var store = new FakeConfigStore { Config = { ProjectRootEnv = null! } };
            store.Config.CheckUpdates = false;
            store.Config.Presets.Add(new Preset { Name = "Blender 5.3", Exe = @"C:\blender\blender.exe" });
            var vm = new MainViewModel(store, new FakeOcioService(), new FakeLaunchService());

            var value = vm.GetProjectRootEnv(@"E:\testproj"); // не должен бросить NRE

            Assert.Equal("", value);
            Assert.NotNull(store.Config.ProjectRootEnv); // самолечение до пустой мапы
        }

        [Fact]
        public void SetProjectRootEnv_RoundTrip_AndRemoveOnEmpty()
        {
            var (vm, store) = Build();

            vm.SetProjectRootEnv(@"E:\testproj", "HOUDINI_PATH=D:\\pipe\\houdini;&");
            Assert.Contains("HOUDINI_PATH", vm.GetProjectRootEnv(@"E:\testproj"));

            vm.SetProjectRootEnv(@"E:\testproj", "  "); // пусто — снятие контекста
            Assert.Equal("", vm.GetProjectRootEnv(@"E:\testproj"));
            Assert.True(store.Saves >= 2);
        }
    }
}

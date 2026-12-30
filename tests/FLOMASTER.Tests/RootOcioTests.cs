#nullable enable
using System;
using System.Collections.Generic;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>OCIO-оверрайды корней: NRE на конфиге без projectRootOcio
    /// (блокер приёмки B2 — падение дашборда на старте).</summary>
    public class RootOcioTests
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
            public void ApplyOcio(System.Diagnostics.ProcessStartInfo psi, OcioConfig ocio, string exePath, string? variantPath = null, bool nukeInject = true) { }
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

        [Fact]
        public void GetProjectRootOcio_NullMap_SurvivesInsteadOfNre()
        {
            // блокер приёмки B2: конфиг без поля → null → NRE в GetProjectRootOcio
            // (стек: RebuildRootChips → UpdateSectionVisibility → … → .ctor)
            var store = new FakeConfigStore
            {
                Config = { ProjectRootOcio = null! } // десериализатор клал null поверх инициализатора
            };
            store.Config.CheckUpdates = false;
            store.Config.Presets.Add(new Preset { Name = "Blender 5.3", Exe = @"C:\blender\blender.exe" });
            var vm = new MainViewModel(store, new FakeOcioService(), new FakeLaunchService());

            var value = vm.GetProjectRootOcio(@"E:\testproj"); // не должен бросить NRE

            Assert.Null(value);
            Assert.NotNull(store.Config.ProjectRootOcio); // самолечение до пустой мапы
        }

        [Fact]
        public void SetProjectRootOcio_NullMap_HealsAndWrites()
        {
            var (vm, store) = Build();
            store.Config.ProjectRootOcio = null!;

            vm.SetProjectRootOcio(@"E:\testproj", "ACES 1.2");

            Assert.Equal("ACES 1.2", vm.GetProjectRootOcio(@"E:\testproj"));
        }
    }
}

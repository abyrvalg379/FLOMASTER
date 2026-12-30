#nullable enable
using System;
using System.Collections.Generic;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Resume-чип: вариант B (решение владельца) — деградированный
    /// app-only запуск не перезаписывает lastLaunch.</summary>
    public class ResumeTests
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
        public void OpenRecentFile_InvalidExecutableReportsError()
        {
            var (_, store) = Build();
            var ocio = new FakeOcioService();
            var vm = new MainViewModel(store, ocio, new LaunchService(ocio));
            var file = System.IO.Path.GetTempFileName();
            try
            {
                vm.SelectedPreset = new Preset { Name = "Invalid", Exe = file };
                vm.OpenRecentFile(file);
                Assert.StartsWith("Open error:", vm.StatusText);
            }
            finally { System.IO.File.Delete(file); }
        }

        [Fact]
        public void RecordLaunch_AppOnly_DoesNotOverwriteLastLaunch()
        {
            // вариант B (решение владельца): запись обновляет только полноценный
            // запуск с файлом — чип «возврата к работе» переживает пропадание файла
            var (vm, store) = Build();

            vm.RecordLaunch("Blender 5.3", "ACES 1.2", @"E:\proj\shot_010.ma");
            vm.RecordLaunch("Blender 5.3", "ACES 1.2", null); // деградированный app-only
            vm.RecordLaunch("Blender 5.3", "ACES 1.2", "");   // пустой путь — тоже не запись

            Assert.NotNull(store.Config.LastLaunch);
            Assert.Equal(@"E:\proj\shot_010.ma", store.Config.LastLaunch!.FilePath);
        }
    }
}

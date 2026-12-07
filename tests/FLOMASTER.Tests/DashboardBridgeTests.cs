#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using FLOMASTER.Dashboard;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Мост HTML-дашборда: форма JSON контракта и команды через фейковые сервисы (VM реальный).</summary>
    public class DashboardBridgeTests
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
            public readonly List<(string Exe, string Preset)> Calls = new();
            public string? Launch(string exePath, string presetName, OcioConfig ocio, Dictionary<string, string> roleOverrides, string args, string env = "", bool nukeInject = true, string? workingDir = null)
            {
                Calls.Add((exePath, presetName));
                return null;
            }
        }

        private static (MainViewModel vm, FakeConfigStore store, FakeLaunchService launch, DashboardBridge bridge) Build()
        {
            var store = new FakeConfigStore();
            // непустые пресеты — чтобы ctor не пошёл в реальный автоскан; CheckUpdates=false — без сети
            store.Config.CheckUpdates = false;
            store.Config.Presets.Add(new Preset { Name = "Blender 5.3", Exe = @"C:\blender\blender.exe" });
            store.Config.OcioConfigs.Add(new OcioConfig { Name = "ACES 1.2", Path = @"C:\ocio\config.ocio" });
            store.Config.OcioConfigs.Add(new OcioConfig { Name = "ACES 1.3", Path = @"C:\ocio\13.ocio", BuiltIn = true });
            store.Config.DefaultOcio = "ACES 1.2";
            store.Config.Theme = "blender";

            var launch = new FakeLaunchService();
            var vm = new MainViewModel(store, new FakeOcioService(), launch);
            var tracker = new ProcessTracker(() => vm.Presets);
            var bridge = new DashboardBridge(vm, tracker, (_, _) => { });
            return (vm, store, launch, bridge);
        }

        private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

        [Fact]
        public async Task GetState_ReturnsContractShape()
        {
            var (vm, _, _, bridge) = Build();

            var state = Parse(await bridge.getState());

            Assert.True(state.TryGetProperty("apps", out var apps));
            Assert.True(state.TryGetProperty("roots", out var _));
            Assert.True(state.TryGetProperty("recent", out var _));
            Assert.True(state.TryGetProperty("roles", out var _));
            Assert.True(state.TryGetProperty("configs", out var configs));
            Assert.True(state.TryGetProperty("profiles", out var _));
            Assert.True(state.TryGetProperty("running", out var _));
            Assert.True(state.TryGetProperty("settings", out var settings));
            // токены активной темы: начальный рендер дашборда — сразу в палитре приложения
            Assert.True(state.TryGetProperty("tokens", out var tokens));
            Assert.True(tokens.TryGetProperty("--accent", out var _));

            Assert.Equal("Blender 5.3", apps[0].GetProperty("name").GetString());
            // VM инжектит псевдо-конфиг «No OCIO» в начало списка (канон) — итого 3 записи
            Assert.Equal(3, configs.GetArrayLength());
            // settings.version: добавление к контракту — версия сборки тремя компонентами
            Assert.Equal("2.9.0", settings.GetProperty("version").GetString());
            // VM хранит Name темы («Blender»), токены мост нормализует к ключу сам
            Assert.Equal("Blender", settings.GetProperty("theme").GetString());
        }

        [Fact]
        public async Task Launch_SelectsPresetAndConfig_ThenLaunches()
        {
            var (vm, _, launch, bridge) = Build();

            await bridge.launch("Blender 5.3", "ACES 1.3");

            Assert.Equal("Blender 5.3", vm.SelectedPreset?.Name);
            Assert.Equal("ACES 1.3", vm.SelectedOcio?.Name);
            Assert.Single(launch.Calls);
            Assert.Equal("Blender 5.3", launch.Calls[0].Preset);
        }

        [Fact]
        public async Task SetConfig_SwitchesActive()
        {
            var (vm, _, _, bridge) = Build();

            await bridge.setConfig("ACES 1.3");

            Assert.Equal("ACES 1.3", vm.SelectedOcio?.Name);
            var state = Parse(await bridge.getState());
            var configs = state.GetProperty("configs");
            foreach (var c in configs.EnumerateArray())
                Assert.Equal(c.GetProperty("name").GetString() == "ACES 1.3",
                    c.GetProperty("active").GetBoolean());
        }

        [Fact]
        public async Task SaveProfile_AddsProfile_AndPersists()
        {
            var (vm, store, _, bridge) = Build();
            vm.SelectedPreset = vm.Presets[0];

            var msg = Parse(await bridge.saveProfile("MIG · lookdev"));

            Assert.Contains("saved", msg.GetProperty("message").GetString());
            Assert.Contains(vm.Profiles, p => p.Name == "MIG · lookdev");
            Assert.True(store.Saves > 0);
        }

        [Fact]
        public void ThemeTokens_MapsThemeColorsToCssVars()
        {
            var node = JsonSerializer.SerializeToElement(DashboardBridge.ThemeTokens("maya"));

            Assert.Equal("#1B232C", node.GetProperty("--bg").GetString());
            Assert.Equal("#3FD9E8", node.GetProperty("--accent").GetString());
            Assert.Equal("#EAF1F6", node.GetProperty("--text").GetString());
            // panel-2 — производная от Panel (в ThemeColors его нет)
            Assert.Contains("#2A3642", node.GetProperty("--panel-2").GetString());
        }
    }
}

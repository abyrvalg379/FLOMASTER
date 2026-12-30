using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests;

public sealed class LaunchAndSyncTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("flm_stage2_").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class Store : IConfigStore
    {
        public Config Data { get; } = new()
        {
            CheckUpdates = false,
            Presets = new() { new Preset { Name = "NukeX", Args = "--nukex", Exe = @"C:\missing.exe" } }
        };
        public Config Load() => Data;
        public void Save(Config config) { }
    }

    private static MainViewModel Build(Store store, Action<ProcessStartInfo> start = null)
    {
        var ocio = new OcioService();
        return new MainViewModel(store, ocio, new LaunchService(ocio, start));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{file}")]
    [InlineData("\"{file}\"")]
    [InlineData("%FILE%")]
    [InlineData("\"%FILE%\"")]
    public void FileArgumentOccursExactlyOnce(string template)
    {
        var file = Path.Combine(_dir, "A & B", "shot 01.nk");
        var context = FileLaunchContext.Resolve(new Config(), file);
        var args = context.Arguments(new Preset { Args = "--nukex" }, template);
        Assert.Equal($"--nukex \"{file}\"", args);
    }

    [Fact]
    public void ProjectAndRecentAndOpenWithProduceSameLaunch()
    {
        var store = new Store();
        var c = store.Data;
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "A & B")).FullName;
        var file = Path.Combine(folder, "shot 01.nk");
        File.WriteAllText(file, "");
        var exe = Path.Combine(_dir, "Nuke17.exe");
        File.WriteAllText(exe, "");
        c.Presets[0].Exe = exe;
        c.ProjectRootOcio[_dir] = "Film";
        c.OcioConfigs.Add(new OcioConfig { Name = "Film", Path = file });
        c.ProjectRootEnv[folder] = "OCIO=wrong\nSHOT=%PROJECT_ROOT%\nSOURCE=%FILE%";
        c.NukeOcioInject = false;
        var calls = new List<ProcessStartInfo>();
        var vm = Build(store, psi =>
        {
            calls.Add(psi);
            throw new IOException("capture only"); // Не обновляем системный Jump List.
        });
        vm.OpenProjectFile(file);
        vm.OpenProjectFileWith(vm.SelectedPreset, file);
        vm.OpenRecentFile(file);
        Assert.Equal(3, calls.Count);
        Assert.All(calls, psi =>
        {
            Assert.Equal($"--nukex \"{file}\"", psi.Arguments);
            Assert.Equal(folder, psi.WorkingDirectory);
            Assert.Equal(file, psi.Environment["OCIO"]);
            Assert.Equal(folder, psi.Environment["SHOT"]);
            Assert.Equal(file, psi.Environment["SOURCE"]);
        });
        Assert.Null(c.LastLaunch);
    }

    [Fact]
    public void ProfileCanAppendToProjectEnvButNoOcioWins()
    {
        var store = new Store();
        store.Data.ProjectRootEnv[_dir] = "PIPE=root\nOCIO=bad";
        var file = Path.Combine(_dir, "test.nk");
        File.WriteAllText(file, "");
        var preset = store.Data.Presets[0];
        preset.Exe = file;
        var context = FileLaunchContext.Resolve(store.Data, file);
        ProcessStartInfo seen = null;
        var error = context.Launch(new LaunchService(new OcioService(), p => seen = p), preset,
            new OcioConfig { IsNoOcio = true }, true,
            new Profile { Args = "--scene {file}", Env = "PIPE=&;profile\nOCIO=bad2" });
        Assert.Null(error);
        Assert.Equal("root;profile", seen.Environment["PIPE"]);
        Assert.False(seen.Environment.ContainsKey("OCIO"));
        Assert.Equal($"--nukex --scene \"{file}\"", seen.Arguments);
    }

    [Fact]
    public void EnvExpansionDoesNotReinterpretInsertedValues()
    {
        var psi = new ProcessStartInfo { UseShellExecute = false };
        psi.Environment["PIPE"] = @"C:\%FILE%";
        LaunchService.ApplyEnv(psi, "PIPE=%PROJECT_ROOT%;&", @"D:\A&B", "scene");
        Assert.Equal(@"D:\A&B;C:\%FILE%", psi.Environment["PIPE"]);
    }

    [Fact]
    public void FailedBoostReportsErrorOnToggle()
    {
        var vm = Build(new Store());
        vm.PowerBoostEnabled = false;
        using var service = new PowerBoostService(vm, () => Guid.NewGuid(), _ => false, () => true);
        vm.PowerBoostEnabled = true;
        Assert.Contains("could not activate", vm.StatusText);
        Assert.Empty(vm.PowerPrevScheme);
    }

    [Fact]
    public void DisabledBoostDoesNotPollAndDisposeDetaches()
    {
        var vm = Build(new Store());
        vm.PowerBoostEnabled = false;
        int polls = 0;
        var boost = new PowerBoostService(vm, () => null, _ => false, () => { polls++; return true; });
        boost.Dispose();
        vm.PowerBoostEnabled = true;
        Assert.Equal(0, polls);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BoostFailureExitAndManualChanges(bool success, bool manual)
    {
        var vm = Build(new Store());
        vm.PowerBoostEnabled = true;
        var before = Guid.NewGuid();
        var current = before;
        var other = Guid.NewGuid();
        var service = new PowerBoostService(vm, () => current, id =>
        {
            if (success) current = id;
            return success;
        }, () => true);
        Assert.Equal(success ? before.ToString() : "", vm.PowerPrevScheme);
        if (success) Assert.NotEqual(before, current);
        if (manual) current = other;
        service.Dispose();
        Assert.Equal(manual ? other : before, current);
        Assert.Empty(vm.PowerPrevScheme);
    }

    [Fact]
    public void FailedRestoreRetainsRecoveryMarkerForNextStartup()
    {
        var vm = Build(new Store());
        vm.PowerBoostEnabled = true;
        var before = Guid.NewGuid();
        var current = before;
        using (new PowerBoostService(vm, () => current, id =>
        {
            if (id == before) return false;
            current = id;
            return true;
        }, () => true)) { }
        Assert.Equal(before.ToString(), vm.PowerPrevScheme);
        using var next = new PowerBoostService(vm, () => current, id => { current = id; return true; }, () => false);
        Assert.Empty(vm.PowerPrevScheme);
        Assert.Equal(before, current);
    }

    [Fact]
    public void ConcurrentSyncWritesStayComplete()
    {
        var payloads = Enumerable.Range(0, 40).Select(i =>
            SyncService.BuildPayload(new SettingsExport { Theme = "test" + i })).ToArray();
        Parallel.ForEach(payloads, payload => SyncService.Push(_dir, payload));
        Assert.Contains(File.ReadAllText(Path.Combine(_dir, SyncService.OwnFileName())), payloads);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void UnmarkedAndInvalidProfilesAreNotOffered()
    {
        Assert.Null(SyncService.Parse("{}"));
        Assert.Null(SyncService.Parse("""{"app":"FLOMASTER","profiles":[null]}"""));
        Assert.NotNull(SyncService.Parse("""{"App":"FLOMASTER","Profiles":[]}"""));
    }

    [Fact]
    public async Task InitialExportUsesLoadedSettings()
    {
        var store = new Store();
        store.Data.SyncFolder = _dir;
        store.Data.TopMostEnabled = true;
        store.Data.AnimationEnabled = false;
        var vm = Build(store);
        var target = Path.Combine(_dir, SyncService.OwnFileName());
        for (int i = 0; i < 100 && !File.Exists(target); i++) await Task.Delay(20);
        var snapshot = SyncService.Parse(File.ReadAllText(target));
        Assert.Equal(vm.SelectedTheme, snapshot.Theme);
        Assert.True(snapshot.TopMostEnabled);
        Assert.False(snapshot.AnimationEnabled);
        await vm.CheckSyncAsync();
    }

    [Fact]
    public void ExportTimestampAloneDoesNotTriggerSync()
    {
        var export = new SettingsExport { ExportedAt = "first" };
        SyncService.Push(_dir, SyncService.BuildPayload(export));
        export.ExportedAt = "next";
        SyncService.Push(_dir, SyncService.BuildPayload(export));
        Assert.Equal("first", SyncService.Parse(File.ReadAllText(Path.Combine(_dir, SyncService.OwnFileName()))).ExportedAt);
    }

    [Fact]
    public void CandidateChangedAfterScanMustBeReviewedAgain()
    {
        var file = Path.Combine(_dir, "other.flomaster");
        File.WriteAllText(file, SyncService.BuildPayload(new SettingsExport()));
        var candidate = Assert.Single(SyncService.Scan(_dir, SyncService.OwnFileName(), new()));
        File.WriteAllText(file, SyncService.BuildPayload(new SettingsExport { Theme = "changed" }));
        Assert.Throws<IOException>(() => SyncService.ReadCandidate(candidate));
    }

    [Fact]
    public async Task LegacyImportPreservesLocalEnvironment()
    {
        var store = new Store();
        store.Data.Profiles.Add(new Profile { Name = "Shot", Env = "LOCAL=retained" });
        var vm = Build(store);
        store.Data.SyncFolder = _dir;
        var payload = SyncService.BuildPayload(new SettingsExport
        {
            CheckUpdates = false, Profiles = new() { new Profile { Name = "Shot", Args = "--test" } }
        });
        File.WriteAllText(Path.Combine(_dir, "other.flomaster"), payload);
        await vm.CheckSyncAsync();
        Assert.True(vm.SyncPendingVisible);
        vm.SyncImportCommand.Execute(null);
        await vm.CheckSyncAsync();
        Assert.False(vm.SyncPendingVisible);
        var profile = Assert.Single(store.Data.Profiles);
        Assert.Equal("--test", profile.Args);
        Assert.Equal("LOCAL=retained", profile.Env);
        Assert.DoesNotContain("LOCAL=retained", File.ReadAllText(Path.Combine(_dir, SyncService.OwnFileName())));
    }
}

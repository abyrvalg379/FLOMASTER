using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests;

public sealed class PerformanceTests
{
    [Fact]
    public void BackgroundProcessOnlyAffectsPowerMonitoring()
    {
        var result = ProcessTracker.Scan(new[] { ("NukeX", Environment.ProcessPath!) }, true, _ => null);
        Assert.True(result.AnyDcc);
        Assert.Empty(result.Instances);
    }

    [Theory]
    [InlineData("Untitled - NukeX", "Qt653QWindowIcon", 0x40000, 0, true)]
    [InlineData("Output Window", "Qt", 0x40000, 0, false)]
    [InlineData("Houdini Console", "Qt", 0x40000, 0, false)]
    [InlineData("Painter", "SplashScreen", 0x40000, 0, false)]
    [InlineData("Helper", "Qt", 0x40000, 128, false)]
    [InlineData("", "Qt", 0x40000, 0, false)]
    [InlineData("NukeX", "Qt", 0, 0, false)]
    public void WindowSelection(string title, string kind, int style, int extended, bool expected) =>
        Assert.Equal(expected, ProcessTracker.IsWorkspace(title, kind, (uint)style, (uint)extended));

    [Fact]
    public void ScanMatchesFullPathAndKeepsFirstPreset()
    {
        var exe = Environment.ProcessPath!;
        var snapshot = ProcessTracker.Scan(new[] { ("First", exe), ("Second", exe) }, true, pid => pid == Environment.ProcessId ? "Workspace" : null);
        var item = Assert.Single(snapshot.Instances, i => i.Pid == Environment.ProcessId);
        Assert.Equal("First", item.Name);
        Assert.True(item.Started > 0);
        Assert.True(snapshot.AnyDcc);
        var other = Path.Combine(Path.GetTempPath(), "absent", Path.GetFileName(exe));
        var wrongPath = ProcessTracker.Scan(new[] { ("Another", other) }, true, _ => "Workspace");
        Assert.Empty(wrongPath.Instances);
        Assert.True(wrongPath.AnyDcc);
        var power = ProcessTracker.Scan(new[] { ("First", exe) }, false);
        Assert.True(power.AnyDcc);
        Assert.Empty(power.Instances);
        Assert.False(ProcessTracker.Scan(Array.Empty<(string,string)>(), true).AnyDcc);
    }

    [Fact]
    public void PowerUsesSharedSnapshotAndRestoresAfterExit()
    {
        var store = new TestStore();
        var ocio = new OcioService();
        var vm = new MainViewModel(store, ocio, new LaunchService(ocio));
        var original = Guid.NewGuid();
        var current = original;
        bool running = true;
        int scans = 0;
        using var tracker = new ProcessTracker(() => vm.Presets, (_, details) =>
        {
            Interlocked.Increment(ref scans);
            return new(Array.Empty<RunningInstance>(), running);
        });
        using var power = new PowerBoostService(vm, tracker, () => current, id => { current = id; return true; });
        PumpUntil(() => current != original);
        Assert.Equal(1, scans);
        running = false;
        tracker.RequestRefresh();
        PumpUntil(() => current == original);
        Assert.Equal(2, scans);
        Assert.Empty(vm.PowerPrevScheme);
        vm.PowerBoostEnabled = false;
        Assert.Null(tracker.PollInterval);
    }

    [Fact]
    public async Task StalePidCannotBeUsedForActions()
    {
        var stale = new RunningInstance(int.MaxValue, "Test", "Test.exe", 0, "");
        using var tracker = new ProcessTracker(() => Array.Empty<Preset>());
        Assert.False(tracker.Focus(stale));
        Assert.False(tracker.Close(stale));
        Assert.False(await tracker.CloseAndWaitAsync(stale, CancellationToken.None));
    }

    private sealed class TestStore : IConfigStore
    {
        public Config Load() => new Config { PowerBoostEnabled = true, CheckUpdates = false,
            Presets = new() { new Preset { Name = "Test", Exe = @"C:\missing.exe" } } };
        public void Save(Config config) { }
    }

    private static void PumpUntil(Func<bool> ready)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var limit = Stopwatch.StartNew();
        while (!ready() && limit.ElapsedMilliseconds < 3000)
        {
            dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(1);
        }
        Assert.True(ready(), "Dispatcher did not publish the expected result");
    }

    [Fact]
    public void OneWorkerCoalescesRequestsAndDropsStaleResults()
    {
        var ui = Environment.CurrentManagedThreadId;
        int workers = 0, calls = 0, overlap = 0, published = 0, workerId = ui, callbackId = 0;
        using var release = new ManualResetEventSlim();
        using var tracker = new ProcessTracker(() => Array.Empty<Preset>(), (_, details) =>
        {
            if (Interlocked.Increment(ref workers) > 1) Interlocked.Increment(ref overlap);
            int i = Interlocked.Increment(ref calls);
            workerId = Environment.CurrentManagedThreadId;
            if (i == 1) release.Wait(3000);
            Interlocked.Decrement(ref workers);
            return new(new[] { new RunningInstance(i, "test", "test.exe", i, "") }, true);
        });
        tracker.Polled += () => { published++; callbackId = Environment.CurrentManagedThreadId; };
        Assert.Null(tracker.PollInterval);
        tracker.SetPowerMonitoring(true);
        Assert.Equal(TimeSpan.FromSeconds(20), tracker.PollInterval);
        PumpUntil(() => Volatile.Read(ref calls) == 1);
        Assert.NotEqual(ui, workerId);
        tracker.SetDashboardVisible(true);
        Assert.Equal(TimeSpan.FromSeconds(5), tracker.PollInterval);
        for (int i = 0; i < 50; i++) tracker.RequestRefresh();
        Assert.Equal(0, published);
        release.Set();
        PumpUntil(() => published == 1);
        Assert.Equal(2, calls);
        Assert.Equal(0, overlap);
        Assert.Equal(ui, callbackId);
        Assert.Equal(2, Assert.Single(tracker.Snapshot()).Pid);
        tracker.SetDashboardVisible(false);
        Assert.Equal(TimeSpan.FromSeconds(20), tracker.PollInterval);
        tracker.SetPowerMonitoring(false);
        Assert.Null(tracker.PollInterval);
    }

    [Fact]
    public void FailedScanPreservesStateAndRecovers()
    {
        int calls = 0, changed = 0;
        using var tracker = new ProcessTracker(() => Array.Empty<Preset>(), (_, _) =>
        {
            int n = Interlocked.Increment(ref calls);
            if (n == 2) throw new IOException("transient");
            return n == 1
                ? new(new[] { new RunningInstance(1, "test", "test.exe", 1, "") }, true)
                : new(Array.Empty<RunningInstance>(), false);
        });
        tracker.Changed += () => changed++;
        tracker.SetDashboardVisible(true);
        PumpUntil(() => changed == 1);
        tracker.RequestRefresh();
        tracker.RequestRefresh();
        Assert.True(tracker.AnyDcc);
        PumpUntil(() => changed == 2);
        Assert.Equal(3, calls);
        Assert.Empty(tracker.Snapshot());
        Assert.False(tracker.AnyDcc);
    }

    [Fact]
    public async Task IndexSharesInFlightWalkAndInvalidates()
    {
        int calls = 0;
        using var release = new ManualResetEventSlim();
        var index = new ProjectFileIndex((root, filter) =>
        {
            Interlocked.Increment(ref calls);
            release.Wait(3000);
            return new[] { new ProjectFileInfo(root + filter, 42, DateTime.UnixEpoch) };
        });
        var pending = index.GetAsync("root");
        Assert.False(pending.IsCompleted);
        for (int i = 0; i < 40; ++i) Assert.Same(pending, index.GetAsync("root"));
        release.Set();
        Assert.Equal(42, Assert.Single(await pending).Size);
        Assert.Same(pending, index.GetAsync("root"));
        await index.GetAsync("other");
        await index.GetAsync("root", "filter");
        index.Invalidate();
        await index.GetAsync("root");
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task FolderScanKeepsMetadataDepthFilterAndCap()
    {
        var root = Directory.CreateTempSubdirectory("flm_index_");
        try
        {
            var index = new ProjectFileIndex();
            var sub = root.CreateSubdirectory("assets");
            var file = Path.Combine(sub.FullName, "Shot_001.NK");
            File.WriteAllBytes(file, new byte[11]);
            File.WriteAllText(Path.Combine(root.FullName, "ignore.txt"), "");
            var deep = root.CreateSubdirectory(@"1\2\3\4\5\6\7");
            File.WriteAllText(Path.Combine(deep.FullName, "hidden.nk"), "");
            var item = Assert.Single(await index.GetAsync(root.FullName));
            Assert.Equal(file, item.Path);
            Assert.Equal(11, item.Size);
            Assert.Equal(File.GetLastWriteTimeUtc(file), item.ModifiedUtc);
            for (int i = 0; i < 307; i++)
                File.WriteAllText(Path.Combine(root.FullName, $"{i}.blend"), "");
            index.Invalidate();
            Assert.Equal(300, (await index.GetAsync(root.FullName)).Length);
            Assert.Single(await index.GetAsync(root.FullName, "shot"));
            Assert.Empty(await index.GetAsync(Path.Combine(root.FullName, "missing")));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void DateOrderReadsEachTimestampOnce()
    {
        var files = Enumerable.Range(1, 300).Select(n => n.ToString()).ToList();
        var calls = 0;
        MainViewModel.SortProjectFiles(files, "date", modified: file =>
        {
            calls++;
            return DateTime.UnixEpoch.AddDays(int.Parse(file));
        });
        Assert.Equal(300, calls);
        Assert.Equal("300", files[0]);
        Assert.Equal("1", files[^1]);
    }
}

using System;
using System.Windows;
using FLOMASTER.Services;
using FLOMASTER.Models;
using FLOMASTER.ViewModels;
using Xunit;
namespace FLOMASTER.Tests;
public class WindowLifetimeTests
{
    [Fact]
    public void ClosedOverlaysAreReleased()
    {
        Exception failure = null;
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources["BtnStyle"] = new Style(typeof(System.Windows.Controls.Button));
                ThemeApplier.Apply("blender");
                var dispatcher = app.Dispatcher;
                System.Threading.SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
                var ocio = new OcioService();
                var vm = new MainViewModel(new Store(), ocio, new LaunchService(ocio));
                CheckTileUpdates(vm, dispatcher);
                CheckProjects(vm, dispatcher);
                using var tracker = new ProcessTracker(() => vm.Presets);
                var refs = new WeakReference[5];
                for (int i = 0; i < refs.Length; i++) refs[i] = Cycle(vm, tracker);
                for (int i = 0; i < 4; i++)
                {
                    dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }
                Assert.All(refs, r => Assert.False(r.IsAlive));
                GC.KeepAlive(vm);
                app.Shutdown();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(30000));
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference Cycle(MainViewModel vm, ProcessTracker tracker)
    {
        var window = new OverlayWindow(vm, null, tracker);
        window.Close();
        return new WeakReference(window);
    }
    private static void CheckTileUpdates(MainViewModel vm, System.Windows.Threading.Dispatcher dispatcher)
    {
        var a = new RunningInstance(1, "Maya", "maya.exe", 100, "shot");
        var b = new RunningInstance(2, "Nuke", "nuke.exe", 200, "comp");
        RunningInstance[] rows = { a, b };
        using var tracker = new ProcessTracker(() => vm.Presets, (_, _) => new(rows, rows.Length > 0));
        var window = new OverlayWindow(vm, null, tracker);
        var originalApp = Assert.Single(window.AppTiles);
        int polls = 0, changes = 0, membership = 0, resets = 0;
        tracker.Polled += () => polls++;
        tracker.Changed += () => changes++;
        tracker.MembershipChanged += () => membership++;
        window.RunningTiles.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) resets++;
        };
        void WaitFor(int count)
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while (polls < count && limit.ElapsedMilliseconds < 3000)
            {
                dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                System.Threading.Thread.Sleep(1);
            }
            Assert.Equal(count, polls);
        }
        try
        {
            tracker.SetDashboardVisible(true);
            WaitFor(1);
            Assert.Equal(2, window.RunningTiles.Count);
            var first = window.RunningTiles[0];
            var second = window.RunningTiles[1];
            rows = new[] { a with { }, b with { } };
            tracker.RequestRefresh();
            WaitFor(2);
            Assert.Equal(1, changes);
            rows = new[] { a, b with { Title = "new title" } };
            tracker.RequestRefresh();
            WaitFor(3);
            Assert.Equal(2, changes);
            Assert.Equal(1, membership);
            Assert.Same(first, window.RunningTiles[0]);
            Assert.Same(second, window.RunningTiles[1]);
            Assert.Contains("new title", second.Subtitle);
            rows = new[] { a, b, b with { Pid = 3, Started = 300 } };
            tracker.RequestRefresh();
            WaitFor(4);
            Assert.True(window.RunningTiles[1].IsGroupHeader);
            Assert.Same(first, window.RunningTiles[0]);
            rows = new[] { a };
            tracker.RequestRefresh();
            WaitFor(5);
            Assert.Same(first, Assert.Single(window.RunningTiles));
            Assert.Equal(0, resets);
            vm.Presets.Add(new Preset { Name = "Extra", Exe = @"C:\missing-extra.exe" });
            dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Assert.Same(originalApp, window.AppTiles[0]);
            Assert.Equal(2, window.AppTiles.Count);
            vm.Presets.RemoveAt(1);
            dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Assert.Same(originalApp, Assert.Single(window.AppTiles));
        }
        finally { window.Close(); }
    }

    private static void CheckProjects(MainViewModel vm, System.Windows.Threading.Dispatcher dispatcher)
    {
        var temp = System.IO.Directory.CreateTempSubdirectory("flm_roots_");
        using var tracker = new ProcessTracker(() => vm.Presets);
        var window = new OverlayWindow(vm, null, tracker);
        void Drain() => dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        try
        {
            var a = temp.CreateSubdirectory("first").FullName;
            var b = temp.CreateSubdirectory("second").FullName;
            for (int i = 0; i < 80; i++) System.IO.File.WriteAllText(System.IO.Path.Combine(a, $"{i}.blend"), "");
            System.IO.File.WriteAllText(System.IO.Path.Combine(b, "shot_v001.nk"), "");
            System.IO.File.WriteAllText(System.IO.Path.Combine(b, "shot_v002.nk"), "");
            vm.ProjectRoots.Add(a);
            vm.ProjectRoots.Add(b);
            vm.SelectedBrowserRoot = a;
            vm.SelectedBrowserRoot = b;
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while ((window.ProjectFileTiles.Count != 2 || vm.BrowserFiles.Count != 2) && limit.ElapsedMilliseconds < 3000)
            {
                Drain();
                System.Threading.Thread.Sleep(1);
            }
            Assert.Equal(2, window.ProjectFileTiles.Count);
            Assert.All(window.ProjectFileTiles, t => Assert.StartsWith(b, t.FullPath));
            Assert.True(window.ProjectFileTiles[0].IsGroupMain);
            Assert.Equal("shot_v002.nk", window.ProjectFileTiles[0].Title);
            Assert.Equal(Visibility.Collapsed, window.ProjectFileTiles[1].TileVisibility);
            Assert.Equal(2, vm.BrowserFiles.Count);
            Assert.All(vm.BrowserFiles, t => Assert.StartsWith(b, t.FullPath));
            vm.Profiles.Add(new Profile { Name = "First", PresetName = "Test" });
            vm.RecentFiles.Add(new RecentEntry { Path = window.ProjectFileTiles[0].FullPath });
            Drain();
            var recent = Assert.Single(window.RecentTiles);
            var profile = Assert.Single(window.ProfileTiles);
            vm.Profiles.Add(new Profile { Name = "Second", PresetName = "Test" });
            vm.RecentFiles.Add(new RecentEntry { Path = window.ProjectFileTiles[1].FullPath });
            Drain();
            Assert.Same(recent, window.RecentTiles[0]);
            Assert.Same(profile, window.ProfileTiles[0]);
            vm.ProjectRoots.Clear();
            vm.Profiles.Clear();
            vm.RecentFiles.Clear();
            vm.SelectedBrowserRoot = null;
            Drain();
            Assert.Empty(window.ProjectFileTiles);
        }
        finally
        {
            window.Close();
            temp.Delete(true);
        }
    }

    private sealed class Store : IConfigStore
    {
        public Config Load() => new Config { CheckUpdates = false, Presets = new() { new Preset { Name = "Test", Exe = @"C:\not-installed.exe" } } };
        public void Save(Config config) { }
    }
}

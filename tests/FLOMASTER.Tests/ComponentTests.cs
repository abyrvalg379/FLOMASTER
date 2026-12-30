using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using FLOMASTER.Models;
using FLOMASTER.Services;
using Xunit;
using Tile = FLOMASTER.OverlayWindow.OverlayTile;

namespace FLOMASTER.Tests;

public sealed class ComponentTests
{
    [Fact]
    public void TransferOmitsLocalEnvironmentAndMergesWithoutAliasing()
    {
        var config = new Config();
        config.Profiles.Clear();
        config.ProjectRoots.Clear();
        config.Profiles.Add(new Profile { Name = "A", Env = "LOCAL=1" });
        var copy = SettingsTransfer.ExportProfiles(config.Profiles);
        Assert.True(string.IsNullOrEmpty(copy.Single().Env));
        copy[0].Args = "--test";
        Assert.NotEqual("--test", config.Profiles[0].Args);
        copy.Add(new Profile { Name = "B" });
        var data = new SettingsExport { Profiles = copy, ProjectRoots = new() { "X", "X" } };
        Assert.Equal((1, 1, 1), SettingsTransfer.MergeProfilesAndRoots(config, data));
        Assert.Equal("LOCAL=1", config.Profiles[0].Env);
        Assert.Equal("--test", config.Profiles[0].Args);
        Assert.NotSame(copy[1], config.Profiles[1]);
        Assert.Equal((0, 2, 0), SettingsTransfer.MergeProfilesAndRoots(config, data));
    }

    [Fact]
    public void VersionRowsRespectPinsExpansionAndSearch()
    {
        string[] paths = { "car_v002.blend", "car_v010.blend", "car_v001.blend" };
        var expanded = new HashSet<string>();
        var main = ProjectVersions.Rows(paths, [], expanded, false).First();
        Assert.Equal(paths[1], main.File);
        Assert.True(main.IsMain);
        expanded.Add(main.Key!);
        var rows = ProjectVersions.Rows(paths, [paths[2], paths[2]], expanded, false).ToList();
        Assert.Equal(new[] { paths[2], paths[1], paths[0] }, rows.Select(r => r.File));
        Assert.All(rows.Skip(1), r => Assert.True(r.IsMember && r.Expanded));
        Assert.All(ProjectVersions.Rows(paths, [], expanded, true), r => Assert.Null(r.Key));
    }

    [Fact]
    public void ReconcileMovesWithoutResetAndSkipsUnchangedItems()
    {
        Tile a = new(), b = new(), c = new();
        var tiles = new ObservableCollection<Tile> { a, b };
        var actions = new List<NotifyCollectionChangedAction>();
        tiles.CollectionChanged += (_, e) => actions.Add(e.Action);
        TileCollection.Reconcile(tiles, [b, a]);
        Assert.Equal(NotifyCollectionChangedAction.Move, Assert.Single(actions));
        actions.Clear();
        TileCollection.Reconcile(tiles, [b, a]);
        Assert.Empty(actions);
        TileCollection.Reconcile(tiles, [a, c]);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
        Assert.Equal(new[] { a, c }, tiles.ToArray());
    }

    [Fact]
    public void RunningTilesDistinguishTitleUpdatesFromPidReuse()
    {
        var app = new RunningInstance(1, "Nuke", "Nuke.exe", 100, "A");
        var first = RunningTileBuilder.Build([app], [], [], false);
        var updated = RunningTileBuilder.Build([app with { Title = "B" }], first, [], false);
        Assert.Same(first.Single(), updated.Single());
        Assert.Contains("B", updated[0].Subtitle);
        var replaced = RunningTileBuilder.Build([app with { Started = 101 }], updated, [], false);
        Assert.NotSame(first[0], replaced.Single());
        var pair = new[] { app, app with { Pid = 2 } };
        var group = RunningTileBuilder.Build(pair, first, [], false);
        Assert.True(group.Single().IsGroupHeader);
        var expanded = RunningTileBuilder.Build(pair, group, [], true);
        Assert.Equal(3, expanded.Count);
        Assert.True(expanded.Last().IsCollapseChip);
    }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using FLOMASTER.Services;
using FLOMASTER.Models;
using FLOMASTER.ViewModels;
using Xunit;

namespace FLOMASTER.Tests;

public class LauncherExperienceTests
{
    [Fact]
    public void OfflineItemsDoNotConsumeSlots()
    {
        var recent = Enumerable.Range(0, 15).Select(n => $"file{n}.hip").ToList();
        var items = JumpListService.AvailableProjects(new[] { "gone", "Pinned", "pinned" }, recent,
            path => path == "Pinned" || recent.IndexOf(path) >= 8);
        Assert.Equal(8, items.Count);
        Assert.Equal("Pinned", items[0].Title);
        Assert.Equal("file14.hip", items.Last().Title);
        Assert.Equal(15, recent.Count);
    }

    [Fact]
    public void CleanupRechecksBeforeRemoval()
    {
        var history = new[] { "restored", "gone", "new" }.Select(p => new RecentEntry { Path = p }).ToList();
        Assert.Equal(1, MainViewModel.RemoveUnavailable(history, new[] { "GONE", "restored" }, p => p == "restored"));
        Assert.Equal(new[] { "restored", "new" }, history.Select(x => x.Path));
    }

    [Fact]
    public void NoOcioAndFailureDoNotLeakPreviousReport()
    {
        var svc = new LaunchService(new OcioService(), psi => Assert.False(psi.Environment.ContainsKey("OCIO")));
        Assert.Null(svc.Launch(Environment.ProcessPath, "DCC", new OcioConfig { IsNoOcio = true }, new(), ""));
        Assert.Equal("No OCIO", svc.LastOcio);
        Assert.Contains("Rescan", svc.Launch("missing13.exe", "DCC", null, new(), ""));
        Assert.Null(svc.LastOcio);
    }

    [Fact]
    public void ErrorsIncludeContextAndAdvice()
    {
        var svc = new LaunchService(new OcioService(), _ => throw new UnauthorizedAccessException());
        Assert.Contains("permissions", svc.Launch(Environment.ProcessPath, "DCC", null, new(), ""));
        Assert.Contains("working folder", svc.Launch(Environment.ProcessPath, "DCC", null, new(), "", workingDir:"missing-folder-13"));
    }

    [Theory]
    [InlineData("raw", true)]
    [InlineData("not_a_color_space", false)]
    public void VariantAndFallbackAreReported(string requested, bool applied)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "roles:\n  scene_linear: raw\n\ncolorspace:\n  name: raw\n  family: Utility\n");
            string actual = null;
            var svc = new LaunchService(new OcioService(), psi => actual = psi.Environment["OCIO"]);
            var config = new OcioConfig { Name = "Film", Path = file };
            Assert.Null(svc.Launch(Environment.ProcessPath, "QA13", config,
                new() { ["default_byte"] = requested }, ""));
            Assert.Equal(applied, actual != file);
            Assert.Contains(actual, svc.LastOcio);
            Assert.Equal(applied, string.IsNullOrEmpty(svc.LastWarning));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ReportMatchesEnvironment()
    {
        string actual = null;
        var svc = new LaunchService(new OcioService(), psi => actual = psi.Environment["OCIO"]);
        var config = new OcioConfig { Name = "QA", Path = Environment.ProcessPath };
        Assert.Null(svc.Launch(Environment.ProcessPath, "DCC", config, new(), ""));
        Assert.Equal("QA · environment\n" + actual, svc.LastOcio);
    }
}

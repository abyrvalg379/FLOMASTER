using System;
using System.IO;
using FLOMASTER.Models;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests;

public sealed class OcioCompatibilityTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData("maya.exe", "OpenColorIOMaya_2_3.dll", "2.4", true)]
    [InlineData("mayabatch.exe", "OpenColorIOMaya_2_3.dll", "2.3", false)]
    [InlineData("Nuke17.1.exe", "OpenColorIOFoundry_2_4.dll", "2.5", true)]
    [InlineData("Nuke17.1.exe", "OpenColorIOFoundry_2_4.dll", "1", false)]
    [InlineData("blender.exe", "OpenColorIOMaya_2_3.dll", "2.5", false)]
    public void GuardRunsBeforeProcessStart(string app, string dll, string version, bool blocked)
    {
        var exe = Path.Combine(root, app);
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(root, dll), "");
        var cfg = new OcioConfig { Name = "QA", Path = Path.Combine(root, "qa.ocio") };
        File.WriteAllText(cfg.Path, $"# header\nocio_profile_version: {version} # config");
        int calls = 0;
        var svc = new LaunchService(new OcioService(), _ => calls++);
        var error = svc.Launch(exe, "Test", cfg, new(), "", nukeInject:false);
        Assert.Equal(blocked, error != null);
        Assert.Equal(blocked ? 0 : 1, calls);
        Assert.Null(svc.Launch(exe, "Test", new OcioConfig { IsNoOcio = true }, new(), ""));
        Assert.Equal("No OCIO", svc.LastOcio);
    }

    [Fact]
    public void DiagnosticOverrideIsExplicit()
    {
        var exe = Path.Combine(root,"maya.exe");
        File.WriteAllText(exe,"");
        File.WriteAllText(Path.Combine(root,"OpenColorIOMaya_2_3.dll"),"");
        var cfg = new OcioConfig { Name="Film", Path=Path.Combine(root,"film.ocio") };
        File.WriteAllText(cfg.Path, "ocio_profile_version: 2.10");
        string seen = null;
        var svc = new LaunchService(new OcioService(), psi => seen = psi.Environment["OCIO"])
            { Decide = (_, _) => OcioDecision.Continue };
        Assert.Null(svc.Launch(exe,"Test",cfg,new(),""));
        Assert.Equal(cfg.Path,seen);
        Assert.Contains("2.10",svc.LastWarning);
        Assert.Equal("Film",svc.AppliedName);
    }

    [Fact]
    public void CompatibilityCheckCanBeDisabled()
    {
        var exe = Path.Combine(root, "maya.exe");
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(root, "OpenColorIOMaya_2_3.dll"), "");
        var cfg = new OcioConfig { Name = "Film", Path = Path.Combine(root, "film.ocio") };
        File.WriteAllText(cfg.Path, "ocio_profile_version: 2.4");
        int calls = 0;
        var svc = new LaunchService(new OcioService(), _ => calls++) { OcioCompatCheck = false };
        Assert.Null(svc.Launch(exe, "Test", cfg, new(), ""));
        Assert.Equal(1, calls);
        Assert.Equal("Film", svc.AppliedName);
    }

    [Fact]
    public void BlenderHintOnlyForBlendFiles()
    {
        Assert.True(OcioCompatibility.BlenderScene("Blender.exe", "Test.BLEND"));
        Assert.False(OcioCompatibility.BlenderScene("Blender.exe", null));
        Assert.False(OcioCompatibility.BlenderScene("maya.exe", "Test.blend"));
    }
}

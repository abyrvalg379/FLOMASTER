#nullable enable annotations
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FLOMASTER.Models;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests;

public sealed class ReleaseRegressionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("FLOMASTER-release-").FullName;

    [Fact]
    public void MissingFileBlocksLaunchUntilRestored()
    {
        var path = Path.Combine(_dir, "custom.ocio");
        string? actual = null;
        var service = new LaunchService(new OcioService(), psi => actual = psi.Environment["OCIO"]);
        var config = new OcioConfig { Name = "Show", Path = path };
        string? Run() => service.Launch(Environment.ProcessPath!, "Test", config, new(), "");
        Assert.Contains("unavailable", Run());
        Assert.Null(actual);
        File.WriteAllText(path, "ocio_profile_version: 1");
        Assert.Null(Run());
        Assert.Equal(path, actual);
    }

    [Fact]
    public void ExplicitUserEntryIsNotMigratedByName()
    {
        var store = new ConfigManager(_dir);
        var config = new Config();
        var path = Path.Combine(_dir, "offline.ocio");
        config.OcioConfigs.Add(new OcioConfig { Name = "ACES 1.2", Path = path, IsCanon = false });
        store.Save(config);
        var entry = Assert.Single(store.Load().OcioConfigs);
        Assert.False(entry.IsCanon);
        Assert.Equal(path, entry.Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("FLOMASTER.exe")]
    [InlineData("ocio/configs/ACES 2.0 Studio.ocio")]
    [InlineData("ocio/luts/a.spi1d")]
    public void BundleRequiresAllComponentsAndReferencedLuts(string? missing)
    {
        var path = Path.Combine(_dir, "fixture.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var name in new[] {
                "FLOMASTER.exe", "ocio/config.ocio", "ocio/configs/ACES 1.3.ocio",
                "ocio/configs/ACES 2.0 Studio.ocio", "ocio/luts/a.spi1d", "ocio/luts/b.spi1d"
            }.Where(n => n != missing))
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(name == "ocio/config.ocio" ? "- !<FileTransform> {src: a.spi1d, interpolation: linear}" : "MZ fixture");
            }
        }
        if (missing == null) Assert.Equal(64, UpdateService.ValidateBundle(path).Length);
        else Assert.Throws<InvalidDataException>(() => UpdateService.ValidateBundle(path));
    }

    [Fact]
    public void StandaloneExecutableCannotReplaceBundle()
    {
        Assert.Throws<InvalidDataException>(() => UpdateService.ValidateBundle("FLOMASTER.exe"));
        Assert.NotNull(typeof(UpdateService).Assembly.GetManifestResourceInfo("FlomasterUpdate.ps1"));
    }

    public void Dispose() => Directory.Delete(_dir, true);
}

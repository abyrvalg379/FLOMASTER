using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests;

public sealed class PainterOcioTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("FLOMASTER-test-").FullName;
    private const string Request = "FLOMASTER_PAINTER_REQUEST";
    private const string Plugins = "SUBSTANCE_PAINTER_PLUGINS_PATH";
    private readonly ProcessStartInfo _psi = new("Adobe Substance 3D Painter.exe");
    private readonly OcioService _ocio = new();
    private string Scene => Path.Combine(_root, "Test file.spp");
    private string Config => Path.Combine(_root, "Config.ocio");

    public PainterOcioTests()
    {
        File.WriteAllText(Scene, "");
        _psi.Environment[Plugins] = "Existing";
        _psi.Environment.Remove(Request);
        _psi.Environment["OCIO"] = Config;
        File.WriteAllText(Config, """
            roles:
              substance_3d_painter_bitmap_import_8bit: sRGB
              substance_3d_painter_bitmap_import_16bit: sRGB
              substance_3d_painter_bitmap_import_floating: ACEScg
              substance_3d_painter_bitmap_export_8bit: sRGB
              substance_3d_painter_bitmap_export_16bit: acescg
              substance_3d_painter_bitmap_export_floating: ACEScg
              substance_3d_painter_substance_material: sRGB
              substance_3d_painter_standard_srgb: sRGB
            colorspaces:
              - !<ColorSpace>
                name: sRGB
              - !<ColorSpace>
                name: ACEScg
            """);
    }

    [Fact]
    public void EmbeddedStartupPreservesPluginPathAndPassesRolesInPainterOrder()
    {
        PainterOcioService.Prepare(_psi, Scene, _ocio, _root);
        PainterOcioService.Prepare(_psi, Scene, _ocio, _root);
        Assert.Equal("Existing;" + _root, _psi.Environment[Plugins]);
        using var request = JsonDocument.Parse(_psi.Environment[Request]!);
        var data = request.RootElement;
        Assert.Equal(Scene, data.GetProperty("file").GetString());
        Assert.Equal(Config, data.GetProperty("config").GetString());
        Assert.Equal(new[] { "sRGB", "sRGB", "ACEScg", "sRGB", "sRGB", "ACEScg", "ACEScg", "sRGB" },
            data.GetProperty("values").Deserialize<string[]>());
        Assert.True(File.Exists(Path.Combine(_root, "startup", "flomaster_painter_ocio.py")));
    }

    [Theory]
    [InlineData("missing-role")]
    [InlineData("missing-space")]
    [InlineData("other-app")]
    [InlineData("no-ocio")]
    [InlineData("no-scene")]
    public void UnsupportedLaunchDoesNotChangePluginEnvironment(string mode)
    {
        if (mode == "missing-role") File.WriteAllText(Config, "roles:\n");
        if (mode == "missing-space") File.WriteAllText(Config, File.ReadAllText(Config).Replace("name: sRGB", "name: X"));
        if (mode == "other-app") _psi.FileName = "blender.exe";
        if (mode == "no-ocio") _psi.Environment.Remove("OCIO");
        PainterOcioService.Prepare(_psi, mode == "no-scene" ? null : Scene, _ocio, _root);
        Assert.False(_psi.Environment.ContainsKey(Request));
        Assert.Equal("Existing", _psi.Environment[Plugins]);
        Assert.False(Directory.Exists(Path.Combine(_root, "startup")));
    }

    [Fact]
    public void ExactNameWinsAndAmbiguousCaseIsRejected()
    {
        var spaces = new HashSet<string> { "ACEScg" };
        Assert.Equal("ACEScg", OcioService.ResolveColorSpace(spaces, "acescg"));
        spaces.Add("ACESCG");
        Assert.Null(OcioService.ResolveColorSpace(spaces, "acescg"));
        Assert.Equal("ACESCG", OcioService.ResolveColorSpace(spaces, "ACESCG"));
    }

    [Theory]
    [InlineData("studio-config-v2.2.0_aces-v1.3_ocio-v2.4")]
    [InlineData("studio-config-v4.0.0_aces-v2.0_ocio-v2.5")]
    public void SupportedStudioUsesOnlyDeclaredSpaces(string id)
    {
        File.WriteAllText(Config, "name: " + id + "\n" + """
            roles:
              scene_linear: ACEScg
            colorspaces:
              - !<ColorSpace>
                name: sRGB Encoded Rec.709 (sRGB)
              - !<ColorSpace>
                name: Linear Rec.709 (sRGB)
              - !<ColorSpace>
                name: ACEScg
            """);
        PainterOcioService.Prepare(_psi, Scene, _ocio, _root);
        using var request = JsonDocument.Parse(_psi.Environment[Request]!);
        const string rgb = "sRGB Encoded Rec.709 (sRGB)";
        Assert.Equal(new[] { rgb, rgb, "Linear Rec.709 (sRGB)", rgb, rgb, "ACEScg", "ACEScg", rgb },
            request.RootElement.GetProperty("values").Deserialize<string[]>());
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void LaunchServiceSkipsTheOfferWhenDisabled()
    {
        var exe = Path.Combine(_root, "Adobe Substance 3D Painter.exe");
        File.WriteAllText(exe, "");
        var cfg = new FLOMASTER.Models.OcioConfig { Name = "Test", Path = Config };
        ProcessStartInfo seen = null;
        var svc = new LaunchService(_ocio, psi => seen = psi);
        for (int i = 0; i < 2; i++)
        {
            svc.PainterOcioOffer = i == 0;
            var context = new FileLaunchContext(Scene, null, null, "", null, null);
            Assert.Null(svc.Launch(exe, "Painter", cfg, new(), "", context: context));
            Assert.Equal(i == 0, seen.Environment.ContainsKey(Request));
        }
    }
}

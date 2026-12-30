using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FLOMASTER.Models;

namespace FLOMASTER.Services;

internal enum OcioDecision { Cancel, UseAces12, Continue }

internal static class OcioCompatibility
{
    internal static Version? Format(string path)
    {
        foreach (var line in File.ReadLines(path).Take(256))
        {
            var match = Regex.Match(line, @"^\s*ocio_profile_version\s*:\s*['""]?(\d+)(?:\.(\d+))?['""]?\s*(?:#.*)?$");
            if (match.Success && int.TryParse(match.Groups[1].Value, out var major)
                && int.TryParse(match.Groups[2].Success ? match.Groups[2].Value : "0", out var minor))
                return new Version(major, minor);
        }
        return null;
    }

    internal static Version? Limit(string exe)
    {
        var name = Path.GetFileName(exe).ToLowerInvariant();
        var dir = Path.GetDirectoryName(Path.GetFullPath(exe))!;
        var prefix = name is "maya.exe" or "mayabatch.exe" ? "OpenColorIOMaya_"
            : NukeOcioService.IsNukeExe(exe) ? "OpenColorIOFoundry_" : null;
        try
        {
            if (prefix != null)
            {
                var files = Directory.EnumerateFiles(dir, prefix + "*.dll").Take(2).ToArray();
                if (files.Length == 1)
                {
                    var value = Path.GetFileNameWithoutExtension(files[0])[prefix.Length..].Replace('_', '.');
                    if (Version.TryParse(value, out var v)) return new Version(v.Major, v.Minor);
                }
            }
            if (name is "houdini.exe" or "houdinifx.exe" or "houdinicore.exe" or "hindie.exe")
            {
                var v = FileVersionInfo.GetVersionInfo(exe);
                if (v.FileMajorPart == 21 && v.FileMinorPart == 0 && v.FilePrivatePart == 792)
                    return new Version(2, 4);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Log("OCIO", $"Cannot identify library: {ex.Message}", "warn");
        }
        return null;
    }

    internal static string? Check(string exe, OcioConfig? config)
    {
        if (config == null || config.IsNoOcio || Limit(exe) is not Version limit) return null;
        var format = Format(config.Path);
        if (format == null || format <= limit) return null;
        return $"{Path.GetFileName(exe)} supports OCIO up to {limit}. '{config.Name}' requires {format}. "
            + "Color management may be disabled or use a different configuration.";
    }

    internal static bool BlenderScene(string exe, string? file) =>
        string.Equals(Path.GetFileName(exe), "blender.exe", StringComparison.OrdinalIgnoreCase)
        && string.Equals(Path.GetExtension(file), ".blend", StringComparison.OrdinalIgnoreCase);

    internal const string BlenderHint = "Blender: float images follow the file's Working Space. Check it after opening the scene.";

    internal static OcioDecision Prompt(string warning, bool available)
    {
        if (!available)
        {
            System.Windows.MessageBox.Show(warning + "\nSelect a compatible config. Bundled ACES 1.2 is unavailable.",
                "FLOMASTER · OCIO", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            return OcioDecision.Cancel;
        }
        return System.Windows.MessageBox.Show(warning + "\n\nUse bundled ACES 1.2 for this launch only?\nNo cancels the launch. Saved settings will not change.",
            "FLOMASTER · OCIO", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning,
            System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes
            ? OcioDecision.UseAces12 : OcioDecision.Cancel;
    }
}

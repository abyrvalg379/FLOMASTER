using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FLOMASTER.Services
{
    internal static class PainterOcioService
    {
        private const string SearchPath = "SUBSTANCE_PAINTER_PLUGINS_PATH";
        private const string Module = "flomaster_painter_ocio.py";
        // Порядок параметров switch_color_workflow_to_ocio в Painter 12.
        private static readonly string[] RoleNames =
        {
            "bitmap_import_8bit", "bitmap_import_16bit", "bitmap_import_floating",
            "substance_material", "bitmap_export_8bit", "bitmap_export_16bit",
            "bitmap_export_floating", "standard_srgb"
        };

        // Два комплектных Studio-конфига не содержат ролей Adobe. Соответствия
        // повторяют политику ACES 1.2 для текстур, материалов и экспорта.
        private static string? StudioRole(string key) => key switch
        {
            "bitmap_import_floating" => "Linear Rec.709 (sRGB)",
            "bitmap_export_16bit" or "bitmap_export_floating" => "ACEScg",
            "bitmap_import_8bit" or "bitmap_import_16bit" or "bitmap_export_8bit"
                or "substance_material" or "standard_srgb" => "sRGB Encoded Rec.709 (sRGB)",
            _ => null
        };

        private static bool IsStudio(string path) => File.ReadLines(path).Take(64).Any(line =>
            line.TrimEnd() is "name: studio-config-v2.2.0_aces-v1.3_ocio-v2.4"
                or "name: studio-config-v4.0.0_aces-v2.0_ocio-v2.5");

        internal static string? ResolveRoles(string path, List<KeyValuePair<string, string>> roles,
            Dictionary<string, string> spaces, out List<string> values)
        {
            var names = new HashSet<string>(spaces.Keys);
            var studio = IsStudio(path) && roles.Any(r => r.Key == "scene_linear" && r.Value == "ACEScg");
            values = new List<string>();
            foreach (var key in RoleNames)
            {
                var role = "substance_3d_painter_" + key;
                var value = roles.FirstOrDefault(r => r.Key == role).Value;
                if (studio && value == null) value = StudioRole(key);
                var resolved = value == null ? null : OcioService.ResolveColorSpace(names, value);
                if (resolved == null)
                {
                    return $"Painter: missing or invalid {role}. Keeping project settings.";
                }
                values.Add(resolved);
            }

            return null;
        }

        internal static void Prepare(ProcessStartInfo psi, string? file, IOcioService ocio, string? root = null)
        {
            if (!string.Equals(Path.GetFileName(psi.FileName), "Adobe Substance 3D Painter.exe",
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetExtension(file), ".spp", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(file) || !psi.Environment.TryGetValue("OCIO", out var path) || !File.Exists(path))
                return;
            try
            {
                var (roles, spaces) = ocio.Parse(path);
                var warning = ResolveRoles(path, roles, spaces, out var values);
                if (warning != null)
                {
                    Logger.Log("OCIO", warning, "warn");
                    return;
                }

                root ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "FLOMASTER", "painter");
                using var stream = typeof(PainterOcioService).Assembly.GetManifestResourceStream(Module)
                    ?? throw new IOException("Painter startup resource missing");
                using var reader = new StreamReader(stream);
                var source = reader.ReadToEnd();
                var startup = Directory.CreateDirectory(Path.Combine(root, "startup"));
                OcioService.WriteIfChanged(Path.Combine(startup.FullName, Module), source);
                psi.Environment.TryGetValue(SearchPath, out var previous);
                var dirs = (previous ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
                psi.Environment[SearchPath] = string.Join(Path.PathSeparator, dirs.Append(root)
                    .Distinct(StringComparer.OrdinalIgnoreCase));
                psi.Environment["FLOMASTER_PAINTER_REQUEST"] = JsonSerializer.Serialize(
                    new { file = Path.GetFullPath(file), config = Path.GetFullPath(path), values });
                Logger.Log("OCIO", "Painter: Legacy workflow check requested for this file only.", "info");
            }
            catch (Exception ex)
            {
                Logger.Log("OCIO", "Painter startup unavailable: " + ex.Message, "warn");
            }
        }
    }
}

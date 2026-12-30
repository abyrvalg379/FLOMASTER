using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    public class OcioValidationReport
    {
        public List<KeyValuePair<string, string>> Roles { get; } = new();
        public List<string> Warnings { get; } = new();

        // Роли, влияющие на пайплайн-дефолты DCC (Blender: float/8-bit дефолты, is_data)
        private static readonly string[] Shown = { "reference", "scene_linear", "rendering", "data", "default_byte", "texture_paint" };

        public string RolesLine =>
            string.Join("   ", Roles.Where(r => Shown.Contains(r.Key)).Select(r => $"{r.Key}={Short(r.Value)}"));

        public string WarningsLine => Warnings.Count == 0 ? "" : "! " + string.Join("   ! ", Warnings);

        private static string Short(string v) => v.Length <= 26 ? v : v[..23] + "...";
    }

    public interface IOcioService
    {
        (List<KeyValuePair<string, string>> roles, Dictionary<string, string> colorspaces) Parse(string ocioPath);
        OcioValidationReport Validate(string ocioPath);
        string? BuildVariant(string basePath, Dictionary<string, string> overrides, string presetName);
        void ApplyOcio(ProcessStartInfo psi, OcioConfig ocio, string exePath, string? variantPath = null, bool nukeInject = true);
        bool AddOcioConfig(Config config, string name, string path);
        bool RemoveOcioConfig(Config config, OcioConfig selected);
    }

    public class OcioService : IOcioService
    {
        public void ApplyOcio(ProcessStartInfo psi, OcioConfig ocio, string exePath, string? variantPath = null, bool nukeInject = true)
        {
            if (ocio == null)
            {
                Logger.Log("OCIO", "No OCIO config selected, launching without OCIO", "warn");
                return;
            }
            if (ocio.IsNoOcio)
            {
                // осознанный запуск в дефолтных цветах приложения: OCIO не применяем,
                // унаследованный (сам FLOMASTER может быть запущен под OCIO) снимаем
                psi.EnvironmentVariables.Remove("OCIO");
                Logger.Log("OCIO", "NO OCIO mode: launching with application default color management", "info");
                return;
            }
            if (string.IsNullOrEmpty(ocio.Path))
            {
                // seeded/imported запись без файла: NormalizePaths чинит это при старте,
                // но если добрались сюда — конфиг в списке есть, а .ocio не указан
                Logger.Log("OCIO", $"Config '{ocio.Name}' has no .ocio file path — launching WITHOUT color management. " +
                    "Reinstall from the full release zip: ocio\\ folder must sit next to FLOMASTER.exe", "warn");
                return;
            }

            // вариант конфига (переопределения ролей пресета) вместо канонического файла
            var ocioPath = string.IsNullOrEmpty(variantPath) ? ocio.Path : variantPath;
            if (!string.IsNullOrEmpty(variantPath))
                Logger.Log("OCIO", $"Using variant config: {variantPath}", "info");

            // Nuke (scope B): конфиг в НАТИВНЫЙ колор-менеджмент скриптом через NUKE_PATH —
            // env OCIO лочит project-настройки Nuke и руинит переключение внутри сессии.
            // Тумблер false — старое поведение (env OCIO) как путь отката.
            if (nukeInject && NukeOcioService.IsNukeExe(exePath))
            {
                psi.EnvironmentVariables.Remove("OCIO");
                NukeOcioService.Inject(psi, ocioPath, null, ocio.Name);
                Logger.Log("OCIO", $"Nuke native injection: {ocio.Name} -> {ocioPath} (env OCIO not set)", "info");
                return;
            }

            var isUnreal = exePath.ToLower().Contains("unreal");

            if (isUnreal)
            {
                var ocioArg = $"-ocio=\"{ocioPath}\"";
                psi.Arguments = string.IsNullOrEmpty(psi.Arguments)
                    ? ocioArg
                    : $"{ocioArg} {psi.Arguments}";
                Logger.Log("OCIO", $"UE mode: added arg {ocioArg}", "info");
            }
            else
            {
                psi.EnvironmentVariables["OCIO"] = ocioPath;
                Logger.Log("OCIO", $"Set OCIO={ocioPath}", "info");
                if (ocioPath.Any(c => c > 127))
                    Logger.Log("OCIO", "OCIO path contains non-ASCII characters — some DCC (Substance Painter) " +
                        "may silently ignore the config; keep FLOMASTER in an ASCII path, e.g. C:\\Program Files\\FLOMASTER", "warn");
            }
        }

        public bool AddOcioConfig(Config config, string name, string path)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path))
            {
                Logger.Log("OCIO", "Add failed: name or path is empty", "warn");
                return false;
            }

            if (name == ConfigManager.NoOcioName)
            {
                Logger.Log("OCIO", "Add failed: name is reserved for the built-in no-OCIO entry", "warn");
                return false;
            }

            if (!File.Exists(path))
            {
                Logger.Log("OCIO", $"Add failed: file not found: {path}", "warn");
                return false;
            }

            if (config.OcioConfigs.Any(o => o.Path == path))
            {
                Logger.Log("OCIO", $"Add failed: config already exists: {path}", "warn");
                return false;
            }

            config.OcioConfigs.Add(new() { Name = name, Path = path });
            Logger.Log("OCIO", $"Added config: {name} at {path}", "info");
            return true;
        }

        public bool RemoveOcioConfig(Config config, OcioConfig selected)
        {
            if (selected == null) return false;

            if (config.OcioConfigs.Count <= 1)
            {
                Logger.Log("OCIO", "Cannot remove last OCIO config", "warn");
                return false;
            }

            config.OcioConfigs.RemoveAll(o => o.Name == selected.Name);

            if (config.DefaultOcio == selected.Name && config.OcioConfigs.Count > 0)
            {
                config.DefaultOcio = config.OcioConfigs[0].Name;
                Logger.Log("OCIO", $"Default OCIO changed to: {config.DefaultOcio}", "info");
            }

            Logger.Log("OCIO", $"Removed config: {selected.Name}", "info");
            return true;
        }

        /// <summary>
        /// Разбирает config.ocio: секция roles + все объявленные colorspace (имя -> family).
        /// Общий парсер для Validate, UI-настройки ролей и пикера с группировкой по family.
        /// </summary>
        public (List<KeyValuePair<string, string>> roles, Dictionary<string, string> colorspaces) Parse(string ocioPath)
        {
            var lines = File.ReadAllLines(ocioPath);
            var roles = new List<KeyValuePair<string, string>>();
            var inRoles = false;
            foreach (var raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (raw.StartsWith("roles:", StringComparison.Ordinal)) { inRoles = true; continue; }
                if (inRoles && !char.IsWhiteSpace(raw[0])) break; // следующая top-level секция
                if (!inRoles) continue;
                var m = Regex.Match(raw, @"^\s+([A-Za-z_][\w_]*)\s*:\s*(.+?)\s*$");
                if (m.Success) roles.Add(new(m.Groups[1].Value, m.Groups[2].Value));
            }

            var text = string.Join("\n", lines);
            var colorspaces = new Dictionary<string, string>();
            // блоки colorspace: имя из "name:", family — последний "family:" перед следующим name
            string? currentName = null, currentFamily = null;
            foreach (var raw in lines)
            {
                var mn = Regex.Match(raw, @"^\s*-?\s*name:\s*(.+?)\s*$");
                if (mn.Success)
                {
                    if (currentName != null) colorspaces[currentName] = currentFamily ?? "";
                    currentName = mn.Groups[1].Value;
                    currentFamily = null;
                    continue;
                }
                var mf = Regex.Match(raw, @"^\s*family:\s*(.+?)\s*$");
                if (mf.Success && currentName != null) currentFamily = mf.Groups[1].Value;
            }
            if (currentName != null) colorspaces[currentName] = currentFamily ?? "";
            return (roles, colorspaces);
        }

        /// <summary>
        /// Проверяет конфиг: критичные роли, дефолты Blender, битые ссылки ролей.
        /// </summary>
        public OcioValidationReport Validate(string ocioPath)
        {
            var report = new OcioValidationReport();
            try
            {
                var (parsedRoles, colorspaces) = Parse(ocioPath);
                report.Roles.AddRange(parsedRoles);
                var cs = new HashSet<string>(colorspaces.Keys);

                if (report.Roles.Count == 0)
                {
                    report.Warnings.Add("no roles section found - is this an OCIO config?");
                    return report;
                }

                foreach (var req in new[] { "reference", "scene_linear" })
                    if (!report.Roles.Any(r => r.Key == req))
                        report.Warnings.Add($"missing required role '{req}'");

                if (!report.Roles.Any(r => r.Key == "default_byte"))
                    report.Warnings.Add("no default_byte: 8-bit images fall back to texture_paint (Blender 5.1+)");
                if (!report.Roles.Any(r => r.Key == "data"))
                    report.Warnings.Add("no data role: is_data textures have no target");

                foreach (var r in report.Roles)
                    if (!cs.Contains(r.Value))
                        report.Warnings.Add($"role {r.Key} -> colorspace '{r.Value}' not found");

                Logger.Log("OCIO",
                    $"Validated '{ocioPath}': {report.Roles.Count} roles, {report.Warnings.Count} warnings",
                    report.Warnings.Count > 0 ? "warn" : "info");
            }
            catch (Exception ex)
            {
                report.Warnings.Add("read failed: " + ex.Message);
                Logger.Log("OCIO", $"Validate failed: {ex.Message}", "warn");
            }
            return report;
        }

        /// <summary>
        /// Собирает вариант конфига для пресета: basePath, в котором блок roles
        /// дополнен/изменён согласно overrides. Оригинальный файл не трогается,
        /// результат пишется в %APPDATA%\FLOMASTER\variants\.
        /// Возвращает путь варианта или null (нет переопределений / нечего применять).
        /// </summary>
        public string? BuildVariant(string basePath, Dictionary<string, string> overrides, string presetName)
        {
            try
            {
                var (baseRoles, colorspaces) = Parse(basePath);
                var cs = new HashSet<string>(colorspaces.Keys);

                // отбрасываем переопределения, ссылающиеся на необъявленные colorspace
                var applied = new Dictionary<string, string>();
                foreach (var (role, requested) in overrides)
                {
                    var target = ResolveColorSpace(cs, requested) ?? requested;
                    if (!cs.Contains(target))
                    {
                        Logger.Log("OCIO", $"Variant '{presetName}': drop {role} -> '{target}' (colorspace not in config)", "warn");
                        continue;
                    }
                    var baseVal = baseRoles.FirstOrDefault(r => r.Key == role).Value;
                    if (baseVal == target) continue; // совпадает с базой - правка не нужна
                    applied[role] = target;
                }
                if (applied.Count == 0) return null;

                string text = File.ReadAllText(basePath);
                string eol = text.Contains("\r\n") ? "\r\n" : "\n";
                var lines = text.Replace("\r\n", "\n").Split('\n').ToList();

                var outLines = new List<string>();
                var inRoles = false;
                var inserted = new HashSet<string>();
                foreach (var raw in lines)
                {
                    var line = raw;
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        if (line.StartsWith("roles:", StringComparison.Ordinal)) inRoles = true;
                        else if (inRoles && !char.IsWhiteSpace(line[0])) inRoles = false;
                    }
                    if (inRoles)
                    {
                        var m = Regex.Match(line, @"^(\s+)([A-Za-z_][\w_]*)\s*:\s*(.+?)\s*$");
                        if (m.Success && applied.TryGetValue(m.Groups[2].Value, out var newVal))
                        {
                            line = $"{m.Groups[1].Value}{m.Groups[2].Value}: {newVal}";
                            inserted.Add(m.Groups[2].Value);
                        }
                    }
                    outLines.Add(line);
                }
                // отсутствующие в базе роли дописываем в конец roles-блока (2 пробела)
                for (int i = outLines.Count - 1; i >= 0; i--)
                {
                    if (outLines[i].StartsWith("roles:", StringComparison.Ordinal))
                    {
                        var missing = applied.Where(kv => !inserted.Contains(kv.Key)).ToList();
                        for (int j = missing.Count - 1; j >= 0; j--)
                            outLines.Insert(i + 1, $"  {missing[j].Key}: {missing[j].Value}");
                        break;
                    }
                }

                var dir = VariantsDir;
                Directory.CreateDirectory(dir);
                var slug = new string(presetName.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
                var content = AbsolutizeSearchPath(string.Join(eol, outLines), Path.GetDirectoryName(Path.GetFullPath(basePath))!);
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)))[..32];
                var variantPath = Path.Combine(dir, $"{slug}-{hash}.ocio");
                WriteIfChanged(variantPath, content, touch: true);
                Logger.Log("OCIO", $"Variant for '{presetName}': {string.Join(", ", applied.Select(kv => $"{kv.Key}->{kv.Value}"))} -> {variantPath}", "info");
                return variantPath;
            }
            catch (Exception ex)
            {
                Logger.Log("OCIO", $"Variant build failed: {ex.Message}", "warn");
                return null;
            }
        }

        /// <summary>Абсолютизирует относительные записи search_path (от каталога baseDir):
        /// копии/варианты конфига живут вне его каталога, и относительные LUT-пути в них
        /// иначе не резолвятся. Абсолютные записи и записи с переменными ($) не трогаются;
        /// текст без search_path возвращается байт-в-байт как есть.</summary>
        public static string AbsolutizeSearchPath(string text, string baseDir)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(baseDir)) return text;
            var lines = text.Replace("\r\n", "\n").Split('\n');
            var changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                var m = Regex.Match(lines[i], @"^search_path\s*:\s*(.*?)\s*$");
                if (!m.Success) continue;
                var value = m.Groups[1].Value.Trim().Trim('"');
                if (value.Length == 0) continue;
                var entries = value.Split(';');
                var rewritten = new List<string>();
                var entryChanged = false;
                foreach (var raw in entries)
                {
                    var entry = raw.Trim();
                    if (entry.Length == 0 || entry.Contains('$') || IsAbsoluteOcioPath(entry))
                    {
                        rewritten.Add(entry);
                        continue;
                    }
                    rewritten.Add((baseDir.TrimEnd('/', '\\') + "/" + entry).Replace('\\', '/'));
                    entryChanged = true;
                }
                if (!entryChanged) continue;
                lines[i] = "search_path: " + string.Join(";", rewritten);
                changed = true;
            }
            return changed ? string.Join(text.Contains("\r\n") ? "\r\n" : "\n", lines) : text;
        }

        private static bool IsAbsoluteOcioPath(string entry) =>
            entry.StartsWith("/") || entry.StartsWith("\\") ||
            (entry.Length > 1 && char.IsLetter(entry[0]) && entry[1] == ':');

        internal static void WriteIfChanged(string path, string text, bool touch = false)
        {
            var key = System.Security.Cryptography.SHA256.HashData(
                Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()));
            using var mutex = new System.Threading.Mutex(false, "FLOMASTER_OCIO_" + Convert.ToHexString(key));
            try
            {
                if (!mutex.WaitOne(TimeSpan.FromSeconds(5))) throw new IOException("OCIO file busy: " + path);
            }
            catch (System.Threading.AbandonedMutexException) { /* Получили блокировку после сбоя другого процесса. */ }
            try
            {
                if (File.Exists(path) && File.ReadAllText(path) == text)
                {
                    if (touch) File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
                    return;
                }
                var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(tmp, text);
                    File.Move(tmp, path, overwrite: true);
                }
                finally { File.Delete(tmp); }
            }
            finally { mutex.ReleaseMutex(); }
        }

        internal static string? ResolveColorSpace(HashSet<string> names, string requested)
        {
            if (names.Contains(requested)) return requested;
            // Blender 5.x использует ACEScg, а ACES 1.2 — acescg.
            var matches = names.Where(n => string.Equals(n, requested, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        private static string VariantsDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FLOMASTER", "variants");

        /// <summary>Удаляет варианты, которые не использовались дольше maxAge. Время файла обновляется при запуске.</summary>
        public static void PruneVariants(TimeSpan maxAge, string? dir = null)
        {
            try
            {
                dir ??= VariantsDir;
                if (!Directory.Exists(dir)) return;
                var deadline = DateTime.Now - maxAge;
                var removed = 0;
                foreach (var file in Directory.GetFiles(dir, "*.ocio"))
                {
                    if (File.GetLastWriteTime(file) >= deadline) continue;
                    try { File.Delete(file); removed++; }
                    catch (Exception ex) { Logger.Log("OCIO", $"Variant prune: {Path.GetFileName(file)}: {ex.Message}", "warn"); }
                }
                if (removed > 0)
                    Logger.Log("OCIO", $"Variants pruned: {removed} older than {maxAge.TotalDays:F0}d", "info");
            }
            catch (Exception ex)
            {
                Logger.Log("OCIO", $"Variant prune failed: {ex.Message}", "warn");
            }
        }
    }
}

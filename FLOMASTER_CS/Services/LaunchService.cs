using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    // OCIO и окружение наследуются независимо. Блок Env раскрывается относительно своего корня.
    public sealed record FileLaunchContext(string File, string? Root, string? EnvRoot, string ProjectEnv, string? OcioRoot, string? OcioName)
    {
        public static FileLaunchContext Resolve(Config config, string file)
        {
            file = Path.GetFullPath(file);
            var env = config.ProjectRootEnv ?? new();
            var ocio = config.ProjectRootOcio ?? new();
            var envRoot = UiHelper.FindDeepestProjectRoot(file, env.Keys);
            var colorRoot = UiHelper.FindDeepestProjectRoot(file, ocio.Keys);
            var root = UiHelper.FindDeepestProjectRoot(file, config.ProjectRoots.Concat(env.Keys).Concat(ocio.Keys));
            return new(file, root, envRoot, envRoot == null ? "" : env[envRoot], colorRoot,
                colorRoot == null ? null : ocio[colorRoot]);
        }

        public string Arguments(Preset preset, string extra = "")
        {
            var args = preset.CombineArgs(extra);
            if (!args.Contains("{file}") && !args.Contains("%FILE%"))
                args = (args + " {file}").TrimStart();
            args = args.Replace("{file}", "%FILE%");
            args = Regex.Replace(args, @"""[^""]*""|%FILE%", m => m.Value == "%FILE%" ? "\"%FILE%\"" : m.Value);
            return LaunchService.ExpandProjectTokens(args, Root, File);
        }

        public string? Launch(ILaunchService launcher, Preset preset, OcioConfig? ocio, bool inject, Profile? profile = null) =>
            launcher.Launch(preset.Exe, preset.Name, ocio, preset.RoleOverrides, Arguments(preset, profile?.Args ?? ""),
                profile?.Env ?? "", inject, Path.GetDirectoryName(File), this);
    }

    public interface ILaunchService
    {
        /// <summary>
        /// Запускает exe с аргументами и OCIO (вариант конфига собирается при переопределениях ролей).
        /// env — «KEY=VALUE» построчно, мержится поверх системного окружения (пусто = не трогать).
        /// nukeInject — per-launch инжект OCIO в Nuke (scope B) вместо env-лока; false = старое поведение.
        /// workingDir — рабочая папка процесса (null — папка exe; файловые запуски ставят папку файла).
        /// Возвращает null при успехе, иначе сообщение об ошибке.
        /// </summary>
        string? Launch(string exePath, string presetName, OcioConfig ocio, Dictionary<string, string> roleOverrides, string args, string env = "", bool nukeInject = true, string? workingDir = null, FileLaunchContext? context = null);
    }

    public class LaunchService : ILaunchService
    {
        private readonly IOcioService _ocio;

        private readonly Action<ProcessStartInfo> _start;
        internal string? LastOcio { get; private set; }
        internal Func<string, bool, OcioDecision>? Decide { get; init; }
        /// <summary>Галочки настроек запуска (у каждой фичи — отключалка); по умолчанию включены.</summary>
        public bool OcioCompatCheck { get; set; } = true;
        public bool PainterOcioOffer { get; set; } = true;
        internal string? AppliedName { get; private set; }
        internal string? LastWarning { get; private set; }

        public LaunchService(IOcioService ocio, Action<ProcessStartInfo>? start = null)
        {
            _ocio = ocio;
            _start = start ?? (psi =>
            {
                using var process = Process.Start(psi) ?? throw new InvalidOperationException("Windows did not start the application.");
                if (process.HasExited && process.ExitCode != 0)
                    throw new InvalidOperationException($"Process exited immediately (code {process.ExitCode}). Check the DCC startup log.");
            });
        }

        public string? Launch(string exePath, string presetName, OcioConfig ocio, Dictionary<string, string> roleOverrides, string args, string env = "", bool nukeInject = true, string? workingDir = null, FileLaunchContext? context = null)
        {
            AppliedName = LastOcio = LastWarning = null;
            if (!File.Exists(exePath)) return $"App not found: {exePath}. Rescan applications or check the installation.";
            try
            {
                if (ocio is { IsNoOcio: false } && !File.Exists(ocio.Path))
                    return $"OCIO '{ocio.Name}' unavailable: {ocio.Path}. Restore the file or select another configuration.";
                var warnings = new List<string>();
                if (OcioCompatCheck && OcioCompatibility.Check(exePath, ocio) is string issue)
                {
                    Logger.Log("OCIO", issue, "warn");
                    var fallback = ConfigManager.FindOcioConfig();
                    var available = File.Exists(fallback) && OcioCompatibility.Format(fallback)?.Major == 1;
                    var choice = Decide?.Invoke(issue, available) ?? OcioDecision.Cancel;
                    if (choice == OcioDecision.UseAces12 && available)
                    {
                        ocio = new OcioConfig { Name = ConfigManager.CanonName, Path = fallback, IsCanon = true };
                        warnings.Add("Using ACES 1.2 for this launch only.");
                    }
                    else if (choice == OcioDecision.Continue) warnings.Add(issue);
                    else return issue + (available ? " Select ACES 1.2 or prefix the CLI command with --use-aces12."
                        : " Select a compatible config. Bundled ACES 1.2 is unavailable.");
                }
                if (ocio is { IsNoOcio: false } && OcioCompatibility.BlenderScene(exePath, context?.File))
                    warnings.Add(OcioCompatibility.BlenderHint);
                var psi = new ProcessStartInfo { FileName = exePath, UseShellExecute = false };
                if (!string.IsNullOrWhiteSpace(args)) psi.Arguments = args;
                // не наследуем CWD FLOMASTER (после автообновления из elevated-PS это System32);
                // файловые запуски передают папку файла
                var dir = workingDir ?? Path.GetDirectoryName(exePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    return $"{presetName}: working folder unavailable: {dir}. Check the drive or share.";
                if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;

                if (context != null) ApplyEnv(psi, context.ProjectEnv, context.EnvRoot, context.File);
                ApplyEnv(psi, env, context?.Root, context?.File);

                // переопределения ролей -> вариант конфига в %APPDATA% (канон не трогается)
                string? variantPath = null;
                if (ocio != null && !ocio.IsNoOcio && !string.IsNullOrEmpty(ocio.Path) && roleOverrides is { Count: > 0 })
                    variantPath = _ocio.BuildVariant(ocio.Path, roleOverrides, presetName);
                _ocio.ApplyOcio(psi, ocio, exePath, variantPath, nukeInject);

                if (PainterOcioOffer && ocio is { IsNoOcio: false } && !string.IsNullOrWhiteSpace(ocio.Path))
                    PainterOcioService.Prepare(psi, context?.File, _ocio);
                var path = string.IsNullOrEmpty(variantPath) ? ocio?.Path : variantPath;
                var mode = nukeInject && NukeOcioService.IsNukeExe(exePath) ? "Nuke native"
                    : exePath.Contains("unreal", StringComparison.OrdinalIgnoreCase) ? "argument" : "environment";
                var report = ocio == null ? (psi.Environment.TryGetValue("OCIO", out var inherited) && !string.IsNullOrEmpty(inherited) ? $"Inherited OCIO\n{inherited}" : "No selection") : ocio.IsNoOcio ? "No OCIO"
                    : $"{ocio.Name} · {mode}{(string.IsNullOrEmpty(variantPath) ? "" : " · variant")}\n{path}";
                if (ocio is { IsNoOcio: false } && roleOverrides is { Count: > 0 } && string.IsNullOrEmpty(variantPath))
                    warnings.Add("Role overrides not applied. Using the base config.");
                if (PainterOcioOffer && ocio is { IsNoOcio: false } && string.Equals(Path.GetFileName(exePath), "Adobe Substance 3D Painter.exe", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Path.GetExtension(context?.File), ".spp", StringComparison.OrdinalIgnoreCase)
                    && !psi.Environment.ContainsKey("FLOMASTER_PAINTER_REQUEST"))
                    warnings.Add("Painter Legacy conversion unavailable. Check OCIO roles and the launcher log.");
                _start(psi);
                AppliedName = ocio?.Name;
                LastOcio = report;
                LastWarning = string.Join(" ", warnings);
                Logger.Log("Launch", $"{presetName} · {report.Replace('\n', ' ')} {LastWarning}", warnings.Count == 0 ? "info" : "warn");
                return null;
            }
            catch (Exception ex)
            {
                var hint = ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                    ? " Check file permissions." : ex is System.ComponentModel.Win32Exception { NativeErrorCode: 193 }
                    ? " Choose a valid Windows executable." : "";
                return $"{presetName} ({exePath}): {ex.Message}{hint}";
            }
        }

        /// <summary>Append-семантика Houdini: «&» в значении = текущее значение переменной
        /// (пустое — схлопывается); несколько «&» заменяются все; без «&» — полная замена.</summary>
        public static string ExpandEnvValue(string value, string? current)
        {
            value ??= "";
            return value.Contains('&') ? value.Replace("&", current ?? "") : value;
        }

        /// <summary>Применение env к ProcessStartInfo ДО запуска (юнит-тестируемо, без процесса):
        /// строки envText поверх унаследованного окружения psi, с &-семантикой.
        /// projectRoot/filePath — контекст для токенов %PROJECT_ROOT%/%FILE%/%FILE_DIR%.</summary>
        public static void ApplyEnv(ProcessStartInfo psi, string envText, string? projectRoot = null, string? filePath = null)
        {
            foreach (var (key, value) in ParseEnv(envText))
            {
                string? current = psi.EnvironmentVariables.ContainsKey(key) ? psi.EnvironmentVariables[key] : null;
                // Подстановки не интерпретируются повторно: путь может содержать & или %FILE%.
                psi.EnvironmentVariables[key] = Expand(value, "%PROJECT_ROOT%|%FILE_DIR%|%FILE%|&", projectRoot, filePath, current);
            }
        }

        /// <summary>Токены shot-контекста: %PROJECT_ROOT% — корень проекта, %FILE% — файл запуска,
        /// %FILE_DIR% — его папка. Без контекста токены раскрываются в пустую строку.</summary>
        public static string ExpandProjectTokens(string text, string? projectRoot, string? filePath) =>
            Expand(text, "%PROJECT_ROOT%|%FILE_DIR%|%FILE%", projectRoot, filePath, null);

        private static string Expand(string text, string pattern, string? projectRoot, string? filePath, string? current)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            return Regex.Replace(text, pattern, m => m.Value switch
            {
                "&" => current ?? "",
                "%PROJECT_ROOT%" => projectRoot ?? "",
                "%FILE_DIR%" => string.IsNullOrEmpty(filePath) ? "" : Path.GetDirectoryName(filePath) ?? "",
                _ => filePath ?? ""
            });
        }

        /// <summary>Разбор «KEY=VALUE» построчно: пустые и битые (без '=') строки пропускаются,
        /// пробелы по краям срезаются, значение может содержать '='.</summary>
        public static List<(string Key, string Value)> ParseEnv(string envText)
        {
            var result = new List<(string Key, string Value)>();
            foreach (var raw in (envText ?? "").Split('\n', '\r'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                result.Add((line[..eq].Trim(), line[(eq + 1)..].Trim()));
            }
            return result;
        }
    }
}

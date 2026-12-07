using System;
using System.IO;
using System.Linq;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    /// <summary>
    /// CLI-режим лаунчера: работает без окна поверх тех же сервисов.
    ///   FLOMASTER.exe --list-profiles
    ///   FLOMASTER.exe --launch "Профиль" [--project "файл"]
    ///   FLOMASTER.exe --open "файл"   (роутинг по расширению + shot-контекст; verb проводника)
    /// Коды возврата: 0 — успех, 2 — не найден профиль/пресет/файл, 1 — ошибка запуска.
    /// </summary>
    public static class CliRunner
    {
        public static int Run(string[] args)
        {
            try
            {
                if (args.Contains("--list-profiles"))
                    return ListProfiles(new ConfigManager().Load());

                var openIdx = Array.IndexOf(args, "--open");
                if (openIdx >= 0 && openIdx + 1 < args.Length)
                    return OpenFile(new ConfigManager().Load(), args[openIdx + 1]);

                var launchIdx = Array.IndexOf(args, "--launch");
                if (launchIdx < 0 || launchIdx + 1 >= args.Length)
                {
                    Console.Error.WriteLine("Usage: FLOMASTER.exe --launch \"Profile\" [--project \"file\"] | --open \"file\" | --list-profiles");
                    return 1;
                }
                var profileName = args[launchIdx + 1];

                var projectIdx = Array.IndexOf(args, "--project");
                var project = projectIdx >= 0 && projectIdx + 1 < args.Length ? args[projectIdx + 1] : null;

                return LaunchProfile(profileName, project);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("CLI error: " + ex.Message);
                return 1;
            }
        }

        private static int ListProfiles(Config config)
        {
            if (config.Profiles.Count == 0)
            {
                Console.WriteLine("No profiles defined.");
                return 0;
            }
            foreach (var p in config.Profiles)
                Console.WriteLine($"{p.Name}\t{p.PresetName}\t{p.OcioName}\t{p.Args}");
            return 0;
        }

        /// <summary>--open: файл из проводника/CLI — роутинг по расширению + shot-контекст проекта
        /// (per-project OCIO, env-блок корня, токены) — тот же путь, что клик в PROJECTS.</summary>
        private static int OpenFile(Config config, string file)
        {
            if (!File.Exists(file))
            {
                Console.Error.WriteLine($"File not found: {file}");
                return 2;
            }
            var preset = ViewModels.MainViewModel.FindPresetForExtension(config.Presets, file);
            if (preset == null)
            {
                Console.Error.WriteLine($"No application for '{Path.GetExtension(file)}' — add one in FLOMASTER (Rescan apps).");
                return 2;
            }

            config.ProjectRootOcio ??= new();
            config.ProjectRootEnv ??= new();
            // самый глубокий корень с настройками (OCIO-оверрайд или env-контекст)
            var root = UiHelper.FindDeepestProjectRoot(file, config.ProjectRoots
                .Concat(config.ProjectRootOcio.Keys).Concat(config.ProjectRootEnv.Keys));

            var ocioName = root != null && config.ProjectRootOcio.TryGetValue(root, out var on) && !string.IsNullOrEmpty(on)
                ? on : config.DefaultOcio;
            OcioConfig ocio;
            if (ocioName == ConfigManager.NoOcioName)
                ocio = new OcioConfig { Name = ConfigManager.NoOcioName, IsNoOcio = true };
            else
            {
                var known = config.OcioConfigs.Concat(ConfigManager.FindBuiltInConfigs()).ToList();
                ocio = known.FirstOrDefault(o => o.Name == ocioName)
                    ?? known.FirstOrDefault(o => o.Name == config.DefaultOcio);
            }

            var env = root != null && config.ProjectRootEnv.TryGetValue(root, out var envText)
                && !string.IsNullOrWhiteSpace(envText)
                ? LaunchService.ExpandProjectTokens(envText, root, file) : "";

            var args = preset.CombineArgs(LaunchService.ExpandProjectTokens($"\"{file}\"", root, file));
            var error = new LaunchService(new OcioService()).Launch(
                preset.Exe, preset.Name, ocio, preset.RoleOverrides, args, env,
                config.NukeOcioInject, Path.GetDirectoryName(file));
            if (error != null)
            {
                Console.Error.WriteLine("Launch failed: " + error);
                return 1;
            }
            Console.WriteLine($"Opened: {Path.GetFileName(file)} -> {preset.Name}");
            return 0;
        }

        private static int LaunchProfile(string profileName, string project)
        {
            var config = new ConfigManager().Load();

            var profile = config.Profiles.FirstOrDefault(p => p.Name == profileName)
                          ?? config.Profiles.FirstOrDefault(p => string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase));
            if (profile == null)
            {
                Console.Error.WriteLine($"Profile '{profileName}' not found. Use --list-profiles.");
                return 2;
            }

            var preset = config.Presets.FirstOrDefault(p => p.Name == profile.PresetName);
            if (preset == null)
            {
                Console.Error.WriteLine($"Preset '{profile.PresetName}' (profile '{profile.Name}') not found.");
                return 2;
            }

            // «NO OCIO» — псевдо-конфиг без OCIO: в config.OcioConfigs его нет, резолвим явно.
            // Встроенные конфиги (ACES 1.3 / 2.0 Studio) не персистятся — имя в профиле/дефолте
            // ищем и среди них, иначе «not found» и запуск без OCIO
            var known = config.OcioConfigs.Concat(ConfigManager.FindBuiltInConfigs()).ToList();
            var ocio = profile.OcioName == ConfigManager.NoOcioName
                ? new OcioConfig { Name = ConfigManager.NoOcioName, IsNoOcio = true }
                : known.FirstOrDefault(o => o.Name == profile.OcioName)
                  ?? known.FirstOrDefault(o => o.Name == config.DefaultOcio);
            if (ocio == null && !string.IsNullOrEmpty(profile.OcioName))
                Console.Error.WriteLine($"OCIO '{profile.OcioName}' not found, launching without OCIO.");

            // вшитые аргументы пресета (NukeX: --nukex) — база, профиль добавляет свои
            var args = preset.CombineArgs(profile.Args);
            if (!string.IsNullOrEmpty(project))
            {
                if (!File.Exists(project))
                {
                    Console.Error.WriteLine($"Project file not found: {project}");
                    return 2;
                }
                args = args.Contains("{file}")
                    ? args.Replace("{file}", $"\"{project}\"")
                    : (string.IsNullOrEmpty(args) ? $"\"{project}\"" : $"{args} \"{project}\"");
            }

            // токены shot-контекста в env профиля: раскрываем, когда известен файл проекта
            var env = profile.Env;
            if (!string.IsNullOrEmpty(project) && !string.IsNullOrEmpty(env))
                env = LaunchService.ExpandProjectTokens(env,
                    UiHelper.FindDeepestProjectRoot(project, config.ProjectRoots), project);

            var error = new LaunchService(new OcioService())
                .Launch(preset.Exe, preset.Name, ocio, preset.RoleOverrides, args, env, config.NukeOcioInject);
            if (error != null)
            {
                Console.Error.WriteLine("Launch failed: " + error);
                return 1;
            }

            Console.WriteLine($"Launched: {preset.Name} (profile '{profile.Name}') OCIO='{ocio?.Name ?? "-"}' args='{args}'");
            Logger.Log("CLI", $"Launched profile '{profile.Name}': {preset.Name}, OCIO '{ocio?.Name ?? "-"}', args '{args}'", "info");
            return 0;
        }
    }
}

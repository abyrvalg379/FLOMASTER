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

                var choice = args.FirstOrDefault() switch
                {
                    "--use-aces12" => OcioDecision.UseAces12,
                    "--allow-incompatible-ocio" => OcioDecision.Continue,
                    _ => OcioDecision.Cancel
                };
                var settings = new ConfigManager().Load(); // галочки настроек запуска действуют и в CLI
                var launcher = new LaunchService(new OcioService())
                {
                    Decide = (warning, _) => { Console.Error.WriteLine(warning); return choice; },
                    OcioCompatCheck = settings.OcioCompatEnabled,
                    PainterOcioOffer = settings.PainterOcioOfferEnabled
                };
                var openIdx = Array.IndexOf(args, "--open");
                if (openIdx >= 0 && openIdx + 1 < args.Length)
                    return OpenFile(new ConfigManager().Load(), args[openIdx + 1], launcher);

                var launchIdx = Array.IndexOf(args, "--launch");
                if (launchIdx < 0 || launchIdx + 1 >= args.Length)
                {
                    Console.Error.WriteLine("Usage: FLOMASTER.exe [--use-aces12] --launch \"Profile\" [--project \"file\"] | --open \"file\" | --list-profiles");
                    return 1;
                }
                var profileName = args[launchIdx + 1];

                var projectIdx = Array.IndexOf(args, "--project");
                var project = projectIdx >= 0 && projectIdx + 1 < args.Length ? args[projectIdx + 1] : null;

                return LaunchProfile(profileName, project, launcher);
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
        private static int OpenFile(Config config, string file, LaunchService launcher)
        {
            if (!File.Exists(file))
            {
                Console.Error.WriteLine($"File not found: {file}");
                return 2;
            }
            var preset = ProjectCatalog.FindPresetForExtension(config.Presets, file);
            if (preset == null)
            {
                Console.Error.WriteLine($"No application for '{Path.GetExtension(file)}' — add one in FLOMASTER (Rescan apps).");
                return 2;
            }

            var context = FileLaunchContext.Resolve(config, file);
            var ocio = ResolveOcio(config, context.OcioName);
            var error = context.Launch(launcher, preset, ocio, config.NukeOcioInject);
            if (error != null)
            {
                Console.Error.WriteLine("Launch failed: " + error);
                return 1;
            }
            Console.WriteLine($"Opened: {Path.GetFileName(file)} -> {preset.Name}");
            return 0;
        }

        private static OcioConfig? ResolveOcio(Config config, string? name)
        {
            var known = config.OcioConfigs.Concat(ConfigManager.FindBuiltInConfigs()).ToList();
            OcioConfig? Find(string? key) => string.IsNullOrEmpty(key) ? null : key == ConfigManager.NoOcioName
                ? new OcioConfig { Name = key, IsNoOcio = true }
                : known.FirstOrDefault(o => o.Name == key);
            var key = string.IsNullOrEmpty(name) ? config.DefaultOcio : name;
            if (string.IsNullOrEmpty(key)) return null;
            return Find(key) ?? throw new InvalidOperationException($"OCIO '{key}' not found. Select a configuration or No OCIO.");
        }

        private static int LaunchProfile(string profileName, string project, LaunchService launcher)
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

            if (!string.IsNullOrEmpty(project) && !File.Exists(project))
            {
                Console.Error.WriteLine($"Project file not found: {project}");
                return 2;
            }
            var context = string.IsNullOrEmpty(project) ? null : FileLaunchContext.Resolve(config, project);
            var ocio = ResolveOcio(config, string.IsNullOrEmpty(context?.OcioName) ? profile.OcioName : context.OcioName);
            var args = context?.Arguments(preset, profile.Args) ?? preset.CombineArgs(profile.Args);
            var error = context != null
                ? context.Launch(launcher, preset, ocio, config.NukeOcioInject, profile)
                : launcher.Launch(preset.Exe, preset.Name, ocio, preset.RoleOverrides, args, profile.Env, config.NukeOcioInject);
            if (error != null)
            {
                Console.Error.WriteLine("Launch failed: " + error);
                return 1;
            }

            Console.WriteLine($"Launched: {preset.Name} (profile '{profile.Name}') OCIO='{launcher.AppliedName ?? "-"}' args='{args}'");
            Logger.Log("CLI", $"Launched profile '{profile.Name}': {preset.Name}, OCIO '{launcher.AppliedName ?? "-"}', args '{args}'", "info");
            return 0;
        }
    }
}

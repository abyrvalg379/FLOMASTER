using System.Collections.Generic;
using System.Linq;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    internal static class SettingsTransfer
    {
        public static List<Profile> ExportProfiles(IEnumerable<Profile> profiles) =>
            // Не расширяем автоматический экспорт на содержимое локальных переменных.
            profiles.Select(p => new Profile
            {
                Name = p.Name, PresetName = p.PresetName, OcioName = p.OcioName, Args = p.Args
            }).ToList();

        public static (int added, int updated, int rootsAdded) MergeProfilesAndRoots(Config config, SettingsExport export)
        {
            int overwritten = 0, added = 0;
            foreach (var p in export.Profiles ?? new List<Profile>())
            {
                var existing = config.Profiles.FirstOrDefault(x => x.Name == p.Name);
                if (existing != null)
                {
                    existing.PresetName = p.PresetName;
                    existing.OcioName = p.OcioName;
                    existing.Args = p.Args;
                    // Старые экспорты содержали пустое Env даже у настроенного профиля.
                    if (!string.IsNullOrWhiteSpace(p.Env)) existing.Env = p.Env;
                    overwritten++;
                }
                else
                {
                    config.Profiles.Add(new Profile
                    {
                        Name = p.Name, PresetName = p.PresetName, OcioName = p.OcioName, Args = p.Args, Env = p.Env
                    });
                    added++;
                }
            }

            int rootsAdded = 0;
            foreach (var root in export.ProjectRoots ?? new List<string>())
                if (!config.ProjectRoots.Contains(root))
                {
                    config.ProjectRoots.Add(root);
                    rootsAdded++;
                }
            return (added, overwritten, rootsAdded);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Shell;

namespace FLOMASTER.Services
{
    /// <summary>
    /// Jumplist таскбара (ICustomDestinationList, Windows 7+): на ярлыке FLOMASTER — категории
    /// Projects (пины + recent) и Profiles, запуск через CLI (--open / --launch — трей-инстанс
    /// не трогается, CLI-инстанс открывает файл и выходит). Списки кешируются ОС; обновляются
    /// при старте и при смене корней/профилей. Jumplist — косметика ОС: любая ошибка тихо
    /// гасится в лог, на работу лаунчера не влияет.
    /// </summary>
    public static class JumpListService
    {
        private const int MaxItems = 8;

        internal static List<(string Title, string Arguments)> AvailableProjects(
            IEnumerable<string> pinned, IEnumerable<string> recent, Func<string, bool> exists)
        {
            var paths = pinned.Concat(recent).Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase).Where(exists).Take(MaxItems);
            return BuildItems(paths.Select(p => (System.IO.Path.GetFileName(p), p)),
                Array.Empty<(string, string)>(), Array.Empty<string>());
        }

        /// <summary>Сборка пунктов (чистая — юнит-тестируемая): «заголовок|аргументы».</summary>
        public static List<(string Title, string Arguments)> BuildItems(
            IEnumerable<(string Title, string Path)> pinned,
            IEnumerable<(string Title, string Path)> recent,
            IEnumerable<string> profileNames)
        {
            var items = new List<(string, string)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (title, path) in pinned.Concat(recent))
            {
                if (items.Count >= MaxItems) break;
                if (string.IsNullOrEmpty(path) || !seen.Add(path)) continue;
                items.Add((title, $"--open \"{path}\""));
            }
            foreach (var name in profileNames)
            {
                if (items.Count >= MaxItems) break;
                if (string.IsNullOrWhiteSpace(name)) continue;
                items.Add((name, $"--launch \"{name}\""));
            }
            return items;
        }

        /// <summary>Обновить jumplist (категории Projects + Profiles). Никогда не бросает.</summary>
        public static void Update(string exePath, List<(string Title, string Arguments)> projects,
            List<(string Title, string Arguments)> profiles)
        {
            if (string.IsNullOrWhiteSpace(exePath) || System.Windows.Application.Current is not App app)
                return;
            try
            {
                if (!app.Dispatcher.CheckAccess())
                {
                    app.Dispatcher.BeginInvoke(new Action(() => Update(exePath, projects, profiles)));
                    return;
                }

                // WPF binds the list to the current process and writes the shell link title.
                var list = new JumpList();
                foreach (var item in projects)
                    list.JumpItems.Add(CreateTask(exePath, "Projects", item));
                foreach (var item in profiles)
                    list.JumpItems.Add(CreateTask(exePath, "Profiles", item));

                var rejected = 0;
                list.JumpItemsRejected += (_, e) =>
                {
                    rejected += e.RejectedItems.Count;
                    Logger.Log("JumpList", $"rejected: {string.Join(", ", e.RejectionReasons)}", "warn");
                };
                list.Apply();
                if (rejected == 0 && list.JumpItems.Count == projects.Count + profiles.Count)
                    Logger.Log("JumpList", $"updated: {projects.Count} projects, {profiles.Count} profiles", "info");
            }
            catch (Exception ex)
            {
                Logger.Log("JumpList", $"update failed: {ex.Message}", "warn");
            }
        }

        internal static JumpTask CreateTask(string exePath, string category, (string Title, string Arguments) item)
            => new JumpTask
            {
                Title = item.Title,
                CustomCategory = category,
                ApplicationPath = exePath,
                IconResourcePath = exePath,
                Arguments = item.Arguments
            };
    }
}

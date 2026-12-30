using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    internal sealed class ProjectCatalog
    {
        private readonly ProjectFileIndex _projectIndex = new();
        public void Invalidate() => _projectIndex.Invalidate();

        public async Task<ProjectFileInfo[]> GetProjectFilesAsync(string root, string filter, string mode, int offset)
        {
            var snapshot = await _projectIndex.GetAsync(root, filter).ConfigureAwait(false);
            if (snapshot.Length < 2) return snapshot;
            return await Task.Run(() =>
            {
                var files = snapshot.ToDictionary(f => f.Path, StringComparer.Ordinal);
                var paths = files.Keys.ToList();
                SortProjectFiles(paths, mode, offset, path => files[path].ModifiedUtc);
                return paths.Select(p => files[p]).ToArray();
            }).ConfigureAwait(false);
        }

        // расширение -> маркер семейства приложений (ищем в имени пресета и пути exe)
        private static readonly Dictionary<string, string> ExtToAppFamily = new()
        {
            [".blend"] = "blender",
            [".spp"] = "painter",
            [".ma"] = "maya",
            [".mb"] = "maya",
            [".hip"] = "houdini",
            [".hiplc"] = "houdini",
            [".hipnc"] = "houdini",
            [".nk"] = "nuke",
        };

        /// <summary>
        /// Подбирает пресет под расширение файла (прощёлка .spp не уедет в блендер).
        /// Ищем маркер семейства в имени пресета и пути exe. Нет кандидата — null.
        /// </summary>
        public static Preset FindPresetForExtension(IEnumerable<Preset> presets, string file)
        {
            var ext = Path.GetExtension(file ?? "").ToLowerInvariant();
            if (!ExtToAppFamily.TryGetValue(ext, out var family)) return null;
            return presets.FirstOrDefault(p =>
            {
                var exe = (p.Exe ?? "").ToLowerInvariant();
                var name = (p.Name ?? "").ToLowerInvariant();
                return family == "painter"
                    ? exe.Contains("painter") || exe.Contains("substance") || name.Contains("substance")
                    : exe.Contains(family) || name.Contains(family);
            });
        }

        /// <summary>Сортировка списка проектов: name — по имени файла (не по полному пути:
        /// путь ставил порядок папок выше имён — «идут чёрт знает как»), date — свежие сверху,
        /// app — группы по семейству DCC (blender/maya/houdini/nuke/painter, прочее в конец).
        /// appOffset — циклическая ротация семейств вправо (повторный клик по Apps):
        /// offset 1 ставит painter наверх, 2 — nuke, и т.д.; «прочее» в цикле не участвует.</summary>
        public static void SortProjectFiles(List<string> files, string mode, int appOffset = 0, Func<string, DateTime>? modified = null)
        {
            switch (mode)
            {
                case "date":
                    var times = new Dictionary<string, DateTime>(files.Count, StringComparer.Ordinal);
                    modified ??= SafeMTimeUtc;
                    foreach (var file in files)
                        if (!times.ContainsKey(file)) times.Add(file, modified(file));
                    files.Sort((a, b) =>
                    {
                        int c = times[b].CompareTo(times[a]); // свежие сверху
                        if (c != 0) return c;
                        c = string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
                        return c != 0 ? c : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    });
                    break;
                case "app":
                {
                    // цикл только по семействам, ПРЕДСТАВЛЕННЫМ в списке: иначе клики
                    // вращали пустые места и порядок менялся «через раз»
                    var ranks = BuildAppRanks(files, appOffset);
                    int Rank(string f) =>
                        ExtToAppFamily.TryGetValue(Path.GetExtension(f).ToLowerInvariant(), out var fam)
                            ? ranks[fam]
                            : ranks["other"];
                    files.Sort((a, b) =>
                    {
                        int c = Rank(a).CompareTo(Rank(b));
                        if (c != 0) return c;
                        c = string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
                        return c != 0 ? c : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    });
                    break;
                }
                default: // name
                    files.Sort((a, b) =>
                    {
                        int c = string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
                        return c != 0 ? c : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    });
                    break;
            }
        }

        private static DateTime SafeMTimeUtc(string file)
        {
            try { return File.GetLastWriteTimeUtc(file); } catch { return DateTime.MinValue; }
        }

        /// <summary>Ранги семейств для APP-сортировки. В цикле участвуют только семейства,
        /// представленные в списке (в каноническом порядке blender→maya→houdini→nuke→painter):
        /// папка с двумя семействами переворачивается КАЖДЫМ кликом, а не 1-м и 5-м.
        /// Цикл вправо: offset 1 ставит последнее присутствующее семейство наверху.
        /// «Прочее» всегда в конце, в цикле не участвует.</summary>
        private static Dictionary<string, int> BuildAppRanks(List<string> files, int appOffset)
        {
            var canonical = new[] { "blender", "maya", "houdini", "nuke", "painter" };
            var present = new HashSet<string>();
            foreach (var f in files)
                if (ExtToAppFamily.TryGetValue(Path.GetExtension(f).ToLowerInvariant(), out var fam))
                    present.Add(fam);

            var ordered = new List<string>();
            foreach (var fam in canonical)
                if (present.Contains(fam)) ordered.Add(fam);

            var ranks = new Dictionary<string, int>();
            // цикл вправо: смещение растёт вместе с каноническим индексом —
            // offset 1 ставит последнее присутствующее семейство (painter) на позицию 0
            for (int i = 0; i < ordered.Count; i++)
                ranks[ordered[i]] = (i + appOffset) % ordered.Count;
            ranks["other"] = int.MaxValue;
            return ranks;
        }

    }
}

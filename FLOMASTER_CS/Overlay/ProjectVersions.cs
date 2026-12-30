using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FLOMASTER.Services;

namespace FLOMASTER
{
    internal sealed record ProjectRow(string File, string? Key, string Label, bool IsMain, bool IsMember, bool Expanded);

    internal static class ProjectVersions
    {
        public static IEnumerable<ProjectRow> Rows(IEnumerable<string> paths, IEnumerable<string> pinned,
            ISet<string> expanded, bool flat)
        {
            var pins = pinned.Distinct().ToList();
            var files = UiHelper.PinnedFirst(paths.ToList(), pins);
            // группы версий: стем без _vNNN + расширение; только семейства из ≥2 файлов
            var byKey = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (!flat)
            {
                foreach (var f in files)
                {
                    var k = UiHelper.VersionGroupKey(Path.GetFileName(f));
                    if (k == null) continue;
                    if (!byKey.TryGetValue(k, out var list)) byKey[k] = list = new List<string>();
                    list.Add(f);
                }
            }

            // позиция группы = позиция её основной версии (запиненная — основная и едет
            // вверх PinnedFirst'ом; иначе — максимальный номер _vNNN, не дата)
            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                var key = flat ? null : UiHelper.VersionGroupKey(Path.GetFileName(f));
                if (key != null && byKey[key].Count >= 2)
                {
                    if (!emitted.Add(key)) continue; // члены размещаются под основной строкой
                    var members = byKey[key];
                    var main = members.FirstOrDefault(m => pins.Contains(m))
                        ?? members.OrderByDescending(m => UiHelper.VersionNumber(Path.GetFileName(m))).First();
                    var others = members.Where(m => !string.Equals(m, main, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(m => UiHelper.VersionNumber(Path.GetFileName(m)))
                        .ToList();
                    bool exp = expanded.Contains(key);
                    yield return new ProjectRow(main, key, $"(+{others.Count})", IsMain: true, IsMember: false, Expanded: exp);
                    foreach (var o in others)
                        yield return new ProjectRow(o, key, "", IsMain: false, IsMember: true, Expanded: exp);
                    continue;
                }
                yield return new ProjectRow(f, null, "", IsMain: false, IsMember: false, Expanded: false);
            }
        }
    }
}

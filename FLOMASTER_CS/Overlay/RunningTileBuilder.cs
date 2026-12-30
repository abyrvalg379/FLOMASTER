using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using FLOMASTER.Models;
using FLOMASTER.Services;
using OverlayTile = FLOMASTER.OverlayWindow.OverlayTile;

namespace FLOMASTER
{
    internal static class RunningTileBuilder
    {
        public static List<OverlayTile> Build(IReadOnlyList<RunningInstance> instances,
            IEnumerable<OverlayTile> current, IEnumerable<OverlayTile> apps, bool expanded)
        {
            var next = new List<OverlayTile>();
            var existing = current.Where(t => t.Payload is RunningInstance)
                .ToDictionary(t => ((RunningInstance)t.Payload!).Pid);
            foreach (var group in instances.GroupBy(p => (p.Exe, p.Name)))
            {
                var icon = apps.FirstOrDefault(t => t.Payload is Preset p && p.Exe == group.Key.Exe)?.Icon;
                if (!expanded && group.Count() > 1)
                {
                    var members = group.ToArray();
                    var old = current.FirstOrDefault(t => t.Payload is RunningInstance[] items &&
                        items.Length == members.Length && items.Zip(members).All(pair =>
                            pair.First.Pid == pair.Second.Pid && pair.First.Started == pair.Second.Started &&
                            pair.First.Name == pair.Second.Name && pair.First.Exe == pair.Second.Exe));
                    next.Add(old ?? new OverlayTile
                    {
                        Title = UiHelper.RunningGroupLabel(group.Key.Name, members.Length),
                        Subtitle = "click to show instances",
                        Icon = icon,
                        IsGroupHeader = true,
                        Payload = members
                    });
                    continue;
                }

                foreach (var item in group)
                {
                    var title = string.IsNullOrEmpty(item.Title) ? item.Name : item.Title;
                    if (existing.TryGetValue(item.Pid, out var tile) && tile.Payload is RunningInstance oldItem &&
                        oldItem.Started == item.Started && oldItem.Name == item.Name && oldItem.Exe == item.Exe)
                    {
                        tile.Payload = item;
                        tile.Subtitle = $"{title} — pid {item.Pid}";
                        next.Add(tile);
                        continue;
                    }
                    next.Add(new OverlayTile
                    {
                        Title = item.Name,
                        Subtitle = $"{title} — pid {item.Pid}",
                        Icon = icon,
                        Payload = item
                    });
                }
            }

            if (expanded && instances.Count > 0)
                next.Add(current.FirstOrDefault(t => t.IsCollapseChip) ?? new OverlayTile
                {
                    Title = "‹ collapse", IsCollapseChip = true, Subtitle = "back to grouped view"
                });
            return next;
        }
    }
}

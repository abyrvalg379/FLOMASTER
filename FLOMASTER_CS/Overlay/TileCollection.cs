using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using FLOMASTER.Models;
using FLOMASTER.Services;
using OverlayTile = FLOMASTER.OverlayWindow.OverlayTile;

namespace FLOMASTER
{
    internal static class TileCollection
    {
        public static void Reconcile(ObservableCollection<OverlayTile> tiles, List<OverlayTile> next)
        {
            if (tiles.SequenceEqual(next)) return;
            // Не сбрасываем коллекцию: фокус и контейнеры неизменившихся кнопок сохраняются.
            var keep = next.ToHashSet();
            var previous = tiles.ToHashSet();
            for (int i = tiles.Count - 1; i >= 0; --i)
                if (!keep.Contains(tiles[i])) tiles.RemoveAt(i);
            for (int i = 0; i < next.Count; ++i)
            {
                if (i < tiles.Count && tiles[i] == next[i]) continue;
                int oldIndex = previous.Contains(next[i]) ? tiles.IndexOf(next[i]) : -1;
                if (oldIndex < 0) tiles.Insert(i, next[i]);
                else tiles.Move(oldIndex, i);
            }
        }
    }
}

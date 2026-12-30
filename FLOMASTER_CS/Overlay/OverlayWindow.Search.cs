using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;

namespace FLOMASTER
{
    public partial class OverlayWindow
    {
        // ---- Поиск: фильтрует плитки всех колонок (через Visibility — без пересборки контейнеров) ----

        private void ApplySearchFilter(string query)
        {
            var q = query;

            ApplyTileFilter(AppTiles, q);
            ApplyTileFilter(ProfileTiles, q);
            ApplyTileFilter(ProjectFileTiles, q);
            ApplyTileFilter(RecentTiles, q);

            if (q == "")
            {
                // без запроса — эталонная видимость секций (по наличию данных) + аккордеон Narrow;
                // Restore — заголовки могли залипнуть Collapsed от фильтра (гонка «очистка → ресайз»)
                RestoreSectionHeaders();
                UpdateSectionVisibility();
                AppsSection.Visibility = Visibility.Visible;
                RolesSection.Visibility = Visibility.Visible;
                SearchHint.Visibility = Visibility.Visible;
                ApplyAccordion();
                return;
            }

            // с запросом — секции без совпадений схлопываются ЦЕЛИКОМ: заголовки вместе с
            // aux-строками (сорт-чипы, Clear, «+») и рамками; empty-state при поиске не показываем
            SearchHint.Visibility = Visibility.Collapsed;
            SetSectionVisible(AppsHeader, VisibleCount(AppTiles) > 0, AppsList);
            SetSectionVisible(ProfilesHeader, VisibleCount(ProfileTiles) > 0, ProfilesList);
            SetSectionVisible(ProjectsHeader, VisibleCount(ProjectFileTiles) > 0, RootsList, ProjectFilesFrame);
            SetSectionVisible(RecentHeader, VisibleCount(RecentTiles) > 0, RecentFrame);
            AppsEmpty.Visibility = Visibility.Collapsed;
            ProfilesEmpty.Visibility = Visibility.Collapsed;
            ProjectsEmpty.Visibility = Visibility.Collapsed;
            RecentEmpty.Visibility = Visibility.Collapsed;
            RolesHeader.Visibility = Visibility.Collapsed;
            RolesBody.Visibility = Visibility.Collapsed;
            ApplyAccordion(); // при поиске — плоский вид секций (без аккордеон-заголовков)
        }

        /// <summary>Секция без совпадений гасится вся: заголовок, рамки/списки и empty-подписи.</summary>
        private static void SetSectionVisible(UIElement header, bool visible, params UIElement[] content)
        {
            header.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            foreach (var el in content)
                el.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private static void ApplyTileFilter(ObservableCollection<OverlayTile> tiles, string q)
        {
            foreach (var t in tiles)
                t.TileVisibility = q == "" ||
                    t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    (t.FullPath?.Contains(q, StringComparison.OrdinalIgnoreCase) == true)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        /// <summary>Видимые плитки — по TileVisibility (фильтр живёт в плитках, не в CollectionView).</summary>
        private static int VisibleCount(ObservableCollection<OverlayTile> collection) =>
            collection.Count(t => t.TileVisibility == Visibility.Visible);

        /// <summary>«Перестроил → перепримени»: ребилды строк дёргают его, чтобы активный
        /// поисковый фильтр не терялся. Guard — против петли с UpdateSectionVisibility.</summary>
        private bool _searchReapplyLock;

        private void ReapplySearchFilter()
        {
            if (_searchReapplyLock) return;
            if (SearchBox.Text.Trim().Length == 0) return; // без фильтра переприменять нечего
            _searchReapplyLock = true;
            try { ApplySearchFilter(SearchBox.Text.Trim()); }
            finally { _searchReapplyLock = false; }
        }

        private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            // placeholder гаснет сразу, фильтр — с дебаунсом (таймер перезапускается на каждое нажатие)
            SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            _searchDebounce.Stop();
            if (string.IsNullOrWhiteSpace(SearchBox.Text)) ApplySearchFilter("");
            else _searchDebounce.Start();
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;

            _searchDebounce.Stop();
            ApplySearchFilter(SearchBox.Text.Trim());
            var q = SearchBox.Text.Trim().ToLowerInvariant();
            _vm.PushSearchHistory(SearchBox.Text); // Enter — зафиксировать запрос в истории

            // первый видимый кандидат: приложение -> профиль -> файл проекта -> recent
            foreach (var collection in new[] { AppTiles, ProfileTiles, ProjectFileTiles, RecentTiles })
            {
                var view = CollectionViewSource.GetDefaultView(collection);
                var first = view?.Cast<OverlayTile>().FirstOrDefault(t => t.TileVisibility == Visibility.Visible);
                if (first == null) continue;

                switch (first.Payload)
                {
                    case Preset preset:
                        _vm.SelectedPreset = preset;
                        _vm.LaunchCommand.Execute(null);
                        break;
                    case Profile profile:
                        if (!_vm.TryApplyProfile(profile)) return;
                        _vm.LaunchCommand.Execute(null);
                        break;
                    case string file:
                        _vm.OpenProjectFile(file);
                        break;
                }
                if (_vm.LastLaunchSucceeded) Close();
                return;
            }
            e.Handled = true;
        }

        // ---- Клик по плитке/строке/роли/чипу ----

        private void Tile_Click(object sender, RoutedEventArgs e)
        {
            if (_tileDragMoved) { _tileDragMoved = false; return; } // отпускание после перетаскивания — не запуск
            if (sender is not FrameworkElement { DataContext: OverlayTile tile }) return;

            switch (tile.Payload)
            {
                case Preset preset:
                    _vm.SelectedPreset = preset;
                    _vm.LaunchCommand.Execute(null);
                    break;
                case Profile profile:
                    if (!_vm.TryApplyProfile(profile)) return;
                    _vm.LaunchCommand.Execute(null);
                    break;
                case string file:
                    _vm.OpenProjectFile(file);
                    break;
            }
            if (_vm.LastLaunchSucceeded) Close();
        }

        /// <summary>Клавиатурный лаунч: цифра 1–9 запускает N-ю видимую плитку приложений.</summary>
        private void LaunchVisibleTile(int index)
        {
            var visible = AppTiles.Where(t => t.TileVisibility == Visibility.Visible).ToList();
            if (index < 0 || index >= visible.Count) return;
            if (visible[index].Payload is Preset preset)
            {
                _vm.SelectedPreset = preset;
                _vm.LaunchCommand.Execute(null);
                if (_vm.LastLaunchSucceeded) Close();
            }
        }

        // ---- Клавиатурная навигация: стрелки по видимым плиткам ----

        private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
        {
            if (parent == null) return null;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T match) return match;
                var deeper = FindVisualChild<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private Button? TileButtonFor(ItemsControl control, OverlayTile tile)
        {
            if (control?.ItemContainerGenerator.ContainerFromItem(tile) is System.Windows.Controls.ContentPresenter cp)
                return FindVisualChild<Button>(cp);
            return null;
        }

        /// <summary>Видимые плитки-кнопки в порядке чтения: running → apps → profiles → files → recent.</summary>
        private List<Button> NavButtons()
        {
            var result = new List<Button>();
            var pairs = new (ObservableCollection<OverlayTile> Items, ItemsControl? Host)[]
            {
                (RunningTiles, RunningList),
                (AppTiles, AppsList),
                (ProfileTiles, ProfilesList),
                (ProjectFileTiles, ProjectFilesList),
                (RecentTiles, RecentList)
            };
            foreach (var (items, host) in pairs)
            {
                if (host == null || host.Visibility != Visibility.Visible) continue;
                foreach (var tile in items)
                {
                    if (tile.TileVisibility != Visibility.Visible) continue;
                    if (TileButtonFor(host, tile) is { } b && b.Visibility == Visibility.Visible)
                        result.Add(b);
                }
            }
            return result;
        }

        private void MoveNavFocus(bool down)
        {
            var buttons = NavButtons();
            if (buttons.Count == 0) return;

            var current = Keyboard.FocusedElement as Button;
            int idx = current != null ? buttons.IndexOf(current) : -1;
            if (idx < 0)
            {
                if (down) { buttons[0].Focus(); buttons[0].BringIntoView(); }
                else SearchBox.Focus();
                return;
            }

            int next = idx + (down ? 1 : -1);
            if (next < 0) { SearchBox.Focus(); return; }
            if (next >= buttons.Count) return;
            buttons[next].Focus();
            buttons[next].BringIntoView();
        }
    }
}

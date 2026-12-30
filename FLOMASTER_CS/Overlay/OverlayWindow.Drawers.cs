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
        // ---- Появление шторок: выезд + fade, уход мгновенный. ----
        // Уважает «Launcher animation» (BEHAVIOUR): галка выключена — появляются как раньше.

        /// <summary>Показать шторку с анимацией: сдвиг из (fromX, fromY) в ноль + fade 150мс, ease-out 200мс.
        /// alreadyVisible — для элементов с биндингом видимости (явный Set убил бы биндинг).</summary>
        private void AnimateDrawerIn(FrameworkElement el, double fromX, double fromY, bool alreadyVisible = false)
        {
            if (!alreadyVisible) el.Visibility = Visibility.Visible;
            if (!_vm.AnimationEnabled) return;

            var ease = new System.Windows.Media.Animation.CubicEase
                { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            var tt = new System.Windows.Media.TranslateTransform(fromX, fromY);
            el.RenderTransform = tt;
            var slideX = new System.Windows.Media.Animation.DoubleAnimation(fromX, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
            var slideY = new System.Windows.Media.Animation.DoubleAnimation(fromY, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150));
            tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, slideX);
            tt.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slideY);
            el.BeginAnimation(OpacityProperty, fade);
            // самый долгий таймлайн гасит HoldEnd-хвосты: базовые Opacity=1, transform=null
            slideX.Completed += (_, _) =>
            {
                el.BeginAnimation(OpacityProperty, null);
                el.RenderTransform = null;
            };
        }

        private void UpdatePanelClose_Click(object sender, RoutedEventArgs e) => _vm.CloseUpdateNotes();

        private void RoleRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OcioRoleRow row }) return;
            if (_vm.SelectedOcio == null || _vm.SelectedOcio.IsNoOcio) return; // пикать нечего — конфига нет

            // повторный клик по той же роли схлопывает шторку
            if (_expandedRole == row && RoleDrawer.Visibility == Visibility.Visible)
            {
                CollapseRoleDrawer();
                return;
            }

            LogDrawer.Visibility = Visibility.Collapsed; // шторки взаимно исключают друг друга
            BrowserDrawer.Visibility = Visibility.Collapsed;
            _vm.CloseUpdateNotes();
            _expandedRole = row;
            RoleDrawerTitle.Text = $"ROLE: {row.RoleName}";
            RoleDrawerSearch.Text = "";
            _roleColorspaces = _vm.GetColorspaces()
                .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            RebuildRoleDrawerList("");
            AnimateDrawerIn(RoleDrawer, 480, 0); // выезд справа
            RoleDrawerSearch.Focus();
        }

        private OcioRoleRow? _expandedRole;
        private List<KeyValuePair<string, string>> _roleColorspaces = new();

        /// <summary>Раскрытые семейства живут между перестройками списка.</summary>
        private readonly HashSet<string> _expandedFamilies = new();

        private void RebuildRoleDrawerList(string filter)
        {
            var f = filter.Trim().ToLowerInvariant();
            RoleDrawerList.Items.Clear();
            RoleDrawerList.Items.Add(new RolePickerItem { Name = "(config default)", IsDefault = true });

            if (f != "")
            {
                // поиск: плоский список совпадений
                foreach (var kv in _roleColorspaces)
                {
                    if (!kv.Key.ToLowerInvariant().Contains(f)) continue;
                    RoleDrawerList.Items.Add(new RolePickerItem { Name = kv.Key, Family = kv.Value });
                }
                return;
            }

            // без поиска: дерево по family
            foreach (var g in _roleColorspaces
                .GroupBy(kv => string.IsNullOrEmpty(kv.Value) ? "(other)" : kv.Value)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var node = new RoleFamilyGroup { Family = g.Key, IsExpanded = _expandedFamilies.Contains(g.Key) };
                foreach (var kv in g.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
                    node.Items.Add(new RolePickerItem { Name = kv.Key });
                RoleDrawerList.Items.Add(node);
            }
        }

        private void RoleFamilyHeader_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: RoleFamilyGroup group }) return;
            group.IsExpanded = !group.IsExpanded;
            if (group.IsExpanded) _expandedFamilies.Add(group.Family);
            else _expandedFamilies.Remove(group.Family);
        }

        private void RoleDrawerSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            RebuildRoleDrawerList(RoleDrawerSearch.Text);
        }

        private void RolePickItem_Click(object sender, RoutedEventArgs e)
        {
            if (_expandedRole == null) return;
            if (sender is FrameworkElement { Tag: RolePickerItem item })
                _vm.ApplyRolePick(_expandedRole, item.IsDefault ? null : item.Name);
            CollapseRoleDrawer();
        }

        private void RoleDrawerClose_Click(object sender, RoutedEventArgs e) => CollapseRoleDrawer();

        private void CollapseRoleDrawer()
        {
            _expandedRole = null;
            RoleDrawer.Visibility = Visibility.Collapsed;
        }

        // ---- Шторка-браузер: поиск проектных папок, которых нет в PROJECTS ----

        private List<FolderEntry> _browserEntries = new();  // текущий уровень без фильтров
        private string? _browserDir;                        // null = стартовый экран дисков
        private bool _browserOnlyProjects;
        private int _browserScanGeneration;                 // гонки: быстрый уход с уровня отменяет его скан

        /// <summary>«+» в PROJECTS: открывает шторку-браузер (повторный клик — закрывает).</summary>
        private void AddRootButton_Click(object sender, RoutedEventArgs e)
        {
            if (BrowserDrawer.Visibility == Visibility.Visible) CollapseBrowserDrawer();
            else ShowBrowserDrawer();
        }

        private void ShowBrowserDrawer()
        {
            LogDrawer.Visibility = Visibility.Collapsed; // шторки взаимно исключают друг друга
            RoleDrawer.Visibility = Visibility.Collapsed;
            _vm.CloseUpdateNotes();
            NavigateBrowser(null);
            AnimateDrawerIn(BrowserDrawer, 560, 0); // выезд справа
        }

        private void CollapseBrowserDrawer()
        {
            BrowserDrawer.Visibility = Visibility.Collapsed;
            _browserDir = null;
        }

        /// <summary>Показ уровня: null = диски. Скан в фоне — большой каталог не морозит шторку.</summary>
        private void NavigateBrowser(string? dir)
        {
            _browserDir = dir;
            BrowserPathBox.Text = dir ?? "(drives)";
            BrowserSearch.Text = "";
            BrowserAddCurrent.IsEnabled = dir != null;
            BrowserAddCurrent.Content = dir == null
                ? "Open a folder first"
                : $"Add folder: {Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar))}";
            RebuildBrowserList(loading: true);

            var generation = ++_browserScanGeneration;
            var target = dir;
            System.Threading.Tasks.Task.Run(() =>
                    target == null ? ProjectFolderScanner.ListDrives() : ProjectFolderScanner.Scan(target))
                .ContinueWith(t =>
                {
                    if (_browserScanGeneration != generation) { _ = t.Exception; return; } // юзер уже ушёл с уровня
                    if (!t.IsCompletedSuccessfully)
                    {
                        Logger.Log("Browser", t.Exception?.GetBaseException().Message ?? "Scan cancelled", "warn");
                        _browserEntries = new();
                        BrowserList.Items.Clear();
                        BrowserList.Items.Add(new FolderEntry { Name = "Folder unavailable" });
                        return;
                    }
                    _browserEntries = t.Result;
                    RebuildBrowserList(loading: false);
                }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void RebuildBrowserList(bool loading)
        {
            BrowserList.Items.Clear();
            if (loading)
            {
                BrowserList.Items.Add(new FolderEntry { Name = "Loading…" });
                return;
            }
            var filter = BrowserSearch.Text.Trim().ToLowerInvariant();
            IEnumerable<FolderEntry> rows = _browserEntries;
            if (filter != "") rows = rows.Where(e => e.Name.ToLowerInvariant().Contains(filter));
            if (_browserOnlyProjects) rows = rows.Where(e => e.IsProject || e.IsDrive);
            foreach (var entry in rows) BrowserList.Items.Add(entry);
            if (BrowserList.Items.Count == 0)
                BrowserList.Items.Add(new FolderEntry
                {
                    Name = _browserDir == null ? "No drives" : filter != "" ? "No matches" : "No subfolders"
                });
        }

        private void BrowserEntry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: FolderEntry entry } || entry.Path == "") return;
            if (entry.IsFile)
            {
                // строка-файл: открыть в DCC по расширению (роутинг .blend/.spp/.ma/.hip/.nk)
                CollapseBrowserDrawer();
                _vm.OpenProjectFile(entry.Path);
                return;
            }
            NavigateBrowser(entry.Path);
        }

        private void BrowserEntryAdd_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true; // клик не проваливается в кнопку-строку
            if (sender is not FrameworkElement { Tag: FolderEntry entry } || entry.IsDrive) return;
            // у файла «+» добавляет его родительскую папку — там живёт проект
            var folder = entry.IsFile ? Path.GetDirectoryName(entry.Path) : entry.Path;
            if (string.IsNullOrEmpty(folder) || !_vm.AddProjectRootFromBrowser(folder)) return;
            CollapseBrowserDrawer();
        }

        private void BrowserAddCurrent_Click(object sender, RoutedEventArgs e)
        {
            if (_browserDir == null || !_vm.AddProjectRootFromBrowser(_browserDir)) return;
            CollapseBrowserDrawer();
        }

        private void BrowserDrawerClose_Click(object sender, RoutedEventArgs e) => CollapseBrowserDrawer();

        private void BrowserUp_Click(object sender, RoutedEventArgs e) => BrowserUp();

        /// <summary>Уровень вверх; с корня диска — на стартовый экран дисков.</summary>
        private void BrowserUp()
        {
            if (_browserDir == null) return;
            NavigateBrowser(Path.GetDirectoryName(_browserDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        }

        private void BrowserPath_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var text = BrowserPathBox.Text.Trim();
            if (text != "" && Directory.Exists(text)) NavigateBrowser(text);
            else _vm.StatusText = "Folder not found";
        }

        private void BrowserSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
            RebuildBrowserList(loading: false);

        private void BrowserOnlyProjects_Click(object sender, RoutedEventArgs e)
        {
            _browserOnlyProjects = !_browserOnlyProjects;
            BrowserOnlyProjects.Background = _browserOnlyProjects
                ? (System.Windows.Media.Brush)FindResource("AccentBrush")
                : (System.Windows.Media.Brush)FindResource("PanelBrush");
            BrowserOnlyProjects.Foreground = _browserOnlyProjects
                ? (System.Windows.Media.Brush)FindResource("AccentTextBrush")
                : (System.Windows.Media.Brush)FindResource("TextBrush");
            RebuildBrowserList(loading: false);
        }

        private void RootChip_Click(object sender, RoutedEventArgs e)
        {
            if (_rootDragMoved) { _rootDragMoved = false; return; } // отпускание после перетаскивания — не выбор
            if (sender is not FrameworkElement { DataContext: OverlayChip chip }) return;
            var match = _vm.ProjectRoots.FirstOrDefault(r => r == chip.Path);
            if (match == null) return;
            if (match == _vm.SelectedBrowserRoot) RebuildProjectFiles();
            else _vm.SelectedBrowserRoot = match;
        }
    }
}

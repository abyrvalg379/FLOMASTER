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
        // ---- Проекты: корни + файлы ----

        private void RebuildRootChips()
        {
            RootChips.Clear();
            foreach (var root in _vm.ProjectRoots)
            {
                var overrideName = _vm.GetProjectRootOcio(root);
                var envText = _vm.GetProjectRootEnv(root);
                var hasEnv = !string.IsNullOrWhiteSpace(envText);
                var hint = new System.Text.StringBuilder();
                if (overrideName != null) hint.Append($"OCIO: {overrideName} (overridden)\n");
                if (hasEnv) hint.Append($"env: {LaunchService.ParseEnv(envText).Count} vars\n");
                hint.Append(root);
                RootChips.Add(new OverlayChip
                {
                    Name = RootDisplayName(root),
                    Path = root,
                    IsSelected = root == _vm.SelectedBrowserRoot,
                    HasOcioOverride = overrideName != null || hasEnv, // маркер-точка: OCIO-оверрайд ИЛИ env
                    Hint = hint.ToString()
                });
            }
            ProjectsSection.Visibility = RootChips.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private int _projectGeneration;
        private string? _displayedRoot;

        private async void RebuildProjectFiles()
        {
            var generation = ++_projectGeneration;
            var root = _vm.SelectedBrowserRoot;
            if (root != _displayedRoot)
            {
                _displayedRoot = root;
                ProjectFileTiles.Clear();
                ProjectFilesFrame.Visibility = Visibility.Collapsed;
            }
            if (string.IsNullOrEmpty(root)) { ApplyAccordion(); return; }
            try
            {
                var snapshot = await _vm.GetProjectFilesAsync(root).WaitAsync(_windowLifetime.Token);
                if (generation != _projectGeneration || root != _vm.SelectedBrowserRoot || _windowLifetime.IsCancellationRequested)
                    return;
                ShowProjectFiles(snapshot);
            }
            catch (OperationCanceledException) when (_windowLifetime.IsCancellationRequested) { }
            catch (Exception ex) { Logger.Log("Projects", ex.Message, "warn"); }
        }

        private void ShowProjectFiles(ProjectFileInfo[] snapshot)
        {
            var metadata = snapshot.ToDictionary(f => f.Path);

            var next = new List<OverlayTile>();
            var existing = ProjectFileTiles.ToLookup(t => t.FullPath);
            void Add(OverlayTile tile)
            {
                if (_vm.ProjectFileDetailsEnabled)
                {
                    var info = metadata[tile.FullPath];
                    tile.Meta = $"{UiHelper.FormatSize(info.Size)} · {UiHelper.FileDateLabel(info.ModifiedUtc.ToLocalTime())}";
                }
                var previous = existing[tile.FullPath].FirstOrDefault(t =>
                    t.GroupKey == tile.GroupKey && t.GroupLabel == tile.GroupLabel && t.IsGroupMain == tile.IsGroupMain &&
                    t.IsGroupMember == tile.IsGroupMember && t.IsGroupExpanded == tile.IsGroupExpanded &&
                    t.IsPinned == tile.IsPinned && t.Meta == tile.Meta && t.NameHead == tile.NameHead &&
                    t.NameVersion == tile.NameVersion && t.NameExt == tile.NameExt);
                if (previous != null) previous.TileVisibility = tile.TileVisibility;
                next.Add(previous ?? tile);
            }
            // в поиске группы плоские (как раньше — каждая версия своей строкой)
            bool flat = SearchBox.Text.Trim().Length > 0;

            foreach (var row in ProjectVersions.Rows(snapshot.Select(f => f.Path),
                _vm.PinnedProjectFiles, _expandedVersions, flat))
                Add(BuildProjectTile(row.File, row.Key, row.Label, row.IsMain, row.IsMember, row.Expanded));

            TileCollection.Reconcile(ProjectFileTiles, next);
            ProjectFilesFrame.Visibility = ProjectFileTiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            ProjectsEmpty.Visibility = ProjectFileTiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        private OverlayTile BuildProjectTile(string f, string? groupKey, string groupLabel,
            bool isGroupMain, bool isMember, bool expanded)
        {
            var tile = new OverlayTile
            {
                Title = Path.GetFileName(f),
                FullPath = f,
                Hint = f, // полный путь — в тултипе, из строки убран
                Badge = Path.GetExtension(f).TrimStart('.').ToLowerInvariant(),
                IsPinned = _vm.PinnedProjectFiles.Contains(f),
                Payload = f,
                GroupKey = groupKey,
                GroupLabel = groupLabel,
                IsGroupMain = isGroupMain,
                IsGroupMember = isMember,
                IsGroupExpanded = expanded
            };
            FillNameParts(tile, f);
            // член группы скрыт, пока группа свёрнута; поиск и так раскрывает (плоский режим)
            if (isMember && !expanded) tile.TileVisibility = Visibility.Collapsed;
            return tile;
        }

        /// <summary>Пин файла: e.Handled — клик не всплывает в кнопку-строку (иначе открытие файла);
        /// прямой вызов VM вместо Command — биндинг через DataContext-прокси не резолвился.</summary>
        private void TogglePin_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not FrameworkElement { DataContext: OverlayTile { Payload: string file } }) return;
            _vm.TogglePinProjectFile(file);
        }

        /// <summary>Клик по (+N)/chevron: раскрыть/свернуть группу версий инлайн (сессионно).</summary>
        private void VersionGroupToggle_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true; // не проваливается в кнопку-строку (открытие файла)
            if (sender is not FrameworkElement { DataContext: OverlayTile { GroupKey: not null } tile }) return;
            var key = tile.GroupKey!;
            if (!_expandedVersions.Add(key)) _expandedVersions.Remove(key);
            bool exp = _expandedVersions.Contains(key);
            foreach (var t in ProjectFileTiles.Where(t => t.GroupKey == key))
            {
                t.IsGroupExpanded = exp;
                if (t.IsGroupMember) t.TileVisibility = exp ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        /// <summary>Тултип плитки профиля: подсказка семейства + счётчик env («+3 env»).</summary>
        private static string ProfileHint(Profile profile)
        {
            var hint = MainViewModel.GetHintForApp(profile.PresetName.ToLowerInvariant()) ?? "";
            var envCount = LaunchService.ParseEnv(profile.Env ?? "").Count;
            var env = envCount > 0 ? $"+{envCount} env" : "";
            return hint == "" ? env : (env == "" ? hint : $"{hint}\n{env}");
        }

        /// <summary>Resume-чип: восстановить связку последнего запуска и стартовать.</summary>
        private void ResumeChip_Click(object sender, RoutedEventArgs e)
        {
            _vm.ResumeLastLaunch();
            Close();
        }

        /// <summary>Меню корня: подменю Color config строится по актуальным конфигам на открытии.</summary>
        private void RootChipMenu_Opened(object sender, RoutedEventArgs e)
        {
            if (sender is not ContextMenu menu || menu.DataContext is not OverlayChip chip) return;
            foreach (var item in menu.Items)
                if (item is MenuItem { Header: string h } mi && h.StartsWith("Color config"))
                { BuildOcioOverrideMenu(mi, chip); break; }
        }

        private void BuildOcioOverrideMenu(MenuItem mi, OverlayChip chip)
        {
            mi.Items.Clear();
            var current = _vm.GetProjectRootOcio(chip.Path);
            var none = new MenuItem { Header = "(no override)", IsCheckable = true, IsChecked = current == null };
            none.Click += (_, _) => { _vm.SetProjectRootOcio(chip.Path, null); RebuildRootChips(); };
            mi.Items.Add(none);
            foreach (var cfg in _vm.OcioConfigs)
            {
                var name = cfg.Name;
                var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = current == name };
                item.Click += (_, _) => { _vm.SetProjectRootOcio(chip.Path, name); RebuildRootChips(); };
                mi.Items.Add(item);
            }
        }

        /// <summary>Env-контекст корня (shot-контекст): диалог с таблицей KEY/VALUE.</summary>
        private void RootEnv_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not OverlayChip chip) return;
            var dlg = new Dialogs.ProjectEnvDialog(_vm, chip.Path) { Owner = this };
            dlg.ShowDialog(); // сохранение — внутри диалога через SetProjectRootEnv
            RebuildRootChips();
        }

        /// <summary>«Open» в контекст-меню строки файла — тот же путь, что клик по строке
        /// (DataContext MenuItem = OverlayTile, Tile_Click разбирает Payload).</summary>
        private void FileOpen_Menu(object sender, RoutedEventArgs e) => Tile_Click(sender, e);

        /// <summary>Части имени для рендера Runs: base + акцентный _vNNN + расширение.
        /// Подсветка выключена — имя целиком одним Run'ом, без хвоста.</summary>
        private void FillNameParts(OverlayTile tile, string path)
        {
            var name = Path.GetFileName(path);
            if (!_vm.HighlightFileVersionEnabled)
            {
                tile.NameHead = name;
                tile.NameVersion = "";
                tile.NameExt = "";
                return;
            }
            // подсветка версионного сегмента ГДЕ УГОДНО в имени (не только хвостом):
            // ovfx_w03_roto_v008_mkovalev.nk → «ovfx_w03_roto» + акцент «_v008» + «_mkovalev.nk»
            var runs = UiHelper.SplitVersionRuns(name);
            if (runs == null)
            {
                tile.NameHead = name;
                tile.NameVersion = "";
                tile.NameExt = "";
                return;
            }
            tile.NameHead = runs.Value.Head;
            tile.NameVersion = runs.Value.Version;
            tile.NameExt = runs.Value.Tail;
        }

        // ---- Сортировка проектов: A–Z / Date / Apps ----

        public ObservableCollection<OverlayChip> ProjectSortChips { get; } = new();

        private static readonly (string Key, string Label)[] ProjectSortModes =
        {
            ("name", "A\u2013Z"),
            ("date", "Date"),
            ("app", "Apps")
        };

        private void RebuildProjectSortChips()
        {
            ProjectSortChips.Clear();
            foreach (var (key, label) in ProjectSortModes)
                ProjectSortChips.Add(new OverlayChip
                {
                    Name = label,
                    Path = key,
                    IsSelected = _vm.ProjectSort == key,
                    Hint = key == "app" ? "Click again to cycle app groups" : "Sort projects"
                });
        }

        private void ProjectSortChip_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is string mode)
            {
                // повторный клик по активному Apps — цикл семейств, а не no-op
                if (mode == "app" && _vm.ProjectSort == "app") _vm.CycleAppSort();
                else _vm.ProjectSort = mode;
                RebuildProjectSortChips();
                RebuildProjectFiles();
            }
        }
    }
}

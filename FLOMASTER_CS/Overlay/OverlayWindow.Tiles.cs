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
        // ---- Построение плиток ----

        private void BuildAppAndProfileTiles()
        {
            RebuildAppTiles();
            RebuildProfileTiles();
        }

        // Clear + N Add при пересканировании дают один проход по коллекции за такт Dispatcher.
        private readonly HashSet<Action> _queuedRefreshes = new();
        private void QueueRefresh(Action refresh)
        {
            if (!_queuedRefreshes.Add(refresh)) return;
            Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(() =>
            {
                _queuedRefreshes.Remove(refresh);
                if (_windowLifetime.IsCancellationRequested) return;
                refresh();
                if (refresh == RebuildAppTiles) _tracker.RequestRefresh();
            }));
        }

        private void RebuildAppTiles()
        {
            var next = new List<OverlayTile>();
            var existing = AppTiles.ToLookup(t => t.Payload);
            foreach (var preset in _vm.Presets)
            {
                var info = _vm.OcioInfo(preset);
                var previous = existing[preset].FirstOrDefault(t => t.Hint?.EndsWith(info, StringComparison.Ordinal) == true);
                if (previous != null) { next.Add(previous); continue; }
                // версия — в подзаголовок, только если её нет в заголовке (иначе дубль)
                var ver = Services.DccScanner.NameHasVersion(preset.Name)
                    ? null
                    : Services.DccScanner.GetAppVersionLabel(preset.Exe);
                // режим (NukeX: --nukex) — бейдж на плитке, не в подписи
                var badge = string.IsNullOrWhiteSpace(preset.Args) ? ""
                    : preset.Args.Trim() == "--nukex" ? "X MODE" : preset.Args.Trim().ToUpperInvariant();
                next.Add(new OverlayTile
                {
                    Title = preset.Name,
                    Badge = badge,
                    Subtitle = _vm.OcioLabel(preset) + " · " + SafeFileName(preset.Exe) +
                               (ver == null ? "" : $" · {ver}"),
                    Icon = ExtractIcon(preset.Exe, preset.IconPath),
                    Hint = string.Join("\n", new[] { preset.Name, preset.Exe, preset.Args,
                        MainViewModel.GetHintForApp(preset.Name.ToLowerInvariant()), info }
                        .Where(line => !string.IsNullOrWhiteSpace(line))),
                    Payload = preset
                });
            }
            TileCollection.Reconcile(AppTiles, next);
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        private void RebuildProfileTiles()
        {
            var existing = ProfileTiles.ToLookup(t => t.Payload);
            var next = new List<OverlayTile>();
            foreach (var profile in _vm.Profiles)
            {
                var letter = string.IsNullOrWhiteSpace(profile.Name)
                    ? "?"
                    : profile.Name.Trim().ToUpperInvariant()[0].ToString();
                var hint = ProfileHint(profile);
                var subtitle = $"{profile.PresetName} · {profile.OcioName}";
                var old = existing[profile].FirstOrDefault(t => t.Title == profile.Name && t.Hint == hint && t.Subtitle == subtitle);
                next.Add(old ?? new OverlayTile
                {
                    Title = profile.Name,
                    Subtitle = subtitle,
                    Monogram = letter,
                    Hint = hint,
                    Payload = profile
                });
            }
            TileCollection.Reconcile(ProfileTiles, next);
            ProfilesList.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ProfilesEmpty.Visibility = _vm.Profiles.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            ProfilesSection.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        /// <summary>Иконка пресета: родная .ico (IconPath, напр. NukeXApp.ico) либо иконка exe
        /// (System.Drawing 32x32 -> ImageSource). Не удалось — null, плитка без иконки.</summary>
        private static ImageSource? ExtractIcon(string? exePath, string? iconPath = null)
        {
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                try
                {
                    using var ico = new System.Drawing.Icon(iconPath, 32, 32);
                    var fromIco = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        ico.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    fromIco.Freeze();
                    return fromIco;
                }
                catch { /* битая .ico — падаем на иконку exe */ }
            }

            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (icon == null) return null;
                var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            catch { return null; }
        }

        // ---- Чипы конфигов ----

        /// <summary>Чип COLOR CONFIG: имя текущего конфига; клик открывает тёмное меню выбора
        /// (No OCIO + все конфиги, встроенные помечены). Заменяет нагромождение чипов.</summary>
        private void UpdateConfigChip()
        {
            OcioConfigChipName.Text = _vm.CurrentOcioName;
            var cfg = _vm.SelectedOcio;
            OcioConfigChip.ToolTip = cfg == null ? null
                : cfg.IsNoOcio ? "No OCIO — application default color management"
                : cfg.BuiltIn ? "Built-in — ships with FLOMASTER"
                : cfg.Path;
        }

        private void OcioConfigChip_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, PlacementTarget = OcioConfigChip };
            var noOcio = new MenuItem { Header = Services.ConfigManager.NoOcioName, IsChecked = _vm.SelectedOcio?.IsNoOcio == true };
            noOcio.Click += (_, _) => _vm.SelectedOcio = OcioConfigs.FirstOrDefault(c => c.IsNoOcio);
            menu.Items.Add(noOcio);
            foreach (var cfg in _vm.OcioConfigs.Where(c => !c.IsNoOcio))
            {
                var header = cfg.BuiltIn ? $"{cfg.Name}   (built-in)" : cfg.Name;
                var item = new MenuItem { Header = header, IsChecked = ReferenceEquals(cfg, _vm.SelectedOcio) };
                item.Click += (_, _) => _vm.SelectedOcio = cfg;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        // ---- Recent ----

        private void RebuildRecentTiles()
        {
            var next = new List<OverlayTile>();
            var existing = RecentTiles.ToLookup(t => t.FullPath);
            foreach (var entry in _vm.RecentFiles.DistinctBy(r => r.Path))
            {
                var file = entry.Path;
                var root = _vm.ProjectRoots.FirstOrDefault(r =>
                    file.StartsWith(r, StringComparison.OrdinalIgnoreCase));
                var tile = new OverlayTile
                {
                    Title = Path.GetFileName(file),
                    FullPath = file,
                    Hint = file, // полный путь — тултип (Dir-подпись убрана)
                    Badge = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(),
                    TimeLabel = entry.Available ? "✓ " + UiHelper.TimeLabel(entry.LastOpened) : "Offline",
                    ProjectDot = root == null ? null : UiHelper.RootBrush(root),
                    Payload = file
                };
                FillNameParts(tile, file);
                var old = existing[file].FirstOrDefault(t => t.TimeLabel == tile.TimeLabel && t.NameHead == tile.NameHead &&
                    t.NameVersion == tile.NameVersion && t.NameExt == tile.NameExt && Equals(t.ProjectDot?.ToString(), tile.ProjectDot?.ToString()));
                next.Add(old ?? tile);
            }
            TileCollection.Reconcile(RecentTiles, next);
            RecentFrame.Visibility = RecentTiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            RecentSection.Visibility = RecentTiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            RecentEmpty.Visibility = RecentTiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        private void UpdateSectionVisibility()
        {
            // Переключение раскладки меняет видимость, не запрашивая повторно данные.
            AppsList.Visibility = Visibility.Visible;
            ProjectsSection.Visibility = Vis(RootChips.Count > 0);
            ProjectFilesFrame.Visibility = Vis(ProjectFileTiles.Count > 0);
            ProjectsEmpty.Visibility = Vis(ProjectFileTiles.Count == 0);
            RecentFrame.Visibility = Vis(RecentTiles.Count > 0);
            RecentSection.Visibility = Vis(RecentTiles.Count > 0);
            RecentEmpty.Visibility = Vis(RecentTiles.Count == 0);
            ProfilesList.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ProfilesEmpty.Visibility = _vm.Profiles.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            ProfilesSection.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- RUNNING: запущенные инстансы DCC ----

        private bool _runningExpanded; // группа инстансов раскрыта в отдельные чипы

        private void RefreshRunningTiles()
        {
            var next = RunningTileBuilder.Build(_tracker.Snapshot(), RunningTiles, AppTiles, _runningExpanded);

            if (RunningTiles.SequenceEqual(next)) return;
            TileCollection.Reconcile(RunningTiles, next);
            RunningList.Visibility = RunningTiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateSearchRowLayout();
        }

        private void FocusRunning(OverlayTile tile)
        {
            if (tile.Payload is not RunningInstance item || _tracker.Focus(item)) return;
            _vm.StatusText = $"Cannot focus {item.Name}";
            _tracker.RequestRefresh();
        }

        private void RunningChip_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayTile tile }) return;
            if (tile.IsCollapseChip) { _runningExpanded = false; RefreshRunningTiles(); return; }
            if (tile.IsGroupHeader) { _runningExpanded = true; RefreshRunningTiles(); return; }
            FocusRunning(tile);
        }

        /// <summary>Мягкое закрытие инстанса (CloseMainWindow): приложение получает шанс сохраниться.</summary>
        private void RunningClose_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: OverlayTile tile }) return;
            if (tile.Payload is RunningInstance[] group)
            {
                if (MessageBox.Show($"Close {group.Length} instances of {group[0].Name}?",
                        "FLOMASTER", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                foreach (var item in group) _tracker.Close(item);
            }
            else if (tile.Payload is RunningInstance single) _tracker.Close(single);
            _tracker.RequestRefresh();
        }

        private void RunningFocus_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: OverlayTile tile }) FocusRunning(tile);
        }

        private async void RunningRestart_Menu(object sender, RoutedEventArgs e)
        {
            if (_restartPending || sender is not FrameworkElement { Tag: OverlayTile tile } ||
                tile.Payload is not RunningInstance item) return;
            var preset = _vm.Presets.FirstOrDefault(p => p.Name == item.Name && p.Exe == item.Exe);
            if (preset == null) return;

            var token = _windowLifetime.Token;
            _restartPending = true;
            try
            {
                var exited = await _tracker.CloseAndWaitAsync(item, token);
                if (token.IsCancellationRequested) return;
                if (!exited || !_vm.Presets.Contains(preset))
                {
                    _vm.StatusText = $"{preset.Name}: restart aborted";
                    _tracker.RequestRefresh();
                    return;
                }
                _vm.SelectedPreset = preset;
                _vm.LaunchCommand.Execute(null);
                Close();
            }
            finally { _restartPending = false; }
        }

        // ---- Утилиты ----

        private static string SafeFileName(string? path)
        {
            try { return Path.GetFileName(path) ?? ""; } catch { return path ?? ""; }
        }

        private static string SafeDir(string? path)
        {
            try { return Path.GetDirectoryName(path) ?? ""; } catch { return ""; }
        }

        private static string RootDisplayName(string root)
        {
            try
            {
                var name = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                return string.IsNullOrEmpty(name) ? root : name;
            }
            catch { return root; }
        }
    }
}

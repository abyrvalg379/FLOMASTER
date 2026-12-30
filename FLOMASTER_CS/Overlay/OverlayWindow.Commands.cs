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
        // ---- Полный функционал: drop, контекст-меню, лог ----

        /// <summary>Drag&drop как в маленьком окне: exe → новый пресет, проект-файл → открыть.</summary>
        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            foreach (var file in files)
            {
                if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    _vm.AddPresetFromExe(file);
                else if (_vm.IsProjectFile(file))
                    _vm.OpenProjectFile(file);
            }
        }

        private void ProfileDelete_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: Profile profile })
                _vm.DeleteProfileCommand.Execute(profile);
        }

        private void RootRemove_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: string root })
                _vm.RemoveProjectRootCommand.Execute(root);
        }

        /// <summary>Reveal in Explorer: файл — с выделением (/select), папка-корень — просто открыть.</summary>
        private void RevealInExplorer_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: string path }) return;
            if (!System.IO.File.Exists(path) && !System.IO.Directory.Exists(path)) return;
            var args = System.IO.Directory.Exists(path) ? $"\"{path}\"" : $"/select,\"{path}\"";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }

        /// <summary>Пустой Recent: CTA «Open file…» — диалог открытия проекта выбранным приложением.</summary>
        private void OpenRecentFileViaDialog_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open project file",
                Filter = "Project files|" + string.Join(";", UiHelper.ProjectFileExtensions.Select(x => "*" + x)) +
                         "|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            _vm.OpenProjectFile(dlg.FileName);
            Close();
        }

        /// <summary>Copy CLI command: готовая строка для скриптов по синтаксису CliRunner.</summary>
        private void ProfileCopyCli_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: Profile profile }) return;
            var exe = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FLOMASTER.exe");
            Clipboard.SetText($"\"{exe}\" --launch \"{profile.Name}\"");
            _vm.StatusText = "CLI command copied";
        }

        /// <summary>Бросок файла на конкретную плитку: запуск именно этого приложения с файлом
        /// (мимо роутинга по расширению), рабочая папка = папка файла. Window_Drop остаётся фоллбэком.</summary>
        private void AppTile_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
            if (sender is not FrameworkElement { DataContext: OverlayTile tile } || tile.Payload is not Preset preset) return;
            e.Handled = true;
            _vm.OpenProjectFileWith(preset, files[0]);
        }

        /// <summary>Hover-кнопка «аргументы»: диалог ввода, результат — в ArgsText (эфемерный, как обычное поле).</summary>
        private void TileArgs_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayTile tile } || tile.Payload is not Preset preset) return;
            _vm.SelectedPreset = preset;
            var input = UiHelper.ShowInputDialog("Arguments", $"Arguments for {preset.Name}:", _vm.ArgsText ?? "");
            if (input == null) return;
            _vm.ArgsText = input.Trim();
            e.Handled = true;
        }

        /// <summary>Hover-кнопка «удалить» — тот же подтверждаемый DeletePresetCommand.</summary>
        private void TileDelete_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayTile tile } || tile.Payload is not Preset preset) return;
            _vm.DeletePresetCommand.Execute(preset);
        }

        /// <summary>Чип Log: тогглит шторку лога поверх низа колонок.</summary>
        private void LogBtn_Click(object sender, RoutedEventArgs e)
        {
            if (LogDrawer.Visibility == Visibility.Visible)
            {
                LogDrawer.Visibility = Visibility.Collapsed;
                return;
            }
            RoleDrawer.Visibility = Visibility.Collapsed; // шторки взаимно исключают друг друга
            BrowserDrawer.Visibility = Visibility.Collapsed;
            _vm.CloseUpdateNotes();
            var entries = Logger.GetLastEntries(200);
            LogText.Text = entries.Count == 0 ? "No log entries yet." : string.Join(Environment.NewLine, entries);
            AnimateDrawerIn(LogDrawer, 0, 240); // подъём снизу
            LogText.ScrollToEnd();
        }

        private void LogDrawerClose_Click(object sender, RoutedEventArgs e) =>
            LogDrawer.Visibility = Visibility.Collapsed;

        /// <summary>Диалог настроек (⚙ в статус-баре, Ctrl+,).</summary>
        private void OpenSettings()
        {
            var dlg = new FLOMASTER.Dialogs.SettingsDialog(_vm) { Owner = this };
            dlg.ShowDialog();
        }

        /// <summary>Пустой PROFILES: CTA — мастер создания профиля (имя → приложение → OCIO).</summary>
        private void CreateProfileCta_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new FLOMASTER.Dialogs.CreateProfileDialog(_vm) { Owner = this };
            dlg.ShowDialog();
            // профили применяются в VM сразу; список пересоберётся через Profiles.CollectionChanged
        }

        /// <summary>Пустой PROJECTS: CTA — та же шторка-браузер, что у «+».</summary>
        private void AddProjectFolderCta_Click(object sender, RoutedEventArgs e) => AddRootButton_Click(sender, e);

        // ---- Кнопки окна ----

        /// <summary>ПКМ на плитке: меню квик-команд запуска + сохранение профиля. Собирается на открытие.</summary>
        private void AppTileMenu_Opened(object sender, RoutedEventArgs e)
        {
            if (sender is not ContextMenu menu) return;
            if (menu.PlacementTarget is not FrameworkElement { DataContext: OverlayTile tile } ||
                tile.Payload is not Preset preset) return;

            menu.Items.Clear();

            foreach (var (cmd, desc) in _vm.GetCommandsForApp(preset.Name.ToLower()))
            {
                var item = new System.Windows.Controls.MenuItem { Header = $"Launch: {desc}" };
                item.Click += (_, _) =>
                {
                    _vm.LaunchPresetWithCommand(preset, cmd);
                    Close();
                };
                menu.Items.Add(item);
            }
            if (menu.Items.Count > 0)
                menu.Items.Add(new System.Windows.Controls.Separator());

            var save = new System.Windows.Controls.MenuItem { Header = "Save as profile" };
            save.Click += (_, _) =>
            {
                _vm.SelectedPreset = preset;
                _vm.SaveProfileCommand.Execute(null);
            };
            menu.Items.Add(save);

            menu.Items.Add(new System.Windows.Controls.Separator());
            var args = new System.Windows.Controls.MenuItem { Header = "Arguments…" };
            args.Click += (_, _) =>
            {
                _vm.SelectedPreset = preset;
                var input = UiHelper.ShowInputDialog("Arguments", $"Arguments for {preset.Name}:", _vm.ArgsText ?? "");
                if (input != null) _vm.ArgsText = input.Trim();
            };
            menu.Items.Add(args);
            var folder = new System.Windows.Controls.MenuItem { Header = "Open folder" };
            folder.Click += (_, _) =>
            {
                var dir = System.IO.Path.GetDirectoryName(preset.Exe) ?? "";
                if (System.IO.Directory.Exists(dir))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            };
            menu.Items.Add(folder);
            var del = new System.Windows.Controls.MenuItem { Header = "Delete preset" };
            del.Click += (_, _) => _vm.DeletePresetCommand.Execute(preset);
            menu.Items.Add(del);
        }

        private void CaptionMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void SwitchLauncher_Click(object sender, RoutedEventArgs e) => _ui?.SwitchLauncher();

        private void CaptionMaximize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void CaptionClose_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // запись хоткея съедает всё, включая Esc — до дропдаунов и слоёв закрытия
            if (UiHelper.HandleHotkeyRecordingPreview(_vm, e)) return;
            if (e.Key == Key.OemComma && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                OpenSettings(); // Ctrl+, — настройки из дашборда
                e.Handled = true;
                return;
            }
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0
                && _vm.SearchEnabled && BrowserDrawer.Visibility != Visibility.Visible)
            {
                SearchBox.Focus(); // Ctrl+K — фокус в поиск
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                // открытый дропдаун контекст-меню гасит Esc сам — окно не закрываем
                if (ContextMenu != null && ContextMenu.IsOpen) return;
                // слои: браузер → шторка лога → пикер ролей → окно
                if (BrowserDrawer.Visibility == Visibility.Visible)
                {
                    CollapseBrowserDrawer();
                    e.Handled = true;
                    return;
                }
                if (LogDrawer.Visibility == Visibility.Visible)
                {
                    LogDrawer.Visibility = Visibility.Collapsed;
                    e.Handled = true;
                    return;
                }
                if (RoleDrawer.Visibility == Visibility.Visible)
                {
                    CollapseRoleDrawer();
                    e.Handled = true;
                    return;
                }
                if (UpdatePanelVisible)
                {
                    _vm.CloseUpdateNotes();
                    e.Handled = true;
                    return;
                }
                Close();
                return;
            }
            if (e.Key == Key.Down) { MoveNavFocus(down: true); e.Handled = true; }
            else if (e.Key == Key.Up) { MoveNavFocus(down: false); e.Handled = true; }
            else if (e.Key is Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.D5
                     or Key.D6 or Key.D7 or Key.D8 or Key.D9
                     or Key.NumPad1 or Key.NumPad2 or Key.NumPad3 or Key.NumPad4 or Key.NumPad5
                     or Key.NumPad6 or Key.NumPad7 or Key.NumPad8 or Key.NumPad9)
            {
                // клавиатурный лаунч: цифра = N-я видимая плитка приложений; набор текста — гвард
                if (!SearchBox.IsKeyboardFocusWithin && !BrowserSearch.IsKeyboardFocusWithin
                    && !BrowserPathBox.IsKeyboardFocusWithin)
                {
                    var digit = e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9
                        ? (int)e.Key - (int)Key.NumPad1
                        : (int)e.Key - (int)Key.D1;
                    LaunchVisibleTile(digit);
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Back && BrowserDrawer.Visibility == Visibility.Visible
                     && !BrowserPathBox.IsKeyboardFocusWithin && !BrowserSearch.IsKeyboardFocusWithin)
            {
                BrowserUp(); // Backspace = уровень вверх, пока фокус не в полях ввода
                e.Handled = true;
            }
        }
    }
}

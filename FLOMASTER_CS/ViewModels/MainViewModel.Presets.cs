using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Threading.Tasks;
using FLOMASTER.Models;
using FLOMASTER.Services;

namespace FLOMASTER.ViewModels
{
    public partial class MainViewModel
    {
        /// <summary>Папки сканирования приложений (редактируются в настройках). Копия, не живой список:
        /// ItemsSource игнорирует тот же экземпляр при PropertyChanged — обновление требует нового объекта.</summary>
        public List<string> ScanPaths => _config.ScanPaths.ToList();

        private void AddScanPath()
        {
            // OpenFolderDialog (.NET 8): поле ввода пути принимает Ctrl+V — старый WinForms
            // FolderBrowserDialog предлагал только дерево без вставки
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Select folder containing DCC applications" };
            if (dialog.ShowDialog() == true)
            {
                var path = dialog.FolderName;
                if (!_config.ScanPaths.Contains(path))
                {
                    _config.ScanPaths.Add(path);
                    _store.Save(_config);
                    OnPropertyChanged(nameof(ScanPaths)); // список в диалоге настроек обновляется сразу
                    StatusText = $"Scan path added: {Path.GetFileName(path)}";
                }
            }
        }

        // Самолечение имён пресетов: старые сканы могли записать «Blender» без версии
        // на две разные установки (плитки-близнецы). Версия достаётся из exe/папки —
        // тот же паттерн, что и самолечение горячего сочетания при загрузке.
        // Длинные имена («Adobe Substance 3D Painter …») не трогаем — в плитке обрежутся,
        // версия для них показывается в подзаголовке.
        private void SelfHealPresetNames()
        {
            var changed = false;
            foreach (var preset in _config.Presets)
            {
                var name = preset.Name ?? "";
                if (name.Length == 0 || Services.DccScanner.NameHasVersion(name)) continue;
                var healed = Services.DccScanner.DeriveVersionedName(name, preset.Exe);
                if (string.IsNullOrEmpty(healed) || healed == name || healed.Length > 30) continue;
                Logger.Log("Config", $"Preset '{name}' renamed to '{healed}' (version from exe)", "info");
                preset.Name = healed;
                changed = true;
            }
            if (changed) _store.Save(_config);
        }

        // Ручной порядок плиток (драг в дашборде) переживает rescan: ключ exe+args → старый индекс
        private static string PresetKey(Preset p) => $"{p.Exe}\x1{p.Args ?? ""}".ToLowerInvariant();

        private async void RescanApps()
        {
            State = LauncherState.Scanning; // статус-бар: оранжевая точка + тонкий прогресс
            var prevIndex = new Dictionary<string, int>();
            for (var i = 0; i < _config.Presets.Count; i++)
                if (!prevIndex.ContainsKey(PresetKey(_config.Presets[i])))
                    prevIndex[PresetKey(_config.Presets[i])] = i;
            _config.Presets.Clear();
            // скан вне UI-потока: окно не замерзает, статус-бар живёт
            var scanned = await System.Threading.Tasks.Task.Run(() => DccScanner.Scan(_config.ScanPaths));
            foreach (var app in scanned
                         .Select((p, i) => (p, i))
                         .OrderBy(x => prevIndex.TryGetValue(PresetKey(x.p), out var idx) ? idx : int.MaxValue)
                         .ThenBy(x => x.i)
                         .Select(x => x.p))
                _config.Presets.Add(app);
            SelfHealPresetNames(); // источники без версии (реестр/манифесты) — догнать до Save
            _store.Save(_config);
            RefreshPresets();
            State = LauncherState.Ready;
            StatusText = $"Found {scanned.Count} applications";
            Logger.Log("Rescan", $"Found {scanned.Count} applications", "info");
        }

        /// <summary>Ручной порядок плиток приложений (драг в дашборде): персист в конфиг + доводка
        /// ObservableCollection (подписка окна сама пересоберёт плитки).</summary>
        public void ReorderPresets(IEnumerable<Preset> order)
        {
            var list = order.ToList();
            if (list.Count != _config.Presets.Count || list.Any(p => !_config.Presets.Contains(p))) return;
            if (list.SequenceEqual(_config.Presets)) return;
            _config.Presets = list;
            _store.Save(_config);
            for (var i = 0; i < list.Count; i++)
            {
                var j = Presets.IndexOf(list[i]);
                if (j != i) Presets.Move(j, i);
            }
            Logger.Log("Config", $"Presets reordered ({list.Count})", "info");
        }

        private void RefreshLogEntries()
        {
            LogEntries.Clear();
            foreach (var entry in Logger.GetLastEntries(50))
                LogEntries.Add(entry);
            StatusText = $"Log: {LogEntries.Count} entries";
        }

        private void CreateShortcut()
        {
            if (SelectedPreset == null || !File.Exists(SelectedPreset.Exe)) { StatusText = "App not found"; return; }
            try
            {
                var ocio = SelectedOcio;
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                var lnkDir = Path.Combine(desktop, "FLOMASTER");
                Directory.CreateDirectory(lnkDir);
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut = shell.CreateShortcut(Path.Combine(lnkDir, $"{SelectedPreset.Name}.lnk"));
                shortcut.TargetPath = SelectedPreset.Exe;
                shortcut.Arguments = SelectedPreset.Args ?? ""; // вшитые аргументы (NukeX: --nukex)
                shortcut.WorkingDirectory = Path.GetDirectoryName(SelectedPreset.Exe);
                shortcut.IconLocation = string.IsNullOrEmpty(SelectedPreset.IconPath)
                    ? $"{SelectedPreset.Exe},0"
                    : $"{SelectedPreset.IconPath},0";
                if (ocio != null && !string.IsNullOrEmpty(ocio.Path) && File.Exists(ocio.Path))
                {
                    var batPath = Path.Combine(lnkDir, $"{SelectedPreset.Name}.bat");
                    File.WriteAllText(batPath, $"@echo off\r\nset \"OCIO={ocio.Path}\"\r\nstart \"\" \"{SelectedPreset.Exe}\" {SelectedPreset.Args}");
                    shortcut.TargetPath = batPath;
                }
                shortcut.Save();
                StatusText = $"Shortcut: {SelectedPreset.Name}";
            }
            catch (Exception ex) { StatusText = $"Shortcut error: {ex.Message}"; }
        }

        private void CreateDesktopShortcut()
        {
            try
            {
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                var exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FLOMASTER.exe");
                var icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "flomaster.ico");
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut = shell.CreateShortcut(Path.Combine(desktop, "FLOMASTER.lnk"));
                shortcut.TargetPath = exePath;
                shortcut.WorkingDirectory = Path.GetDirectoryName(exePath);
                shortcut.IconLocation = File.Exists(icoPath) ? $"{icoPath},0" : $"{exePath},0";
                shortcut.Description = "FLOMASTER - OCIO Launcher";
                shortcut.Save();
                StatusText = "Desktop shortcut created";
            }
            catch (Exception ex) { StatusText = $"Shortcut error: {ex.Message}"; }
        }

        private int _jumpRevision;

        /// <summary>Jumplist таскбара: категория Projects (пины + recent, --open) и Profiles
        /// (--launch). Кеш ОС, обновляется при смене списков и старте.</summary>
        public async void RefreshJumpList()
        {
            if (System.Windows.Application.Current is not App app) return;
            try
            {
                var revision = ++_jumpRevision;
                var pinned = (_config.PinnedProjectFiles ?? new()).ToArray();
                var recent = _config.RecentFiles.Select(r => r.Path).ToArray();
                var projects = await System.Threading.Tasks.Task.Run(() =>
                    JumpListService.AvailableProjects(pinned, recent, File.Exists));
                if (revision != _jumpRevision || app.Dispatcher.HasShutdownStarted) return;
                var profiles = JumpListService.BuildItems(
                    Enumerable.Empty<(string, string)>(), Enumerable.Empty<(string, string)>(),
                    _config.Profiles.Select(p => p.Name));
                JumpListService.Update(Environment.ProcessPath ?? "", projects, profiles);
            }
            catch (Exception ex) { Logger.Log("JumpList", $"build failed: {ex.Message}", "warn"); }
        }

        private void RefreshPresets()
        {
            Presets.Clear();
            foreach (var p in _config.Presets) Presets.Add(p);
        }

        // ============ ПРОФИЛИ: слепок {пресет, аргументы, OCIO}; применение заполняет состояние окна ============

        private void RefreshProfiles()
        {
            Profiles.Clear();
            foreach (var p in _config.Profiles) Profiles.Add(p);
            // jumplist НЕ здесь: RefreshProfiles зовётся из конструктора VM, а VM конструируют
            // тесты — COM-мутация кеша ОС из юнитов недопустима (грабля герметичности)
        }

        /// <summary>Сохраняет текущее состояние окна (пресет + OCIO + аргументы) как именованный профиль.</summary>
        private void SaveProfile()
        {
            if (SelectedPreset == null) { StatusText = "No app selected"; return; }
            var name = UiHelper.ShowInputDialog("New profile", "Profile name:", $"{SelectedPreset.Name} profile");
            if (string.IsNullOrWhiteSpace(name)) return;
            CreateProfile(name.Trim(), SelectedPreset, SelectedOcio, ArgsText?.Trim() ?? "", EnvText?.Trim() ?? "");
        }

        /// <summary>Общая логика обеих точек входа («Save current as profile» и CTA-мастер):
        /// дедуп имени с подтверждением перезаписи, персист, применение. true = профиль сохранён.</summary>
        public bool CreateProfile(string name, Preset preset, OcioConfig? ocio, string args = "", string env = "")
        {
            var existing = _config.Profiles.FirstOrDefault(p => p.Name == name);
            if (existing != null)
            {
                var result = MessageBox.Show($"Profile \"{name}\" already exists. Overwrite?", "FLOMASTER",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes) return false;
            }

            var profile = existing ?? new Profile { Name = name };
            profile.PresetName = preset.Name;
            profile.OcioName = ocio?.Name ?? "";
            profile.Args = args;
            profile.Env = env;
            _lastAppliedProfile = profile;
            if (existing == null) _config.Profiles.Add(profile);

            _store.Save(_config);
            RefreshProfiles();
            RefreshJumpList(); // профили — категория Profiles jumplist (юзер-действие, не конструктор)
            StatusText = $"Profile saved: {name}";
            Logger.Log("Profile", $"Saved '{name}': {profile.PresetName}, OCIO '{profile.OcioName}', args '{profile.Args}'", "info");
            return true;
        }

        /// <summary>Применяет профиль: выставляет пресет, OCIO и аргументы. Запуск — штатным Launch.</summary>
        public void ApplyProfile(Profile profile) => TryApplyProfile(profile);

        internal bool TryApplyProfile(Profile profile)
        {
            if (profile == null) return false;
            var preset = Presets.FirstOrDefault(p => p.Name == profile.PresetName);
            if (preset == null)
            {
                StatusText = $"Profile '{profile.Name}': app '{profile.PresetName}' not found";
                Logger.Log("Profile", $"'{profile.Name}': preset '{profile.PresetName}' not found", "warn");
                return false;
            }
            var ocio = OcioConfigs.FirstOrDefault(o => o.Name == profile.OcioName);
            if (ocio == null && !string.IsNullOrEmpty(profile.OcioName))
            {
                StatusText = $"Profile '{profile.Name}': OCIO '{profile.OcioName}' not found";
                Logger.Log("Profile", StatusText, "warn");
                return false;
            }

            SelectedPreset = preset;
            if (ocio != null) SelectedOcio = ocio;
            ArgsText = profile.Args ?? "";
            EnvText = profile.Env ?? "";
            _lastAppliedProfile = profile;

            StatusText = $"Profile applied: {profile.Name}";
            Logger.Log("Profile", $"Applied '{profile.Name}': {preset.Name}, OCIO '{ocio?.Name ?? "(current)"}', args '{profile.Args}'", "info");
            return true;
        }

        private void DeleteProfile(Profile profile)
        {
            if (profile == null) return;
            var result = MessageBox.Show($"Delete profile \"{profile.Name}\"?", "FLOMASTER",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
            _config.Profiles.RemoveAll(p => p.Name == profile.Name);
            _store.Save(_config);
            RefreshProfiles();
            RefreshJumpList();
            StatusText = $"Profile deleted: {profile.Name}";
            Logger.Log("Profile", $"Deleted '{profile.Name}'", "info");
        }
    }
}

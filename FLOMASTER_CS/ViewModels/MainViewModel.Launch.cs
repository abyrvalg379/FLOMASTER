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
        // ============ RESUME + OCIO-ОВЕРРАЙДЫ КОРНЕЙ ============

        /// <summary>Resume-чип виден: есть запись LastLaunch и чип не выключен в BEHAVIOUR.</summary>
        public bool ResumeVisible => _config.ShowResumeChip && _config.LastLaunch != null;

        /// <summary>Подпись чипа: «Resume: Maya · shot_010_v012.ma» (без файла — имя OCIO).</summary>
        public string ResumeLabel
        {
            get
            {
                var l = _config.LastLaunch;
                if (l == null) return "";
                var tail = string.IsNullOrEmpty(l.FilePath) ? l.OcioName : Path.GetFileName(l.FilePath);
                return $"Resume: {l.PresetName} · {tail}";
            }
        }

        /// <summary>Имя пресета последнего запуска — для иконки Resume-чипа.</summary>
        public string LastLaunchPresetName => _config.LastLaunch?.PresetName ?? "";

        /// <summary>Показывать Resume-чип (BEHAVIOUR); выкл — чип скрыт, запись LastLaunch живёт.</summary>
        public bool ShowResumeChip
        {
            get => _config.ShowResumeChip;
            set
            {
                _config.ShowResumeChip = value;
                _store.Save(_config);
                OnPropertyChanged();
                OnPropertyChanged(nameof(ResumeVisible));
            }
        }

        /// <summary>Запись последнего запуска — только после успешного Process.Start И только
        /// полноценного (с файлом). Деградированный app-only запуск приложение поднимает,
        /// но запись не трогает — чип «возврата к работе» переживает пропадание файла
        /// (решение владельца, вариант B).</summary>
        public void RecordLaunch(string presetName, string? ocioName, string? filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return;
            _config.LastLaunch = new LastLaunchInfo
            {
                PresetName = presetName,
                OcioName = ocioName ?? "",
                FilePath = filePath,
                Timestamp = DateTime.Now
            };
            _store.Save(_config);
            OnPropertyChanged(nameof(ResumeVisible));
            OnPropertyChanged(nameof(ResumeLabel));
        }

        /// <summary>Resume: восстановить связку (app + OCIO + файл) и запустить.
        /// Файл удалён — запуск без файла; конфиг удалён — No OCIO + предупреждение.</summary>
        public void ResumeLastLaunch()
        {
            var last = _config.LastLaunch;
            if (last == null) return;
            var preset = Presets.FirstOrDefault(p => p.Name == last.PresetName);
            if (preset == null)
            {
                StatusText = $"Resume: app '{last.PresetName}' not found";
                Logger.Log("Resume", $"app '{last.PresetName}' not found", "warn");
                return;
            }

            SelectedPreset = preset;
            if (!string.IsNullOrEmpty(last.OcioName))
            {
                var ocio = OcioConfigs.FirstOrDefault(o => o.Name == last.OcioName);
                if (ocio == null)
                {
                    StatusText = $"Resume: OCIO '{last.OcioName}' not found";
                    return;
                }
                SelectedOcio = ocio;
            }

            if (!string.IsNullOrEmpty(last.FilePath) && !File.Exists(last.FilePath))
            {
                LaunchCommand.Execute(null);
                if (StatusText.StartsWith("Launched:")) StatusText += " (file missing, launched app only)";
                return;
            }
            if (string.IsNullOrEmpty(last.FilePath))
            {
                LaunchCommand.Execute(null);
                return;
            }
            OpenProjectFileWith(preset, last.FilePath);
        }

        /// <summary>Preflight-предупреждение для файлового запуска ("; " или ""), "" — всё ок.
        /// Считается ПОСЛЕ переключения OCIO корня — проверяется фактический конфиг.</summary>
        private string PreflightFor(string filePath)
        {
            if (!_config.PreflightEnabled) return "";
            var root = UiHelper.FindDeepestProjectRoot(filePath, _config.ProjectRoots);
            var warn = UiHelper.PreflightCheck(filePath, root, SelectedOcio?.IsNoOcio == true ? null : SelectedOcio?.Path);
            if (warn != "") Logger.Log("Preflight", warn, "warn");
            return warn;
        }

        // Quick commands for selected app
        public ObservableCollection<QuickCommand> QuickCommands { get; } = new();

        // ============ METHODS ============

        internal bool LastLaunchSucceeded { get; private set; }

        private readonly Dictionary<Preset, string> _lastOcio = new();
        public string OcioLabel(Preset preset) => _lastOcio.TryGetValue(preset, out var report)
            ? "Last: " + report.Split('\n')[0]
            : "Selected: " + (SelectedOcio?.Name ?? "No selection");
        public string SelectedLaunchInfo => SelectedPreset == null ? "" : OcioInfo(SelectedPreset);
        public string OcioInfo(Preset preset)
        {
            var selected = SelectedOcio?.Name ?? "No selection";
            return _lastOcio.TryGetValue(preset, out var report)
                ? $"Selected: {selected}\nLast launch: {report}"
                : $"Selected: {selected}";
        }

        private string? LaunchConfigName => (_launch as LaunchService)?.AppliedName ?? SelectedOcio?.Name;

        private void CaptureOcio(Preset preset)
        {
            if (_launch is not LaunchService service || service.LastOcio == null) return;
            var warning = string.IsNullOrEmpty(service.LastWarning) ? "" : $" · ⚠ {service.LastWarning}";
            _lastOcio[preset] = service.LastOcio + warning;
            StatusText += " · " + service.LastOcio.Split('\n')[0] + warning;
            OnPropertyChanged(nameof(SelectedLaunchInfo));
        }

        private void LaunchSelectedApp()
        {
            LastLaunchSucceeded = false;
            if (SelectedPreset == null) { StatusText = "No app selected"; return; }

            // вшитые аргументы пресета (NukeX: --nukex) всегда едут впереди пользовательских
            var args = SelectedPreset.CombineArgs(ArgsText);
            // env профиля — только пока запускается его же пресет, иначе чужой env утечёт в другой DCC
            var env = _lastAppliedProfile != null && _lastAppliedProfile.PresetName == SelectedPreset.Name
                ? EnvText ?? ""
                : "";
            ApplyLaunchOptions(); // галочки настроек запуска — без перезапуска
            var error = _launch.Launch(SelectedPreset.Exe, SelectedPreset.Name, SelectedOcio, SelectedPreset.RoleOverrides, args, env, NukeOcioInject);
            if (error != null)
            {
                StatusText = error == "App not found" ? error : $"Launch error: {error}";
                Logger.Log("Launch", error, "error");
                return;
            }

            LastLaunchSucceeded = true;
            PulseState(LauncherState.Launching); // точка статус-бара гаснет через 3с

            Logger.Log(SelectedPreset.Name, SelectedPreset.Exe, LaunchConfigName ?? "", args);
            var hint = OcioMissingHint();
            StatusText = string.IsNullOrEmpty(args) ? $"Launched: {SelectedPreset.Name}" : $"Launched: {SelectedPreset.Name} + {args}";
            if (hint != "") StatusText += " — " + hint;
            CaptureOcio(SelectedPreset);

            // Add to recent if file opened
            string? openedFile = null;
            if (!string.IsNullOrEmpty(args) && args.Contains("\""))
            {
                var match = System.Text.RegularExpressions.Regex.Match(args, "\"([^\"]+)\"");
                if (match.Success && File.Exists(match.Groups[1].Value))
                {
                    openedFile = match.Groups[1].Value;
                    AddRecentFile(openedFile);
                }
            }
            RecordLaunch(SelectedPreset.Name, LaunchConfigName, openedFile); // успешный старт с файлом — Resume-чип
        }

        private string OcioMissingHint() =>
            SelectedOcio is { IsNoOcio: false } && !File.Exists(SelectedOcio.Path)
                ? $"OCIO '{SelectedOcio.Name}' unavailable. Restore the file or choose another configuration."
                : "";

        private void AddPreset()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Select executable", Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*" };
            if (dialog.ShowDialog() != true) return;
            AddPresetFromExe(dialog.FileName);
        }

        /// <summary>Запуск пресета сразу с квик-командой: одноразовые аргументы, ArgsText не загрязняется.</summary>
        public void LaunchPresetWithCommand(Preset preset, string cmd)
        {
            SelectedPreset = preset;
            var saved = ArgsText;
            ArgsText = cmd;
            try { LaunchCommand.Execute(null); }
            finally { ArgsText = saved; }
        }

        public void AddPresetFromExe(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) { StatusText = "Executable not found"; return; }
            var defaultName = Path.GetFileNameWithoutExtension(exePath);
            var name = UiHelper.ShowInputDialog("New preset", "Preset name:", defaultName);
            if (string.IsNullOrWhiteSpace(name)) return;
            var preset = new Preset { Name = name, Exe = exePath };
            _config.Presets.Add(preset);
            _store.Save(_config);
            Presets.Add(preset);
            StatusText = $"Added: {name}";
        }

        public void OpenProjectFile(string filePath) =>
            OpenFile(filePath, FindPresetForExtension(Presets, filePath) ?? SelectedPreset, true);

        public void OpenProjectFileWith(Preset target, string filePath) => OpenFile(filePath, target, true);

        public void OpenRecentFile(string filePath) => OpenFile(filePath, FindPresetForExtension(Presets, filePath) ?? SelectedPreset, false);

        private void OpenFile(string filePath, Preset? target, bool updateRecent)
        {
            LastLaunchSucceeded = false;
            if (!File.Exists(filePath))
            {
                StatusText = $"File not found: {filePath}. Check the drive or reconnect the share.";
                RefreshRecentFiles();
                RefreshJumpList();
                return;
            }
            if (target == null) { StatusText = "Select an app first"; return; }
            if (!File.Exists(target.Exe)) { StatusText = $"App not found: {target.Exe}. Rescan applications."; return; }

            try
            {
                var context = FileLaunchContext.Resolve(_config, filePath);
                var ocioSwitch = ApplyProjectRootOcio(context);
                var preflight = PreflightFor(context.File);
                ApplyLaunchOptions();
                var error = context.Launch(_launch, target, SelectedOcio, NukeOcioInject);
                if (error != null)
                {
                    StatusText = $"Open error: {error}";
                    Logger.Log("Open", error, "error");
                    return;
                }
                LastLaunchSucceeded = true;
                var routed = !ReferenceEquals(SelectedPreset, target);
                if (routed) SelectedPreset = target;
                Logger.Log(target.Name, target.Exe, LaunchConfigName ?? "", $"open: {context.File}");
                if (updateRecent) AddRecentFile(context.File);
                else RefreshRecentFiles();
                RecordLaunch(target.Name, LaunchConfigName, context.File);
                StatusText = $"Opened: {Path.GetFileName(context.File)}"
                    + (routed ? $" → {target.Name}" : "")
                    + (ocioSwitch == null || LaunchConfigName != SelectedOcio?.Name ? "" : $" · {ocioSwitch}")
                    + (string.IsNullOrWhiteSpace(context.ProjectEnv) ? "" :
                        $" · project env: {Path.GetFileName(UiHelper.NormalizePath(context.EnvRoot))}")
                    + (preflight == "" ? "" : $" · ⚠ {preflight}");
                CaptureOcio(target);
            }
            catch (Exception ex)
            {
                StatusText = $"Open error: {ex.Message}";
                Logger.Log("Open", ex.Message, "error");
            }
        }

        private void AddQuickCommand(string cmd)
        {
            var current = ArgsText?.Trim() ?? "";
            ArgsText = string.IsNullOrEmpty(current) ? cmd : $"{current} {cmd}";
        }

        private void AddRecentFile(string filePath)
        {
            var existing = _config.RecentFiles.FirstOrDefault(r => r.Path == filePath);
            if (existing != null)
            {
                existing.LastOpened = DateTime.Now; // обновление времени — порядок списка не меняем
            }
            else
            {
                _config.RecentFiles.Insert(0, new RecentEntry { Path = filePath, LastOpened = DateTime.Now });
                if (_config.RecentFiles.Count > 20) _config.RecentFiles.RemoveAt(_config.RecentFiles.Count - 1);
            }
            _store.Save(_config);
            RefreshRecentFiles();
            RefreshJumpList(); // recent — главный источник пунктов jumplist
        }

        public ICommand CleanRecentCommand => new RelayCommand(_ => CleanRecent());

        internal static int RemoveUnavailable(List<RecentEntry> history, IEnumerable<string> confirmed,
            Func<string, bool> exists)
        {
            var allowed = new HashSet<string>(confirmed, StringComparer.OrdinalIgnoreCase);
            return history.RemoveAll(r => allowed.Contains(r.Path) && !exists(r.Path));
        }

        internal void CleanRecent()
        {
            RefreshRecentFiles();
            var missing = RecentFiles.Where(r => !r.Available).Select(r => r.Path).ToArray();
            RefreshJumpList();
            if (missing.Length == 0) { StatusText = "All recent files are available"; return; }
            var prompt = $"Remove {missing.Length} unavailable entries from Recent?\n" +
                "Disconnected drives may be temporary. Files and pins will not be deleted.\n\n" +
                string.Join("\n", missing.Take(5)) + (missing.Length > 5 ? "\n…" : "");
            if (MessageBox.Show(prompt, "FLOMASTER", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            { StatusText = "History unchanged"; return; }
            int count = RemoveUnavailable(_config.RecentFiles, missing, File.Exists);
            if (count > 0) _store.Save(_config);
            RefreshRecentFiles();
            RefreshJumpList();
            StatusText = $"Removed {count} unavailable entries from Recent";
        }

        private void ClearRecentFiles()
        {
            if (MessageBox.Show("Clear all recent files?", "FLOMASTER",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            { StatusText = "History unchanged"; return; }
            _config.RecentFiles.Clear();
            _store.Save(_config);
            RefreshRecentFiles();
            RefreshJumpList();
            StatusText = "Recent files cleared";
        }

        private void RefreshRecentFiles()
        {
            RecentFiles.Clear();
            foreach (var r in _config.RecentFiles.Take(20))
                RecentFiles.Add(new RecentEntry { Path = r.Path, LastOpened = r.LastOpened, Available = File.Exists(r.Path) });
        }

        /// <summary>Зеркало конфигового pin-списка в ObservableCollection (окно слушает CollectionChanged).</summary>

        private void RefreshQuickCommands()
        {
            QuickCommands.Clear();
            if (SelectedPreset == null) return;
            foreach (var (cmd, desc) in GetCommandsForApp(SelectedPreset.Name.ToLower()))
                QuickCommands.Add(new QuickCommand { Cmd = cmd, Desc = desc });
        }

        public List<(string cmd, string desc)> GetCommandsForApp(string appName)
        {
            if (appName.Contains("blender") || appName.Contains("k-cycles"))
                return new() { ("--factory-startup", "Clean start (no addons)"), ("--debug-gpu", "GPU diagnostics"), ("--debug-cycles", "Cycles debug"), ("-b \"{file}\" -o \"{out}\" -f 1", "Background render"), ("--python-expr \"import bpy; bpy.context.scene.render.resolution_percentage = 25\"", "Quick preview (25%)") };
            if (appName.Contains("maya"))
                return new() { ("-batch", "Batch mode (no GUI)"), ("-command \"cmds.polyCube()\"", "Execute MEL command"), ("-proj \"{path}\"", "Set project path") };
            if (appName.Contains("houdini"))
                return new() { ("-batch", "Batch mode (no GUI)"), ("-foreground", "Don't fork process") };
            if (appName.Contains("nuke"))
                return new() { ("-t", "Terminal mode (no GUI)"), ("-x \"{file}\" -F 1-100", "Render frame range from script") };
            if (appName.Contains("unreal"))
                return new() { ("-game", "Standalone game mode"), ("-log", "Show log window"), ("-renderoffscreen", "Render without GUI"), ("-nullrhi", "No rendering (headless)") };
            return new();
        }

        /// <summary>Подсказка плитки/профиля по семейству DCC. Nuke — единственный поддержанный
        /// DCC, где после запуска нужен ручной шаг: env var даёт и лочит конфиг, но режим
        /// проекта (нативный/OCIO) хранится в скрипте и по умолчанию нативный.</summary>
        public static string? GetHintForApp(string appName)
        {
            if (appName.Contains("nuke"))
                return "Nuke: set Project Settings → Color → color management to OCIO once per script — the env var only provides and locks the config";
            return null;
        }
    }
}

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
    public class MainViewModel : ViewModelBase
    {
        private Config _config;
        private string _statusText = "Ready";
        private string _argsText = "";
        private Preset _selectedPreset;
        private OcioConfig _selectedOcio;
        private string _selectedTheme;
        private bool _recentPanelVisible;
        private bool _argsPanelVisible;
        private bool _settingsPanelVisible;
        private bool _rolesPanelVisible;
        private bool _profilesPanelVisible;
        private bool _projectsPanelVisible;
        private string _browserSearchText = "";
        private string _selectedBrowserRoot;
        private bool _autoStartEnabled;
        private bool _topMostEnabled;
        private bool _animationEnabled;
        private string _ocioWarningsText = "";
        private string _ocioOverrideWarnings = "";

        // Роли, значимые для пайплайна (порядок = порядок строк в UI)
        private static readonly string[] RoleUiOrder = { "scene_linear", "rendering", "data", "default_byte", "texture_paint", "reference" };

        // Collections
        public ObservableCollection<Preset> Presets { get; } = new();
        public ObservableCollection<OcioConfig> OcioConfigs { get; } = new();
        public ObservableCollection<Profile> Profiles { get; } = new();
        public ObservableCollection<string> ProjectRoots { get; } = new();
        public ObservableCollection<string> LogEntries { get; } = new();
        public ObservableCollection<RecentEntry> RecentFiles { get; } = new();

        /// <summary>Закреплённые файлы проектов (зеркало конфига): мутация → окно пересобирает список.</summary>
        public ObservableCollection<string> PinnedProjectFiles { get; } = new();

        // Commands
        public ICommand LaunchCommand { get; private set; }
        public ICommand AddPresetCommand { get; private set; }
        public ICommand AddOcioCommand { get; private set; }
        public ICommand RemoveOcioCommand { get; private set; }
        public ICommand ClearArgsCommand { get; private set; }
        public ICommand AddScanPathCommand { get; private set; }
        public ICommand RescanCommand { get; private set; }
        public ICommand ViewLogCommand { get; private set; }
        public ICommand CheckNowCommand { get; private set; }
        public ICommand OpenLogsFolderCommand { get; private set; }
        public ICommand RemoveScanPathCommand { get; private set; }
        public ICommand CreateShortcutCommand { get; private set; }
        public ICommand CreateDesktopShortcutCommand { get; private set; }
        public ICommand OpenRecentFileCommand { get; private set; }
        public ICommand QuickCommandCommand { get; private set; }
        public ICommand ResetRolesCommand { get; private set; }
        public ICommand UpdateCommand { get; private set; }
        public ICommand ToggleNotesCommand { get; private set; }
        public ICommand OpenFullNotesCommand { get; private set; }
        public ICommand ClearRecentCommand { get; private set; }
        public ICommand TogglePinProjectFileCommand { get; private set; }
        public ICommand DeletePresetCommand { get; private set; }
        public ICommand SaveProfileCommand { get; private set; }
        public ICommand ApplyProfileCommand { get; private set; }
        public ICommand DeleteProfileCommand { get; private set; }
        public ICommand AddProjectRootCommand { get; private set; }
        public ICommand RemoveProjectRootCommand { get; private set; }
        public ICommand OpenProjectCommand { get; private set; }
        public ICommand ExportSettingsCommand { get; private set; }
        public ICommand ImportSettingsCommand { get; private set; }
        public ICommand SetSyncFolderCommand { get; private set; }
        public ICommand SyncImportCommand { get; private set; }
        public ICommand ToggleHotkeyRecordCommand { get; private set; }

        private readonly IConfigStore _store;
        private readonly IOcioService _ocio;
        private readonly ILaunchService _launch;

        /// <summary>Ручной DI без контейнеров: composition root — MainWindow.</summary>
        public MainViewModel(IConfigStore store, IOcioService ocio, ILaunchService launch)
        {
            _store = store;
            _ocio = ocio;
            _launch = launch;
            _config = _store.Load();
            // битое сочетание (ручная правка конфига) — откат к дефолту, чтобы UI и сервис не расходились
            if (Services.HotkeyParser.Parse(_config.Hotkey) == null) _config.Hotkey = Services.HotkeyParser.Default;
            // пресеты старых сканов без версии в имени («Blender» ×2) — плитки-близнецы;
            // подтягиваем версию из exe, конфиг переписываем только если что-то изменилось
            SelfHealPresetNames();
            Services.Logger.MinLevel = _config.LogLevel;
            Logger.Log("ViewModel", "Config loaded", "info");
            UpdateService.CleanupOldInstall();
            StartUpdateCheck();

            if (_config.Presets.Count == 0)
                RescanApps();

            // периодический чек обновлений у висящего в трее инстанса: раз в 6 часов,
            // выключается той же галкой CheckUpdates, при активном баннере не дёргается
            _updateTimer.Tick += (_, _) => StartUpdateCheck();
            _updateTimer.Start();

            RefreshPresets();
            RefreshOcioConfigs();
            RefreshRecentFiles();
            RefreshProfiles();
            RefreshProjectRoots();
            SyncPinnedProjectFiles();

            // папка-синк: любое изменение экспортируемого состояния — отложенный пуш
            Profiles.CollectionChanged += (_, _) => ScheduleSyncPush();
            ProjectRoots.CollectionChanged += (_, _) => ScheduleSyncPush();
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(SelectedTheme) or nameof(AnimationEnabled) or nameof(TopMostEnabled)
                    or nameof(CheckUpdatesEnabled) or nameof(HotkeyEnabled) or nameof(Hotkey) or nameof(EnLayoutEnabled)
                    or nameof(NukeOcioInject) or nameof(NumLockEnabled) or nameof(EnLayoutAllApps))
                    ScheduleSyncPush();
            };
            _syncPushTimer.Tick += (_, _) => { _syncPushTimer.Stop(); if (_syncDirty) PushSyncNow(); };

            // стартовый пуш своего файла + скан чужих (папка не задана — молча)
            _ = CheckSyncAsync(); // fire-and-forget: ошибки синка не должны падать в UI-поток, их ловит try/catch внутри

            // Init themes
            foreach (var key in ThemeManager.ThemeOrder)
                Themes.Add(ThemeManager.Themes[key].Name);

            // Init commands
            LaunchCommand = new RelayCommand(_ => LaunchSelectedApp());
            AddPresetCommand = new RelayCommand(_ => AddPreset());
            AddOcioCommand = new RelayCommand(_ => AddOcioConfig());
            RemoveOcioCommand = new RelayCommand(_ => RemoveOcioConfig(), _ => OcioConfigs.Count > 1 && SelectedOcio?.IsNoOcio != true);
            ClearArgsCommand = new RelayCommand(_ => ArgsText = "");
            AddScanPathCommand = new RelayCommand(_ => AddScanPath());
            RescanCommand = new RelayCommand(_ => RescanApps());
            ViewLogCommand = new RelayCommand(_ => RefreshLogEntries());
            CheckNowCommand = new RelayCommand(_ => RunUpdateCheckCore(initialDelay: false));
            OpenLogsFolderCommand = new RelayCommand(_ => OpenLogsFolder());
            RemoveScanPathCommand = new RelayCommand<string>(path =>
            {
                if (path == null || !_config.ScanPaths.Remove(path)) return;
                _store.Save(_config);
                OnPropertyChanged(nameof(ScanPaths));
                StatusText = "Scan path removed";
            });
            CreateShortcutCommand = new RelayCommand(_ => CreateShortcut());
            CreateDesktopShortcutCommand = new RelayCommand(_ => CreateDesktopShortcut());
            OpenRecentFileCommand = new RelayCommand<string>(file => OpenRecentFile(file));
            QuickCommandCommand = new RelayCommand<string>(cmd => AddQuickCommand(cmd));
            ResetRolesCommand = new RelayCommand(_ => ResetRoleOverrides(), _ => SelectedPreset?.RoleOverrides is { Count: > 0 });
            UpdateCommand = new RelayCommand(_ => ApplyUpdate(), _ => UpdateReady);
            ToggleNotesCommand = new RelayCommand(_ => UpdateNotesVisible = !UpdateNotesVisible, _ => HasUpdateNotes);
            OpenFullNotesCommand = new RelayCommand(_ => OpenFullNotes(), _ => UpdateHtmlUrl != null);
            ClearRecentCommand = new RelayCommand(_ => ClearRecentFiles());
            TogglePinProjectFileCommand = new RelayCommand<string>(TogglePinProjectFile);
            DeletePresetCommand = new RelayCommand<Preset>(preset =>
            {
                if (preset == null) return;
                if (MessageBox.Show($"Delete preset \"{preset.Name}\"?", "FLOMASTER",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                _config.Presets.Remove(preset);
                _store.Save(_config);
                if (SelectedPreset == preset) SelectedPreset = Presets.FirstOrDefault();
                RefreshPresets();
                StatusText = $"Preset deleted: {preset.Name}";
                Logger.Log("Config", $"Preset deleted: {preset.Name}", "info");
            });
            SaveProfileCommand = new RelayCommand(_ => SaveProfile());
            ApplyProfileCommand = new RelayCommand<Profile>(p => ApplyProfile(p));
            DeleteProfileCommand = new RelayCommand<Profile>(p => DeleteProfile(p));
            AddProjectRootCommand = new RelayCommand(_ => AddProjectRoot());
            RemoveProjectRootCommand = new RelayCommand<string>(p => RemoveProjectRoot(p));
            OpenProjectCommand = new RelayCommand<string>(p => { if (p != null) OpenProjectFile(p); });
            ExportSettingsCommand = new RelayCommand(_ => ExportSettings());
            ImportSettingsCommand = new RelayCommand(_ => ImportSettings());
            SetSyncFolderCommand = new RelayCommand(_ => SetSyncFolder());
            SyncImportCommand = new RelayCommand(_ => ImportSyncedSettings(), _ => SyncPendingVisible);
            ToggleHotkeyRecordCommand = new RelayCommand(_ => HotkeyRecording = !HotkeyRecording);

            // Init state
            _selectedTheme = ThemeManager.GetTheme(_config.Theme).Name;
            _topMostEnabled = _config.TopMostEnabled;
            _animationEnabled = _config.AnimationEnabled;
            _autoStartEnabled = IsAutoStartEnabled();

            // выбор OCIO уже сделан в RefreshOcioConfigs (дефолт из конфига);
            // перебивать поле первым элементом нельзя — первым стоит псевдо-конфиг NO OCIO
            if (Presets.Count > 0)
                SelectedPreset = Presets.FirstOrDefault();

            StatusText = "Ready";
        }

        // ============ PROPERTIES ============

        public string StatusText { get => _statusText; set => SetProperty(ref _statusText, value); }
        public string ArgsText { get => _argsText; set => SetProperty(ref _argsText, value); }

        private string _envText = "";
        private Profile? _lastAppliedProfile;

        /// <summary>ENV применённого профиля, «KEY=VALUE» построчно. Эфемерное, как ArgsText:
        /// персист при SaveProfile; при запуске берётся только если пресет ещё профильный.</summary>
        public string EnvText { get => _envText; set => SetProperty(ref _envText, value); }

        // ---- Статус-бар: состояние лаунчера (точка Ready зелёная / Launching-Scanning оранжевая) ----

        private LauncherState _state = LauncherState.Ready;
        private readonly System.Windows.Threading.DispatcherTimer _pulseTimer =
            new() { Interval = TimeSpan.FromSeconds(3) };

        /// <summary>Состояние для статус-бара.</summary>
        public LauncherState State
        {
            get => _state;
            set { if (SetProperty(ref _state, value)) OnPropertyChanged(nameof(IsBusy)); }
        }

        /// <summary>Длительная операция идёт — тонкий индикатор прогресса в статус-баре.</summary>
        public bool IsBusy => _state != LauncherState.Ready;

        /// <summary>Краткая операция (запуск DCC): точка вспыхивает и гаснет через 3с.</summary>
        private void PulseState(LauncherState state)
        {
            State = state;
            _pulseTimer.Stop();
            _pulseTimer.Tick += PulseBack;
            _pulseTimer.Start();
        }

        private void PulseBack(object? s, EventArgs e)
        {
            _pulseTimer.Stop();
            _pulseTimer.Tick -= PulseBack;
            State = LauncherState.Ready;
        }
        public Preset SelectedPreset { get => _selectedPreset; set { if (SetProperty(ref _selectedPreset, value)) { RefreshQuickCommands(); RebuildRoleRows(); } } }
        public OcioConfig SelectedOcio
        {
            get => _selectedOcio;
            set
            {
                if (SetProperty(ref _selectedOcio, value))
                {
                    UpdateOcioRoles();
                    RebuildRoleRows();
                    OnPropertyChanged(nameof(NoOcioActive));
                    OnPropertyChanged(nameof(CurrentOcioName));
                }
            }
        }

        /// <summary>Выбран псевдо-конфиг NO OCIO: дашборд прячет роли и показывает «application defaults».</summary>
        public bool NoOcioActive => SelectedOcio?.IsNoOcio == true;

        // Валидация выбранного OCIO: ключевые роли + предупреждения (строка для UI)
        public string OcioWarningsText { get => _ocioWarningsText; set => SetProperty(ref _ocioWarningsText, value); }

        // Переопределения ролей пресета (строки ROLES в главном окне)
        public ObservableCollection<OcioRoleRow> OcioRoleRows { get; } = new();
        public string OcioOverrideWarnings { get => _ocioOverrideWarnings; set => SetProperty(ref _ocioOverrideWarnings, value); }

        public string VersionLabel =>
            "v" + string.Join(".", (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version
                                    ?? new Version(2, 3, 2)).ToString().Split('.').Take(3));
        public string SelectedTheme
        {
            get => _selectedTheme;
            set
            {
                if (SetProperty(ref _selectedTheme, value) && value != null)
                {
                    // Find theme key from name
                    foreach (var key in ThemeManager.ThemeOrder)
                    {
                        if (ThemeManager.Themes[key].Name == value)
                        {
                            _config.Theme = key;
                            _store.Save(_config);
                            Logger.Log("Theme", $"Changed to: {value}", "info");
                            break;
                        }
                    }
                }
            }
        }
        public bool RecentPanelVisible { get => _recentPanelVisible; set => SetProperty(ref _recentPanelVisible, value); }
        public bool ArgsPanelVisible { get => _argsPanelVisible; set => SetProperty(ref _argsPanelVisible, value); }
        public bool SettingsPanelVisible { get => _settingsPanelVisible; set => SetProperty(ref _settingsPanelVisible, value); }
        public bool RolesPanelVisible { get => _rolesPanelVisible; set => SetProperty(ref _rolesPanelVisible, value); }
        public bool ProfilesPanelVisible { get => _profilesPanelVisible; set => SetProperty(ref _profilesPanelVisible, value); }
        public bool ProjectsPanelVisible { get => _projectsPanelVisible; set => SetProperty(ref _projectsPanelVisible, value); }
        public bool AutoStartEnabled
        {
            get => _autoStartEnabled;
            set
            {
                if (SetProperty(ref _autoStartEnabled, value))
                {
                    SetAutoStart(value);
                    StatusText = value ? "Auto-start enabled" : "Auto-start disabled";
                }
            }
        }

        public bool TopMostEnabled
        {
            get => _topMostEnabled;
            set
            {
                if (SetProperty(ref _topMostEnabled, value))
                {
                    _config.TopMostEnabled = value;
                    _store.Save(_config);
                    StatusText = value ? "Always on top" : "Normal mode";
                }
            }
        }

        // ——— Обновления ———

        private string _updateInfoText = "";
        private bool _updateReady;
        private bool _checkingUpdates;
        private string? _updateTag;
        private string? _updateUrl;
        private string? _updatePath;
        private string? _updateHtmlUrl;
        private string _updateNotes = "";
        private bool _updateActive;
        private double _updateProgress;
        private bool _updateProgressIndeterminate;
        private bool _updateNotesVisible;

        /// <summary>Проверять обновления при старте (отключается в Settings).</summary>
        public bool CheckUpdatesEnabled
        {
            get => _config.CheckUpdates;
            set
            {
                _config.CheckUpdates = value;
                _store.Save(_config);
                OnPropertyChanged();
                Logger.Log("Update", $"Auto-check {(value ? "enabled" : "disabled")}", "info");
                if (value) StartUpdateCheck();
            }
        }

        /// <summary>Старт свёрнутым в трей: окна не показываются до хоткея/клика по трею.</summary>
        public bool StartMinimized
        {
            get => _config.StartMinimized;
            set { _config.StartMinimized = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Дашборд на WebView2 (beta): false — классический OverlayWindow. Переключатель в настройках.</summary>
        public bool DashboardHtmlEnabled
        {
            get => _config.DashboardHtmlEnabled;
            set { _config.DashboardHtmlEnabled = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Классический виджет MainWindow (LEGACY, заморожен): false — компакт-дашборд. General.</summary>
        public bool ClassicWidgetEnabled
        {
            get => _config.ClassicWidgetEnabled;
            set { _config.ClassicWidgetEnabled = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Отступ компакта от верха/низа рабочей области (APPEARANCE); применяется на лету.</summary>
        public double CompactMarginVertical
        {
            get => _config.CompactMarginVertical;
            set { _config.CompactMarginVertical = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Отступ компакта от правого края рабочей области (APPEARANCE); применяется на лету.</summary>
        public double CompactMarginRight
        {
            get => _config.CompactMarginRight;
            set { _config.CompactMarginRight = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Сохранялись ли bounds компакта (иначе дефолт — полоса у правого края).</summary>
        public bool HasCompactBounds => _config.CompactWidth > 0 && _config.CompactHeight > 0;

        /// <summary>Сохранённые bounds компакта (DIP).</summary>
        public (double Left, double Top, double Width, double Height) CompactBounds =>
            (_config.CompactLeft, _config.CompactTop, _config.CompactWidth, _config.CompactHeight);

        /// <summary>Запомнить место/размер компакта — переживает перезапуск.</summary>
        public void SaveCompactBounds(double left, double top, double width, double height)
        {
            _config.CompactLeft = left;
            _config.CompactTop = top;
            _config.CompactWidth = width;
            _config.CompactHeight = height;
            _store.Save(_config);
        }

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
            string warn = "";
            if (!string.IsNullOrEmpty(last.OcioName))
            {
                var ocio = OcioConfigs.FirstOrDefault(o => o.Name == last.OcioName);
                if (ocio != null) SelectedOcio = ocio;
                else
                {
                    // конфиг удалён — No OCIO + предупреждение (реальный кейс: удалили ocio-папку)
                    var noOcio = OcioConfigs.FirstOrDefault(o => o.IsNoOcio);
                    if (noOcio != null) SelectedOcio = noOcio;
                    warn = $" — OCIO '{last.OcioName}' not found, using No OCIO";
                    Logger.Log("Resume", $"OCIO '{last.OcioName}' not found, falling back to No OCIO", "warn");
                }
            }

            if (!string.IsNullOrEmpty(last.FilePath) && !File.Exists(last.FilePath))
            {
                LaunchCommand.Execute(null);
                StatusText = "file missing, launching app only" + warn;
                return;
            }
            if (string.IsNullOrEmpty(last.FilePath))
            {
                LaunchCommand.Execute(null);
                if (warn != "") StatusText += warn;
                return;
            }
            OpenProjectFileWith(preset, last.FilePath);
        }

        /// <summary>Мапа OCIO-оверрайдов корней (путь → имя конфига) — для UI/ребилда маркеров.</summary>
        public Dictionary<string, string> ProjectRootOcio => _config.ProjectRootOcio;

        /// <summary>Назначенный корню OCIO-конфиг (null — нет оверрайда).</summary>
        public string? GetProjectRootOcio(string root)
        {
            _config.ProjectRootOcio ??= new(); // гард: конфиг без поля/с null (свежая установка)
            return root != null && _config.ProjectRootOcio.TryGetValue(root, out var v) && !string.IsNullOrEmpty(v)
                ? v : null;
        }

        /// <summary>Назначить/снять OCIO-оверрайд корня (null/пусто — снять).</summary>
        public void SetProjectRootOcio(string root, string? ocioName)
        {
            if (string.IsNullOrEmpty(root)) return;
            _config.ProjectRootOcio ??= new(); // гард: конфиг без поля/с null (свежая установка)
            if (string.IsNullOrEmpty(ocioName)) _config.ProjectRootOcio.Remove(root);
            else _config.ProjectRootOcio[root] = ocioName;
            _store.Save(_config);
            OnPropertyChanged(nameof(ProjectRootOcio)); // маркер на чипе корня перестраивается
        }

        /// <summary>OCIO-оверрайд корня при открытии файла: самый глубокий корень с назначением,
        /// переключение ДО запуска. Возвращает фрагмент статуса либо null (нет/битый/уже тот).</summary>
        private string? ApplyProjectRootOcio(string filePath)
        {
            _config.ProjectRootOcio ??= new(); // гард: конфиг без поля/с null (свежая установка)
            var root = UiHelper.FindDeepestProjectRoot(filePath, _config.ProjectRootOcio.Keys);
            if (root == null) return null;
            var name = _config.ProjectRootOcio[root];
            var cfg = OcioConfigs.FirstOrDefault(o => o.Name == name);
            if (cfg == null)
            {
                // битая запись (конфиг удалён) — молча игнорируем, только варнинг в лог
                Logger.Log("OCIO", $"Project root override: config '{name}' not found for '{root}'", "warn");
                return null;
            }
            if (SelectedOcio?.Name == cfg.Name) return null;
            SelectedOcio = cfg;
            var project = Path.GetFileName(UiHelper.NormalizePath(root));
            var msg = $"OCIO switched to {cfg.Name} for project {project}";
            Logger.Log("OCIO", msg, "info");
            return msg;
        }

        /// <summary>Мапа env-блоков корней (shot-контекст) — для UI/ребилда маркеров.</summary>
        public Dictionary<string, string> ProjectRootEnv => _config.ProjectRootEnv;

        /// <summary>Env-блок корня ("" — не настроен).</summary>
        public string GetProjectRootEnv(string root)
        {
            _config.ProjectRootEnv ??= new(); // гард: конфиг без поля/с null (свежая установка)
            return root != null && _config.ProjectRootEnv.TryGetValue(root, out var v) ? v ?? "" : "";
        }

        /// <summary>Назначить/снять env-блок корня (null/пусто — снять).</summary>
        public void SetProjectRootEnv(string root, string? env)
        {
            if (string.IsNullOrEmpty(root)) return;
            _config.ProjectRootEnv ??= new(); // гард: конфиг без поля/с null (свежая установка)
            if (string.IsNullOrWhiteSpace(env)) _config.ProjectRootEnv.Remove(root);
            else _config.ProjectRootEnv[root] = env;
            _store.Save(_config);
            OnPropertyChanged(nameof(ProjectRootEnv)); // маркер на чипе корня перестраивается
        }

        /// <summary>Env-контекст корня (shot-контекст): блок «KEY=VALUE» самого глубокого корня
        /// с настройкой применяется к psi поверх системного окружения (ДО OCIO — конфиг главнее).
        /// Возвращает фрагмент статуса либо null (env корня не настроен).</summary>
        private string? ApplyProjectRootEnv(string filePath, ProcessStartInfo psi)
        {
            _config.ProjectRootEnv ??= new(); // гард: конфиг без поля/с null (свежая установка)
            var root = UiHelper.FindDeepestProjectRoot(filePath, _config.ProjectRootEnv.Keys);
            if (root == null) return null;
            var text = _config.ProjectRootEnv[root];
            if (string.IsNullOrWhiteSpace(text)) return null;
            LaunchService.ApplyEnv(psi, text, root, filePath);
            var project = Path.GetFileName(UiHelper.NormalizePath(root));
            Logger.Log("Env", $"Project root env applied for '{root}' ({LaunchService.ParseEnv(text).Count} vars)", "info");
            return $"project env: {project}";
        }

        /// <summary>Корень для токенов %PROJECT_ROOT% в аргументах/значениях (все корни + с env).</summary>
        private string? ProjectTokenRoot(string filePath)
        {
            _config.ProjectRootEnv ??= new(); // гард: конфиг без поля/с null (свежая установка)
            return UiHelper.FindDeepestProjectRoot(filePath, _config.ProjectRoots.Concat(_config.ProjectRootEnv.Keys));
        }

        /// <summary>Мета размер/дата в строках Projects (APPEARANCE).</summary>
        public bool ProjectFileDetailsEnabled
        {
            get => _config.ProjectFileDetailsEnabled;
            set { _config.ProjectFileDetailsEnabled = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Акцентная подсветка _vNNN в именах Projects/Recent (APPEARANCE).</summary>
        public bool HighlightFileVersionEnabled
        {
            get => _config.HighlightFileVersionEnabled;
            set { _config.HighlightFileVersionEnabled = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Адаптивная раскладка колонок дашборда (APPEARANCE); false — всегда 3 колонки.</summary>
        public bool AdaptiveLayoutEnabled
        {
            get => _config.AdaptiveLayoutEnabled;
            set { _config.AdaptiveLayoutEnabled = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Относительные ширины колонок wide-дашборда (3 star-веса, дефолт 1.25 : 1 : 1).</summary>
        public double[] DashboardColumnWeights
        {
            get
            {
                var w = _config.DashboardColumnWeights;
                if (w == null || w.Count != 3) return new[] { 1.25, 1.0, 1.0 };
                return new[] { w[0], w[1], w[2] };
            }
        }

        /// <summary>Сохранить ширины колонок wide-дашборда (перетаскивание разделителей):
        /// нормализует к сумме 3.25, пишет конфиг и уведомляет подписчиков.</summary>
        public void SaveDashboardColumnWeights(double a, double b, double c)
        {
            if (!(double.IsFinite(a) && double.IsFinite(b) && double.IsFinite(c)) || a <= 0 || b <= 0 || c <= 0) return;
            double sum = a + b + c;
            if (sum <= 0) return;
            const double total = 3.25;
            _config.DashboardColumnWeights = new List<double>
            {
                a * total / sum, b * total / sum, c * total / sum
            };
            _store.Save(_config);
            OnPropertyChanged(nameof(DashboardColumnWeights));
        }

        /// <summary>Масштаб интерфейса (1.0/1.25/1.5): окна применяют LayoutTransform при изменении.</summary>
        public double UiScale
        {
            get => _config.UiScale;
            set
            {
                var s = value <= 0 ? 1.0 : value;
                _config.UiScale = s;
                _store.Save(_config);
                OnPropertyChanged();
            }
        }

        /// <summary>Поле поиска включено (Ctrl+K / строка в дашборде).</summary>
        public bool SearchEnabled
        {
            get => _config.SearchEnabled;
            set { _config.SearchEnabled = value; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>История поисковых запросов (для дропдауна пустого поиска).</summary>
        public List<string> SearchHistoryList => _config.SearchHistory;

        /// <summary>Enter в поиске — зафиксировать запрос в истории (дедуп, cap 10).</summary>
        public void PushSearchHistory(string query)
        {
            UiHelper.PushSearchHistory(_config.SearchHistory, query);
            _store.Save(_config);
        }

        /// <summary>Масштаб статус-бара (1.0/1.3/1.6) — применяет ScaleTransform внутри самого бара.</summary>
        public double StatusBarScale
        {
            get => _config.StatusBarScale;
            set
            {
                var s = value <= 0 ? 1.0 : value;
                _config.StatusBarScale = s;
                _store.Save(_config);
                OnPropertyChanged();
            }
        }

        /// <summary>Минимальный уровень лога (debug/info/warn/error) — применяется сразу.</summary>
        public string LogLevel
        {
            get => _config.LogLevel;
            set
            {
                _config.LogLevel = value ?? "info";
                Services.Logger.MinLevel = _config.LogLevel;
                _store.Save(_config);
                OnPropertyChanged();
            }
        }

        /// <summary>Версия, которую пропустили («Пропустить версию» в настройках обновлений).</summary>
        public string SkipVersion
        {
            get => _config.SkipVersion;
            set { _config.SkipVersion = value?.Trim() ?? ""; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Папки сканирования приложений (редактируются в настройках). Копия, не живой список:
        /// ItemsSource игнорирует тот же экземпляр при PropertyChanged — обновление требует нового объекта.</summary>
        public List<string> ScanPaths => _config.ScanPaths.ToList();

        /// <summary>Текущее имя OCIO для статус-бара (NO OCIO — псевдо-конфиг).</summary>
        public string CurrentOcioName => SelectedOcio?.Name ?? Services.ConfigManager.NoOcioName;

        private void OpenLogsFolder()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "explorer.exe", $"/select,\"{Services.Logger.LogFilePath}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                StatusText = $"Log folder: {ex.Message}";
            }
        }

        /// <summary>Строка статуса обновления для Settings (пустая = не показывать).</summary>
        public string UpdateInfoText
        {
            get => _updateInfoText;
            set => SetProperty(ref _updateInfoText, value);
        }

        /// <summary>Обновление скачано и готово к установке.</summary>
        public bool UpdateReady
        {
            get => _updateReady;
            set => SetProperty(ref _updateReady, value);
        }

        /// <summary>Обновление обнаружено (баннер виден с момента обнаружения, не только на «ready»).</summary>
        public bool UpdateActive
        {
            get => _updateActive;
            private set => SetProperty(ref _updateActive, value);
        }

        /// <summary>Прогресс скачивания 0..1 (total неизвестен — бар в indeterminate).</summary>
        public double UpdateProgress
        {
            get => _updateProgress;
            private set => SetProperty(ref _updateProgress, value);
        }

        public bool UpdateProgressIndeterminate
        {
            get => _updateProgressIndeterminate;
            private set => SetProperty(ref _updateProgressIndeterminate, value);
        }

        /// <summary>Заметки релиза (body из GitHub API, почищенные от markdown-разметки).</summary>
        public string UpdateNotes
        {
            get => _updateNotes;
            private set { SetProperty(ref _updateNotes, value); OnPropertyChanged(nameof(HasUpdateNotes)); }
        }

        public bool HasUpdateNotes => !string.IsNullOrEmpty(UpdateNotes);

        /// <summary>Страница релиза на GitHub (линк «Full notes»), null — не прятать кнопку нельзя.</summary>
        public string? UpdateHtmlUrl
        {
            get => _updateHtmlUrl;
            private set => SetProperty(ref _updateHtmlUrl, value);
        }

        /// <summary>Раскрытые заметки «What's new» (панель в дашборде / инлайн в малом окне).</summary>
        public bool UpdateNotesVisible
        {
            get => _updateNotesVisible;
            private set => SetProperty(ref _updateNotesVisible, value);
        }

        /// <summary>Закрыть заметки извне (Esc, открытие другой шторки — взаимное исключение).</summary>
        public void CloseUpdateNotes() => UpdateNotesVisible = false;

        private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };

        private void StartUpdateCheck()
        {
            if (!_config.CheckUpdates) return; // автопроверка уважает галку; «Проверить сейчас» — нет
            RunUpdateCheckCore(initialDelay: true);
        }

        private async void RunUpdateCheckCore(bool initialDelay)
        {
            if (_checkingUpdates || _updateActive) return;
            _checkingUpdates = true;
            try
            {
                if (initialDelay) await Task.Delay(3000); // даём окну спокойно стартовать
                var (tag, url, isZip, notes, htmlUrl) = await UpdateService.CheckAsync();
                if (tag == null || url == null)
                {
                    Logger.Log("Update", "Up to date", "info");
                    if (!initialDelay) StatusText = "Up to date";
                    return;
                }
                if (UpdateService.IsSkipped(tag, _config.SkipVersion))
                {
                    Logger.Log("Update", $"Update {tag} skipped (user setting)", "info");
                    if (!initialDelay) StatusText = $"Update {tag} skipped";
                    return;
                }

                _updateTag = tag;
                _updateUrl = url;
                _updatePath = Path.Combine(Path.GetTempPath(), isZip ? "FLOMASTER_update.zip" : "FLOMASTER_update.exe");
                UpdateHtmlUrl = htmlUrl;
                UpdateNotes = UpdateService.CleanupNotes(notes);
                UpdateProgress = 0;
                UpdateProgressIndeterminate = false;
                UpdateActive = true; // баннер сразу: видно, что качается, и есть что почитать
                UpdateInfoText = $"Update {tag}: downloading...";
                Logger.Log("Update", $"Downloading {tag}...", "info"); // прогресс и в лог: раньше скачивание молчало

                await UpdateService.DownloadAsync(url, _updatePath,
                    (done, total) =>
                    {
                        UpdateProgressIndeterminate = total <= 0;
                        if (total > 0)
                        {
                            UpdateProgress = Math.Min(1.0, (double)done / total);
                            UpdateInfoText = $"Update {tag}: {done * 100 / total}%";
                        }
                        else
                        {
                            UpdateInfoText = $"Update {tag}: downloading... {done / 1048576} MB";
                        }
                    });

                UpdateProgress = 1.0;
                UpdateProgressIndeterminate = false;
                UpdateInfoText = $"Update {tag} ready — restart to install";
                UpdateReady = true;
                StatusText = $"Update {tag} ready";
                Logger.Log("Update", $"Update {tag} downloaded, ready to install", "info");
            }
            catch (Exception ex)
            {
                Logger.Log("Update", $"Check failed: {ex.Message}", "warn");
            }
            finally
            {
                _checkingUpdates = false;
            }
        }

        private void OpenFullNotes()
        {
            if (string.IsNullOrEmpty(_updateHtmlUrl)) return;
            try
            {
                Process.Start(new ProcessStartInfo(_updateHtmlUrl) { UseShellExecute = true });
                Logger.Log("Update", $"Opened release page: {_updateHtmlUrl}", "info");
            }
            catch (Exception ex)
            {
                StatusText = $"Cannot open browser: {ex.Message}";
                Logger.Log("Update", $"Open release page failed: {ex.Message}", "warn");
            }
        }

        private void ApplyUpdate()
        {
            if (_updatePath == null || !File.Exists(_updatePath)) return;
            var exe = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(exe)) { StatusText = "Update failed: exe path"; return; }
            Logger.Log("Update", $"Applying {_updateTag}, exit for elevated installer", "info");
            UpdateService.ApplyDownloadedUpdate(_updatePath, exe);
            Application.Current.Shutdown();
        }

        /// <summary>Оверлей поверх всех окон (переключается в Settings и в оверлее).</summary>
        public bool OverlayTopmost
        {
            get => _config.OverlayTopmost;
            set
            {
                _config.OverlayTopmost = value;
                _store.Save(_config);
                OnPropertyChanged();
                Logger.Log("Overlay", $"Topmost {(value ? "enabled" : "disabled")}", "info");
            }
        }

        /// <summary>Хоткей открывает полноэкранный дашборд (false — маленькое окно).</summary>
        public bool HotkeyOpensDashboard
        {
            get => _config.HotkeyOpensDashboard;
            set
            {
                _config.HotkeyOpensDashboard = value;
                _store.Save(_config);
                OnPropertyChanged();
                Logger.Log("Hotkey", $"Opens {(value ? "dashboard" : "window")}", "info");
            }
        }

        /// <summary>Приложение стартует с полноэкранного дашборда (false — маленькое окно).</summary>
        public bool StartupDashboard
        {
            get => _config.StartupDashboard;
            set
            {
                _config.StartupDashboard = value;
                _store.Save(_config);
                OnPropertyChanged();
                Logger.Log("Startup", $"UI: {(value ? "dashboard" : "window")}", "info");
            }
        }

        /// <summary>Монитор оверлея (DeviceName): пишется при закрытии оверлея, читается при открытии.</summary>
        public string OverlayScreenDeviceName
        {
            get => _config.OverlayScreenDeviceName;
            set
            {
                _config.OverlayScreenDeviceName = value ?? "";
                _store.Save(_config);
            }
        }

        /// <summary>Глобальный хоткей (регистрация — в HotkeyService).</summary>
        public bool HotkeyEnabled
        {
            get => _config.HotkeyEnabled;
            set
            {
                _config.HotkeyEnabled = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? $"Global hotkey on ({Hotkey})" : "Global hotkey off";
                Logger.Log("Hotkey", $"Global hotkey {(value ? "enabled" : "disabled")}", "info");
            }
        }

        /// <summary>Сочетание глобального хоткея (канонический вид, парсинг — HotkeyParser).
        /// Сеттер канонизирует и молча игнорирует не-сочетания.</summary>
        public string Hotkey
        {
            get => _config.Hotkey;
            set
            {
                var spec = Services.HotkeyParser.Parse(value);
                if (spec == null) return;
                if (spec.Value.Display != _config.Hotkey)
                {
                    _config.Hotkey = spec.Value.Display;
                    _store.Save(_config);
                    Logger.Log("Hotkey", $"Hotkey set to {spec.Value.Display}", "info");
                }
                OnPropertyChanged();
                OnPropertyChanged(nameof(HotkeyButtonLabel));
                OnPropertyChanged(nameof(HotkeyOpensDashboardLabel));
            }
        }

        private bool _hotkeyRecording;
        /// <summary>Режим записи сочетания: кнопка в обоих окнах ждёт нажатия, Esc — отмена.
        /// UI-состояние, не в конфиге.</summary>
        public bool HotkeyRecording
        {
            get => _hotkeyRecording;
            set
            {
                if (SetProperty(ref _hotkeyRecording, value))
                    OnPropertyChanged(nameof(HotkeyButtonLabel));
            }
        }

        public string HotkeyButtonLabel => HotkeyRecording ? "Press keys…" : Hotkey;
        public string HotkeyOpensDashboardLabel => $"{Hotkey} opens dashboard";

        /// <summary>Авто-английская раскладка в DCC (деплой сторожа — в EnLayoutService).</summary>
        public bool EnLayoutEnabled
        {
            get => _config.EnLayoutEnabled;
            set
            {
                _config.EnLayoutEnabled = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "EN layout guard on (Houdini, Maya)" : "EN layout guard off";
                Logger.Log("EnLayout", $"EN layout guard {(value ? "enabled" : "disabled")}", "info");
            }
        }

        /// <summary>Сторож раскладки/NumLock на весь софт, не только DCC-список (--all сторожа).
        /// false — прежний режим (только Houdini/Maya/mplay).</summary>
        public bool EnLayoutAllApps
        {
            get => _config.EnLayoutAllApps;
            set
            {
                _config.EnLayoutAllApps = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "Keyboard guard: all applications" : "Keyboard guard: DCC only";
                Logger.Log("EnLayout", $"EN layout scope {(value ? "all apps" : "DCC only")}", "info");
            }
        }

        /// <summary>Nuke (scope B): инжект OCIO в нативный колор-менеджмент Nuke (project config
        /// через plugin-скрипт) вместо env-лока; false — старое поведение (env OCIO).</summary>
        public bool NukeOcioInject
        {
            get => _config.NukeOcioInject;
            set
            {
                _config.NukeOcioInject = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "Nuke OCIO injection on (native color management)" : "Nuke OCIO injection off (env OCIO lock)";
                Logger.Log("NukeOcio", $"Nuke injection {(value ? "enabled" : "disabled")}", "info");
            }
        }

        /// <summary>NumLock ON при фокусе DCC: тот же сторож, что и авто-раскладка (DccEnLayout).</summary>
        public bool NumLockEnabled
        {
            get => _config.NumLockEnabled;
            set
            {
                _config.NumLockEnabled = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "NumLock guard on (DCC)" : "NumLock guard off";
                Logger.Log("EnLayout", $"NumLock guard {(value ? "enabled" : "disabled")}", "info");
            }
        }

        /// <summary>Preflight файлового запуска: предупреждения об окружении до старта DCC.</summary>
        public bool PreflightEnabled
        {
            get => _config.PreflightEnabled;
            set
            {
                _config.PreflightEnabled = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "Launch preflight on" : "Launch preflight off";
            }
        }

        /// <summary>PowerBoost: High Performance пока запущен DCC (см. PowerBoostService).</summary>
        public bool PowerBoostEnabled
        {
            get => _config.PowerBoostEnabled;
            set
            {
                _config.PowerBoostEnabled = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "Power boost on (High Performance while DCC runs)" : "Power boost off";
            }
        }

        /// <summary>PowerBoost: прежняя схема питания (GUID или ""). Пишет конфиг без статуса —
        /// машинное состояние сервиса, не настройка.</summary>
        public string PowerPrevScheme
        {
            get => _config.PowerPrevScheme;
            set
            {
                _config.PowerPrevScheme = value ?? "";
                _store.Save(_config);
            }
        }

        /// <summary>«Открыть в FLOMASTER» в контекстном меню проводника: галка сразу
        /// регистрирует/снимает verb (HKCU, без UAC).</summary>
        public bool ExplorerIntegration
        {
            get => _config.ExplorerIntegration;
            set
            {
                _config.ExplorerIntegration = value;
                _store.Save(_config);
                OnPropertyChanged();
                ExplorerIntegrationService.Apply(value, Environment.ProcessPath ?? "");
                StatusText = value ? "Explorer context menu on" : "Explorer context menu off";
            }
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

        public bool AnimationEnabled
        {
            get => _animationEnabled;
            set
            {
                if (SetProperty(ref _animationEnabled, value))
                {
                    _config.AnimationEnabled = value;
                    _store.Save(_config);
                }
            }
        }
        /// <summary>OCIO по умолчанию (трей/CLI). Хранится в конфиге именем; вычисляется из списка.</summary>
        public OcioConfig DefaultOcio
        {
            get => OcioConfigs.FirstOrDefault(o => o.Name == _config.DefaultOcio) ?? OcioConfigs.FirstOrDefault();
            set
            {
                if (value == null) return;
                _config.DefaultOcio = value.Name;
                _store.Save(_config);
                OnPropertyChanged();
                Logger.Log("OCIO", $"Default OCIO: {value.Name}", "info");
            }
        }

        // Theme names for selector
        public ObservableCollection<string> Themes { get; } = new();

        /// <summary>Перечитать custom_theme.json: слот Custom появляется/исчезает в списке тем
        /// (строится из ThemeManager.ThemeOrder). Выбранная тема сохраняется, если не выпала.</summary>
        public void ReloadCustomThemeList()
        {
            Services.ThemeManager.LoadCustomTheme();
            Themes.Clear();
            foreach (var key in Services.ThemeManager.ThemeOrder) Themes.Add(Services.ThemeManager.Themes[key].Name);
            if (!Themes.Contains(SelectedTheme)) SelectedTheme = Themes.FirstOrDefault() ?? "Blender";
            StatusText = Themes.Contains("Custom")
                ? "Custom theme loaded — pick 'Custom' in the theme menu"
                : "No custom theme (custom_theme.json missing or broken)";
        }

        // Quick commands for selected app
        public ObservableCollection<QuickCommand> QuickCommands { get; } = new();

        // ============ METHODS ============

        private void LaunchSelectedApp()
        {
            if (SelectedPreset == null) { StatusText = "No app selected"; return; }

            // вшитые аргументы пресета (NukeX: --nukex) всегда едут впереди пользовательских
            var args = SelectedPreset.CombineArgs(ArgsText);
            // env профиля — только пока запускается его же пресет, иначе чужой env утечёт в другой DCC
            var env = _lastAppliedProfile != null && _lastAppliedProfile.PresetName == SelectedPreset.Name
                ? EnvText ?? ""
                : "";
            var error = _launch.Launch(SelectedPreset.Exe, SelectedPreset.Name, SelectedOcio, SelectedPreset.RoleOverrides, args, env, NukeOcioInject);
            if (error != null)
            {
                StatusText = error == "App not found" ? error : $"Launch error: {error}";
                Logger.Log("Launch", error, "error");
                return;
            }

            PulseState(LauncherState.Launching); // точка статус-бара гаснет через 3с

            Logger.Log(SelectedPreset.Name, SelectedPreset.Exe, SelectedOcio?.Name ?? "", args);
            var hint = OcioMissingHint();
            StatusText = string.IsNullOrEmpty(args) ? $"Launched: {SelectedPreset.Name}" : $"Launched: {SelectedPreset.Name} + {args}";
            if (hint != "") StatusText += " — " + hint;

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
            RecordLaunch(SelectedPreset.Name, SelectedOcio?.Name, openedFile); // успешный старт с файлом — Resume-чип
        }

        /// <summary>Подсказка, когда у выбранного конфига нет файла: DCC уйдёт без OCIO молча (реальный кейс).
        /// Псевдо-конфиг NO OCIO — осознанный запуск без колор-менеджмента, это НЕ сломанная установка.</summary>
        private string OcioMissingHint() =>
            SelectedOcio != null && !SelectedOcio.IsNoOcio && string.IsNullOrEmpty(SelectedOcio.Path)
                ? $"OCIO '{SelectedOcio.Name}' has no config file (ocio\\ folder missing next to FLOMASTER.exe) — app runs WITHOUT color management, reinstall from the full zip"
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

        /// <summary>Текущее переопределение роли пресета (null = значение из конфига). Для оверлея/пикера.</summary>
        public string? GetRoleOverride(string roleName) =>
            SelectedPreset?.RoleOverrides != null && SelectedPreset.RoleOverrides.TryGetValue(roleName, out var v) ? v : null;

        /// <summary>Colorspaces выбранного конфига (имя -> family). Для пикера ролей.</summary>
        public Dictionary<string, string> GetColorspaces()
        {
            var ocio = SelectedOcio;
            if (ocio == null || string.IsNullOrEmpty(ocio.Path) || !File.Exists(ocio.Path))
                return new Dictionary<string, string>();
            return _ocio.Parse(ocio.Path).colorspaces;
        }

        public bool IsProjectFile(string file) =>
            UiHelper.ProjectFileExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());

        // расширение -> маркер семейства приложений (ищем в имени пресета и пути exe)
        private static readonly Dictionary<string, string> ExtToAppFamily = new()
        {
            [".blend"] = "blender",
            [".spp"] = "painter",
            [".ma"] = "maya",
            [".mb"] = "maya",
            [".hip"] = "houdini",
            [".hipl"] = "houdini",
            [".hipnc"] = "houdini",
            [".nk"] = "nuke",
        };

        /// <summary>
        /// Подбирает пресет под расширение файла (прощёлка .spp не уедет в блендер).
        /// Ищем маркер семейства в имени пресета и пути exe. Нет кандидата — null.
        /// </summary>
        public static Preset FindPresetForExtension(IEnumerable<Preset> presets, string file)
        {
            var ext = Path.GetExtension(file ?? "").ToLowerInvariant();
            if (!ExtToAppFamily.TryGetValue(ext, out var family)) return null;
            return presets.FirstOrDefault(p =>
            {
                var exe = (p.Exe ?? "").ToLowerInvariant();
                var name = (p.Name ?? "").ToLowerInvariant();
                return family == "painter"
                    ? exe.Contains("painter") || exe.Contains("substance") || name.Contains("substance")
                    : exe.Contains(family) || name.Contains(family);
            });
        }

        private void AddOcioConfig()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Select OCIO config", Filter = "OCIO config (*.ocio)|*.ocio|All files (*.*)|*.*" };
            if (dialog.ShowDialog() != true) return;
            var ocioPath = dialog.FileName;
            var defaultName = Path.GetFileNameWithoutExtension(Path.GetDirectoryName(ocioPath)) + " " + Path.GetFileNameWithoutExtension(ocioPath);
            var name = UiHelper.ShowInputDialog("New OCIO config", "OCIO config name:", defaultName);
            if (string.IsNullOrWhiteSpace(name)) return;
            if (_ocio.AddOcioConfig(_config, name, ocioPath))
            {
                _store.Save(_config);
                RefreshOcioConfigs();
                StatusText = $"Added OCIO: {name}";
            }
            else { StatusText = "OCIO config already exists or is invalid"; }
        }

        private void RemoveOcioConfig()
        {
            if (SelectedOcio == null || SelectedOcio.IsNoOcio || SelectedOcio.BuiltIn || OcioConfigs.Count <= 1) return;
            var result = MessageBox.Show($"Remove \"{SelectedOcio.Name}\"?", "FLOMASTER", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
            if (_ocio.RemoveOcioConfig(_config, SelectedOcio))
            {
                _store.Save(_config);
                RefreshOcioConfigs();
                StatusText = $"Removed: {SelectedOcio.Name}";
            }
        }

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

        /// <summary>Пин файла проекта: тумблер + персист + синк коллекции (вызывается из дашборда
        /// напрямую — команда через DataContext-прокси окна не резолвилась, клик уходил в строку).</summary>
        public void TogglePinProjectFile(string file)
        {
            if (file == null) return;
            var pinned = _config.PinnedProjectFiles.Contains(file);
            if (pinned) _config.PinnedProjectFiles.Remove(file);
            else _config.PinnedProjectFiles.Insert(0, file);
            _store.Save(_config);
            SyncPinnedProjectFiles();
            RefreshJumpList();
            StatusText = pinned ? "Unpinned" : $"Pinned: {Path.GetFileName(file)}";
        }

        /// <summary>Jumplist таскбара: категория Projects (пины + recent, --open) и Profiles
        /// (--launch). Кеш ОС, обновляется при смене списков и старте.</summary>
        public void RefreshJumpList()
        {
            try
            {
                var pinned = (_config.PinnedProjectFiles ?? new()).Select(f => (Path.GetFileName(f), f));
                var recent = _config.RecentFiles.Select(r => (Path.GetFileName(r.Path), r.Path));
                var projects = JumpListService.BuildItems(pinned, recent, Enumerable.Empty<string>());
                var profiles = JumpListService.BuildItems(
                    Enumerable.Empty<(string, string)>(), Enumerable.Empty<(string, string)>(),
                    _config.Profiles.Select(p => p.Name));
                JumpListService.Update(Environment.ProcessPath ?? "", projects, profiles);
            }
            catch (Exception ex) { Logger.Log("JumpList", $"build failed: {ex.Message}", "warn"); }
        }

        /// <summary>Вариант конфига для файлового запуска: оверрайды ролей пресета обязаны
        /// работать и при открытии файла из PROJECTS, не только при запуске плиткой
        /// (грабля 07.12: файловые точки не собирали вариант — роли не применялись).</summary>
        private string? BuildVariantFor(Preset preset, OcioConfig? ocio)
        {
            if (preset == null || ocio == null || ocio.IsNoOcio || string.IsNullOrEmpty(ocio.Path)) return null;
            if (preset.RoleOverrides is not { Count: > 0 }) return null;
            return _ocio.BuildVariant(ocio.Path, preset.RoleOverrides, preset.Name);
        }

        public void OpenProjectFile(string filePath)
        {
            if (!File.Exists(filePath)) { StatusText = "File not found"; return; }
            var ocioSwitch = ApplyProjectRootOcio(filePath); // оверрайд корня — ДО запуска

            // маршрутизация по расширению: .spp уходит в Painter, .blend — в Blender
            var target = FindPresetForExtension(Presets, filePath);
            var routed = target != null && !ReferenceEquals(target, SelectedPreset);
            if (target == null)
            {
                target = SelectedPreset;
                if (target == null) { StatusText = "Select an app first"; return; }
                if (!File.Exists(target.Exe)) { StatusText = "App not found"; return; }
            }
            else if (routed)
            {
                SelectedPreset = target; // видно в интерфейсе, чем открыли
            }
            if (!File.Exists(target.Exe)) { StatusText = "App not found"; return; }

            try
            {
                var psi = new ProcessStartInfo { FileName = target.Exe, UseShellExecute = false };
                var envSwitch = ApplyProjectRootEnv(filePath, psi); // shot-контекст: env корня ДО OCIO
                var preflight = PreflightFor(filePath); // предупреждение об окружении — не блокирует
                psi.Arguments = LaunchService.ExpandProjectTokens(target.CombineArgs($"\"{filePath}\""), ProjectTokenRoot(filePath), filePath);
                var cwd = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(cwd)) psi.WorkingDirectory = cwd;
                _ocio.ApplyOcio(psi, SelectedOcio, target.Exe, BuildVariantFor(target, SelectedOcio), NukeOcioInject);
                Process.Start(psi);

                Logger.Log(target.Name, target.Exe, SelectedOcio?.Name ?? "", $"open: {filePath}");
                AddRecentFile(filePath);
                RecordLaunch(target.Name, SelectedOcio?.Name, filePath);
                StatusText = (routed
                    ? $"Opened: {Path.GetFileName(filePath)} → {target.Name}"
                    : $"Opened: {Path.GetFileName(filePath)}")
                    + (ocioSwitch == null ? "" : $" · {ocioSwitch}")
                    + (envSwitch == null ? "" : $" · {envSwitch}")
                    + (preflight == "" ? "" : $" · ⚠ {preflight}");
            }
            catch (Exception ex)
            {
                StatusText = $"Open error: {ex.Message}";
                Logger.Log("Open", ex.Message, "error");
            }
        }

        /// <summary>Запуск файла в КОНКРЕТНОМ приложении (драг файла на плитку, мимо роутинга по
        /// расширению — два Блендера больше не дилемма). Рабочая папка = папка файла.</summary>
        public void OpenProjectFileWith(Preset target, string filePath)
        {
            if (target == null || !File.Exists(target.Exe)) { StatusText = "App not found"; return; }
            if (!File.Exists(filePath)) { StatusText = "File not found"; return; }
            var ocioSwitch = ApplyProjectRootOcio(filePath); // оверрайд корня — ДО запуска
            try
            {
                var psi = new ProcessStartInfo { FileName = target.Exe, UseShellExecute = false };
                var envSwitch = ApplyProjectRootEnv(filePath, psi); // shot-контекст: env корня ДО OCIO
                var preflight = PreflightFor(filePath); // предупреждение об окружении — не блокирует
                psi.Arguments = LaunchService.ExpandProjectTokens(target.CombineArgs($"\"{filePath}\""), ProjectTokenRoot(filePath), filePath);
                var cwd = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(cwd)) psi.WorkingDirectory = cwd;
                _ocio.ApplyOcio(psi, SelectedOcio, target.Exe, BuildVariantFor(target, SelectedOcio), NukeOcioInject);
                Process.Start(psi);
                SelectedPreset = target; // видно в интерфейсе, чем открыли
                Logger.Log(target.Name, target.Exe, SelectedOcio?.Name ?? "", $"open: {filePath}");
                AddRecentFile(filePath);
                RecordLaunch(target.Name, SelectedOcio?.Name, filePath);
                StatusText = $"Opened: {Path.GetFileName(filePath)} → {target.Name}"
                    + (ocioSwitch == null ? "" : $" · {ocioSwitch}")
                    + (envSwitch == null ? "" : $" · {envSwitch}")
                    + (preflight == "" ? "" : $" · ⚠ {preflight}");
            }
            catch (Exception ex)
            {
                StatusText = $"Open error: {ex.Message}";
                Logger.Log("Open", ex.Message, "error");
            }
        }

        public void OpenRecentFile(string filePath)
        {
            if (!File.Exists(filePath)) { StatusText = "File not found"; RefreshRecentFiles(); return; }
            if (SelectedPreset == null) { StatusText = "Select an app first"; return; }
            if (!File.Exists(SelectedPreset.Exe)) { StatusText = "App not found"; return; }
            var ocioSwitch = ApplyProjectRootOcio(filePath); // оверрайд корня — ДО запуска
            var ocio = SelectedOcio;
            var psi = new ProcessStartInfo { FileName = SelectedPreset.Exe, Arguments = $"\"{filePath}\"", UseShellExecute = false };
            var envSwitch = ApplyProjectRootEnv(filePath, psi); // shot-контекст: env корня ДО OCIO
            var preflight = PreflightFor(filePath); // предупреждение об окружении — не блокирует
            var cwd = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(cwd)) psi.WorkingDirectory = cwd;
            _ocio.ApplyOcio(psi, ocio, SelectedPreset.Exe, BuildVariantFor(SelectedPreset, ocio), NukeOcioInject);
            Process.Start(psi);
            Logger.Log(SelectedPreset.Name, SelectedPreset.Exe, ocio?.Name ?? "", $"open: {filePath}");
            RecordLaunch(SelectedPreset.Name, ocio?.Name, filePath);
            StatusText = $"Opened: {Path.GetFileName(filePath)}"
                + (ocioSwitch == null ? "" : $" · {ocioSwitch}")
                + (envSwitch == null ? "" : $" · {envSwitch}")
                + (preflight == "" ? "" : $" · ⚠ {preflight}");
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

        private void ClearRecentFiles()
        {
            if (MessageBox.Show("Clear all recent files?", "FLOMASTER",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _config.RecentFiles.Clear();
            _store.Save(_config);
            RefreshRecentFiles();
            StatusText = "Recent files cleared";
        }

        private void SetAutoStart(bool enabled)
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (key == null) return;
                if (enabled)
                {
                    var exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FLOMASTER.exe");
                    if (File.Exists(exePath)) key.SetValue("FLOMASTER", $"\"{exePath}\"");
                }
                else { key.DeleteValue("FLOMASTER", false); }
            }
            catch (Exception ex) { Logger.Log("AutoStart", ex.Message, "error"); }
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false);
                return key?.GetValue("FLOMASTER") != null;
            }
            catch { return false; }
        }

        private void RefreshPresets()
        {
            Presets.Clear();
            foreach (var p in _config.Presets) Presets.Add(p);
        }

        /// <summary>Псевдо-конфиг «NO OCIO»: живёт только в VM-коллекции, в launcher_config не пишется.</summary>
        private static OcioConfig CreateNoOcioConfig() => new()
        {
            Name = ConfigManager.NoOcioName,
            Path = "",
            IsNoOcio = true
        };

        private void RefreshOcioConfigs()
        {
            OcioConfigs.Clear();
            OcioConfigs.Add(CreateNoOcioConfig());
            foreach (var o in _config.OcioConfigs) OcioConfigs.Add(o);
            // встроенные конфиги установки («как в Nuke»): рантайм-мердж — не персистятся,
            // не едут в синк, не удаляются; дубликат по пути (юзер уже добавил файл руками) не создаём
            foreach (var b in Services.ConfigManager.FindBuiltInConfigs())
                if (!OcioConfigs.Any(o => SamePath(o.Path, b.Path))) OcioConfigs.Add(b);
            // дефолт из конфига; записи нет — первый РЕАЛЬНЫЙ конфиг; конфигов нет вовсе — NO OCIO
            SelectedOcio = OcioConfigs.FirstOrDefault(o => o.Name == _config.DefaultOcio)
                           ?? _config.OcioConfigs.FirstOrDefault()
                           ?? OcioConfigs[0];
            var hint = OcioMissingHint();
            if (hint != "") StatusText = hint; // видно сразу при старте, не только после запуска
        }

        /// <summary>Тот же файл? Полные пути, без учёта регистра (Windows).</summary>
        private static bool SamePath(string? a, string b)
        {
            if (string.IsNullOrEmpty(a)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        }

        private void UpdateOcioRoles()
        {
            var ocio = SelectedOcio;
            if (ocio == null || string.IsNullOrEmpty(ocio.Path) || !File.Exists(ocio.Path))
            {
                OcioWarningsText = "";
                return;
            }
            var report = _ocio.Validate(ocio.Path);
            OcioWarningsText = report.WarningsLine;
        }

        /// <summary>Пересобирает строки ROLES: текущие значения пресета поверх выбранного конфига.</summary>
        private void RebuildRoleRows()
        {
            OcioRoleRows.Clear();
            var preset = SelectedPreset;
            var hasConfig = SelectedOcio != null && !string.IsNullOrEmpty(SelectedOcio.Path) && File.Exists(SelectedOcio.Path);
            if (!hasConfig) { UpdateOcioOverrideWarnings(); return; }

            var (roles, colorspaces) = _ocio.Parse(SelectedOcio.Path);
            foreach (var role in RoleUiOrder)
            {
                var effective = roles.FirstOrDefault(r => r.Key == role).Value;
                var row = new OcioRoleRow { RoleName = role };
                var ov = preset?.RoleOverrides;
                if (ov != null && ov.TryGetValue(role, out var v))
                {
                    row.IsOverridden = true;
                    row.DisplayText = $"{role}: {v}";
                }
                else
                {
                    row.DisplayText = $"{role}: {(effective ?? "(not in config)")}   (config)";
                }
                OcioRoleRows.Add(row);
            }
            UpdateOcioOverrideWarnings();
        }

        /// <summary>Применяет выбор из пикера. name = null — вернуть значение из конфига.</summary>
        public void ApplyRolePick(OcioRoleRow row, string? name)
        {
            if (SelectedPreset == null || row == null) return;
            var preset = SelectedPreset;
            var ov = preset.RoleOverrides ??= new Dictionary<string, string>();

            if (name == null) ov.Remove(row.RoleName);
            else ov[row.RoleName] = name;
            if (ov.Count == 0) preset.RoleOverrides = null;

            _store.Save(_config);
            Logger.Log("OCIO", $"Preset '{preset.Name}': role {row.RoleName} -> {(name ?? "(config default)")}", "info");
            StatusText = $"Roles saved: {preset.Name}";
            RebuildRoleRows();
        }

        private void UpdateOcioOverrideWarnings()
        {
            if (SelectedOcio == null || string.IsNullOrEmpty(SelectedOcio.Path) || !File.Exists(SelectedOcio.Path))
            { OcioOverrideWarnings = ""; return; }
            var (_, colorspaces) = _ocio.Parse(SelectedOcio.Path);
            var warns = new List<string>();
            var ov = SelectedPreset?.RoleOverrides;
            if (ov != null)
                foreach (var kv in ov)
                    if (!colorspaces.ContainsKey(kv.Value))
                        warns.Add($"{kv.Key} -> '{kv.Value}' not in config, override will be dropped at launch");
            OcioOverrideWarnings = warns.Count == 0 ? "" : "! " + string.Join("   ! ", warns);
        }

        private void ResetRoleOverrides()
        {
            if (SelectedPreset == null) return;
            SelectedPreset.RoleOverrides = null;
            _store.Save(_config);
            RebuildRoleRows();
            Logger.Log("OCIO", $"Preset '{SelectedPreset.Name}': role overrides reset", "info");
            StatusText = $"Roles reset: {SelectedPreset.Name}";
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
        public void ApplyProfile(Profile profile)
        {
            if (profile == null) return;
            var preset = Presets.FirstOrDefault(p => p.Name == profile.PresetName);
            if (preset == null)
            {
                StatusText = $"Profile '{profile.Name}': app '{profile.PresetName}' not found";
                Logger.Log("Profile", $"'{profile.Name}': preset '{profile.PresetName}' not found", "warn");
                return;
            }
            var ocio = OcioConfigs.FirstOrDefault(o => o.Name == profile.OcioName);
            if (ocio == null && !string.IsNullOrEmpty(profile.OcioName))
                Logger.Log("Profile", $"'{profile.Name}': OCIO '{profile.OcioName}' not found, keeping current", "warn");

            SelectedPreset = preset;
            if (ocio != null) SelectedOcio = ocio;
            ArgsText = profile.Args ?? "";
            EnvText = profile.Env ?? "";
            _lastAppliedProfile = profile;

            StatusText = $"Profile applied: {profile.Name}";
            Logger.Log("Profile", $"Applied '{profile.Name}': {preset.Name}, OCIO '{ocio?.Name ?? "(current)"}', args '{profile.Args}'", "info");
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

        // ============ КОРНИ ПРОЕКТОВ для панели Projects (read-only, файловые операции вне скоупа) ============

        // Файлы выбранного корня (плоский рекурсивный список, RelPath = путь от корня для метки)
        public ObservableCollection<BrowserFile> BrowserFiles { get; } = new();

        /// <summary>Выбранный в панели Projects корень.</summary>
        public string SelectedBrowserRoot
        {
            get => _selectedBrowserRoot;
            set { if (SetProperty(ref _selectedBrowserRoot, value)) RebuildBrowserFiles(); }
        }

        /// <summary>Поиск по имени внутри выбранного корня (пусто = все файлы).</summary>
        public string BrowserSearchText
        {
            get => _browserSearchText;
            set { if (SetProperty(ref _browserSearchText, value)) RebuildBrowserFiles(); }
        }

        private void RefreshProjectRoots()
        {
            ProjectRoots.Clear();
            foreach (var r in _config.ProjectRoots) ProjectRoots.Add(r);
            _walkKey = null; // состав корней менялся — кэш обхода невалиден
            // держим выбор корня валидным; смена триггерит RebuildBrowserFiles
            if (SelectedBrowserRoot == null || !ProjectRoots.Contains(SelectedBrowserRoot))
                SelectedBrowserRoot = ProjectRoots.FirstOrDefault();
        }

        public List<string> GetProjectFiles(string root)
        {
            var acc = CollectProjectFilesCached(root, "");
            SortProjectFiles(acc, _config.ProjectsSort, _appSortOffset);
            return acc;
        }

        // ---- Кэш обхода дерева проектов. Чипы сортировки кликаются часто, а полный
// обход папки на UI-потоке — фриз («что-то просчитывается»), до двух раз на клик.
// Инвалидация: смена корня/поиска (ключ), правка списка корней, TTL 20 с
// (файл, сохранённый в DCC, появится не позже чем через 20 с). ----
        private string? _walkKey;
        private DateTime _walkTime = DateTime.MinValue;
        private List<string> _walkCache = new();

        private List<string> CollectProjectFilesCached(string root, string search)
        {
            var key = root + "\x1" + search;
            if (_walkKey != key || (DateTime.UtcNow - _walkTime).TotalSeconds >= 20)
            {
                var acc = new List<string>();
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
                    CollectProjectFiles(root, search, acc, 0);
                _walkKey = key;
                _walkCache = acc;
                _walkTime = DateTime.UtcNow;
            }
            return new List<string>(_walkCache);
        }

        /// <summary>Сортировка списка проектов: name — по имени файла (не по полному пути:
        /// путь ставил порядок папок выше имён — «идут чёрт знает как»), date — свежие сверху,
        /// app — группы по семейству DCC (blender/maya/houdini/nuke/painter, прочее в конец).
        /// appOffset — циклическая ротация семейств вправо (повторный клик по Apps):
        /// offset 1 ставит painter наверх, 2 — nuke, и т.д.; «прочее» в цикле не участвует.</summary>
        public static void SortProjectFiles(List<string> files, string mode, int appOffset = 0)
        {
            switch (mode)
            {
                case "date":
                    files.Sort((a, b) =>
                    {
                        int c = SafeMTimeUtc(b).CompareTo(SafeMTimeUtc(a)); // свежие сверху
                        if (c != 0) return c;
                        c = string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
                        return c != 0 ? c : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    });
                    break;
                case "app":
                {
                    // цикл только по семействам, ПРЕДСТАВЛЕННЫМ в списке: иначе клики
                    // вращали пустые места и порядок менялся «через раз»
                    var ranks = BuildAppRanks(files, appOffset);
                    int Rank(string f) =>
                        ExtToAppFamily.TryGetValue(Path.GetExtension(f).ToLowerInvariant(), out var fam)
                            ? ranks[fam]
                            : ranks["other"];
                    files.Sort((a, b) =>
                    {
                        int c = Rank(a).CompareTo(Rank(b));
                        if (c != 0) return c;
                        c = string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
                        return c != 0 ? c : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    });
                    break;
                }
                default: // name
                    files.Sort((a, b) =>
                    {
                        int c = string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
                        return c != 0 ? c : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    });
                    break;
            }
        }

        private static DateTime SafeMTimeUtc(string file)
        {
            try { return File.GetLastWriteTimeUtc(file); } catch { return DateTime.MinValue; }
        }

        /// <summary>Ранги семейств для APP-сортировки. В цикле участвуют только семейства,
        /// представленные в списке (в каноническом порядке blender→maya→houdini→nuke→painter):
        /// папка с двумя семействами переворачивается КАЖДЫМ кликом, а не 1-м и 5-м.
        /// Цикл вправо: offset 1 ставит последнее присутствующее семейство наверху.
        /// «Прочее» всегда в конце, в цикле не участвует.</summary>
        private static Dictionary<string, int> BuildAppRanks(List<string> files, int appOffset)
        {
            var canonical = new[] { "blender", "maya", "houdini", "nuke", "painter" };
            var present = new HashSet<string>();
            foreach (var f in files)
                if (ExtToAppFamily.TryGetValue(Path.GetExtension(f).ToLowerInvariant(), out var fam))
                    present.Add(fam);

            var ordered = new List<string>();
            foreach (var fam in canonical)
                if (present.Contains(fam)) ordered.Add(fam);

            var ranks = new Dictionary<string, int>();
            // цикл вправо: смещение растёт вместе с каноническим индексом —
            // offset 1 ставит последнее присутствующее семейство (painter) на позицию 0
            for (int i = 0; i < ordered.Count; i++)
                ranks[ordered[i]] = (i + appOffset) % ordered.Count;
            ranks["other"] = int.MaxValue;
            return ranks;
        }

        /// <summary>Смещение цикла APP-сортировки. Сессионное (в конфиг не пишется):
        /// фича про «поставить нужное наверх в моменте», рестарт возвращает канон.</summary>
        private int _appSortOffset;

        /// <summary>Повторный клик по активному Apps: цикл семейств вправо —
        /// painter → nuke → houdini → maya → blender; нужная группа наверху в момент.</summary>
        public void CycleAppSort()
        {
            _appSortOffset = (_appSortOffset + 1) % 5;
            RebuildBrowserFiles();
            Logger.Log("Projects", $"App sort cycle: {_appSortOffset}/5", "info");
        }

        /// <summary>Режим сортировки проектов в дашборде; персистится в конфиге.</summary>
        public string ProjectSort
        {
            get => _config.ProjectsSort;
            set
            {
                var v = value == "date" || value == "app" ? value : "name";
                if (v == _config.ProjectsSort) return;
                _config.ProjectsSort = v;
                if (v == "app") _appSortOffset = 0; // каждое включение Apps — с канонического порядка
                _store.Save(_config);
                OnPropertyChanged();
                RebuildBrowserFiles();
                Logger.Log("Projects", $"Sort: {v}", "info");
            }
        }

        private void RebuildBrowserFiles()
        {
            BrowserFiles.Clear();
            var root = SelectedBrowserRoot;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;

            var acc = CollectProjectFilesCached(root, _browserSearchText?.Trim() ?? "");
            // distinct по пути: junctions/reparse в дереве двоят файлы
            acc = acc.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            SortProjectFiles(acc, _config.ProjectsSort, _appSortOffset);
            foreach (var f in acc)
            {
                string rel;
                try { rel = Path.GetRelativePath(root, f); } catch { rel = Path.GetFileName(f); }
                BrowserFiles.Add(new BrowserFile { FullPath = f, RelPath = rel });
            }
        }

        private static void CollectProjectFiles(string dir, string filter, List<string> acc, int depth)
        {
            if (depth > 6 || acc.Count >= 300) return;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                    if (UiHelper.ProjectFileExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    {
                        if (filter.Length == 0 || Path.GetFileName(f).Contains(filter, StringComparison.OrdinalIgnoreCase))
                        {
                            acc.Add(f);
                            if (acc.Count >= 300) return;
                        }
                    }
                foreach (var d in Directory.EnumerateDirectories(dir))
                {
                    bool skip;
                    try
                    {
                        var attr = File.GetAttributes(d);
                        // ReparsePoint (junction/symlink) пропускаем: зацикливание и дубли файлов
                        skip = attr.HasFlag(FileAttributes.ReparsePoint) ||
                               attr.HasFlag(FileAttributes.Hidden) || attr.HasFlag(FileAttributes.System);
                    }
                    catch { skip = true; }
                    if (!skip) CollectProjectFiles(d, filter, acc, depth + 1);
                }
            }
            catch (UnauthorizedAccessException) { }
        }

        // ============ ПЕРЕНОС НАСТРОЕК МЕЖДУ МАШИНАМИ (v1: файл; профили/корни/тема; пути остаются машинными) ============

        private void ExportSettings()
        {
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export settings",
                    Filter = "FLOMASTER setup (*.flomaster)|*.flomaster|JSON (*.json)|*.json",
                    FileName = $"flomaster_setup_{DateTime.Now:yyyyMMdd}.flomaster"
                };
                if (dialog.ShowDialog() != true) return;

                File.WriteAllText(dialog.FileName, SyncService.BuildPayload(BuildSyncExport()));
                StatusText = $"Settings exported: {Path.GetFileName(dialog.FileName)}";
                Logger.Log("Sync", $"Exported {_config.Profiles.Count} profiles, {_config.ProjectRoots.Count} roots -> {dialog.FileName}", "info");
            }
            catch (Exception ex)
            {
                StatusText = $"Export error: {ex.Message}";
                Logger.Log("Sync", $"Export failed: {ex.Message}", "error");
            }
        }

        private void ImportSettings()
        {
            try
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Import settings",
                    Filter = "FLOMASTER setup (*.flomaster)|*.flomaster|JSON (*.json)|*.json"
                };
                if (dialog.ShowDialog() != true) return;

                var export = SyncService.Parse(File.ReadAllText(dialog.FileName));
                if (export == null) { StatusText = "Import: file is not a FLOMASTER setup"; return; }

                var (added, updated, rootsAdded) = ApplySyncedSettings(export);
                StatusText = $"Imported: {added} new, {updated} updated profiles, {rootsAdded} roots";
                Logger.Log("Sync", $"Imported: +{added}/~{updated} profiles, +{rootsAdded} roots, theme {export.Theme}", "info");
                ScheduleSyncPush(); // состояние изменилось — пусть уедет и в папку-синк
            }
            catch (Exception ex)
            {
                StatusText = $"Import error: {ex.Message}";
                Logger.Log("Sync", $"Import failed: {ex.Message}", "error");
            }
        }

        // ============ ПАПКА-СИНК v2: свой файл пишем сам, чужие предлагаем к импорту ============

        private bool _syncDirty;
        private bool _syncWarned; // спам-гвард: одна WARN на полосу недоступности папки
        private readonly List<SyncCandidate> _syncPending = new();
        private bool _syncPendingVisible;
        private string _syncPendingText = "";
        private readonly System.Windows.Threading.DispatcherTimer _syncPushTimer = new() { Interval = TimeSpan.FromSeconds(3) };

        /// <summary>Есть необработанные чужие файлы синка — чип импорта в MAINTENANCE.</summary>
        public bool SyncPendingVisible { get => _syncPendingVisible; private set => SetProperty(ref _syncPendingVisible, value); }
        public string SyncPendingText { get => _syncPendingText; private set => SetProperty(ref _syncPendingText, value); }

        /// <summary>Экспортируемый слепок — общий источник для ручного Export и пуша в папку-синк.</summary>
        private SettingsExport BuildSyncExport() => new()
        {
            App = "FLOMASTER",
            MachineName = Environment.MachineName,
            ExportedAt = DateTime.Now.ToString("s"),
            Theme = SelectedTheme,
            AnimationEnabled = AnimationEnabled,
            TopMostEnabled = TopMostEnabled,
            CheckUpdates = CheckUpdatesEnabled,
            HotkeyEnabled = HotkeyEnabled,
            Hotkey = Hotkey,
            EnLayoutEnabled = EnLayoutEnabled,
            NukeOcioInject = NukeOcioInject,
            NumLockEnabled = NumLockEnabled,
            EnLayoutAllApps = EnLayoutAllApps,
            Profiles = _config.Profiles.Select(p => new Profile
            {
                Name = p.Name, PresetName = p.PresetName, OcioName = p.OcioName, Args = p.Args
            }).ToList(),
            ProjectRoots = _config.ProjectRoots.ToList()
        };

        /// <summary>Мержит SettingsExport в текущее состояние: профили merge по имени, корни union, тема/галки.
        /// Общий путь ручного Import и импорта из папки-синка.</summary>
        private (int added, int updated, int rootsAdded) ApplySyncedSettings(SettingsExport export)
        {
            int overwritten = 0, added = 0;
            foreach (var p in export.Profiles ?? new List<Profile>())
            {
                var existing = _config.Profiles.FirstOrDefault(x => x.Name == p.Name);
                if (existing != null)
                {
                    existing.PresetName = p.PresetName;
                    existing.OcioName = p.OcioName;
                    existing.Args = p.Args;
                    existing.Env = p.Env;
                    overwritten++;
                }
                else
                {
                    _config.Profiles.Add(new Profile
                    {
                        Name = p.Name, PresetName = p.PresetName, OcioName = p.OcioName, Args = p.Args, Env = p.Env
                    });
                    added++;
                }
            }

            int rootsAdded = 0;
            foreach (var root in export.ProjectRoots ?? new List<string>())
                if (!_config.ProjectRoots.Contains(root))
                {
                    _config.ProjectRoots.Add(root);
                    rootsAdded++;
                }

            _store.Save(_config);
            RefreshProfiles();
            RefreshProjectRoots();

            if (!string.IsNullOrEmpty(export.Theme) && Themes.Contains(export.Theme))
                SelectedTheme = export.Theme;
            AnimationEnabled = export.AnimationEnabled;
            TopMostEnabled = export.TopMostEnabled;
            CheckUpdatesEnabled = export.CheckUpdates;
            HotkeyEnabled = export.HotkeyEnabled;
            // пустое = экспорт до этой версии поля не нёс — не трогаем текущее сочетание
            if (!string.IsNullOrEmpty(export.Hotkey)) Hotkey = export.Hotkey;
            // nullable: экспорты до v2.6.2 поля не несут — null не трогает включённый сторож
            if (export.EnLayoutEnabled.HasValue) EnLayoutEnabled = export.EnLayoutEnabled.Value;
            if (export.NukeOcioInject.HasValue) NukeOcioInject = export.NukeOcioInject.Value;
            if (export.NumLockEnabled.HasValue) NumLockEnabled = export.NumLockEnabled.Value;
            if (export.EnLayoutAllApps.HasValue) EnLayoutAllApps = export.EnLayoutAllApps.Value;
            _store.Save(_config);
            return (added, overwritten, rootsAdded);
        }

        /// <summary>Папка задана → отложенный пуш (3 с после последнего изменения, без дёрганья облака).</summary>
        private void ScheduleSyncPush()
        {
            if (string.IsNullOrEmpty(_config.SyncFolder)) return;
            _syncDirty = true;
            _syncPushTimer.Stop();
            _syncPushTimer.Start();
        }

        private void PushSyncNow()
        {
            _syncDirty = false;
            if (string.IsNullOrEmpty(_config.SyncFolder)) return;
            try
            {
                SyncService.Push(_config.SyncFolder, SyncService.BuildPayload(BuildSyncExport()));
                _syncWarned = false;
            }
            catch (Exception ex)
            {
                if (!_syncWarned)
                {
                    _syncWarned = true;
                    Logger.Log("Sync", $"Push failed, will retry on next change: {ex.Message}", "warn");
                    StatusText = "Sync: folder unavailable";
                }
            }
        }

        /// <summary>Чек папки синка: пуш своего + скан чужих. Старт и открытие дашборда; папка не задана — молча.</summary>
        public async Task CheckSyncAsync()
        {
            if (string.IsNullOrEmpty(_config.SyncFolder)) return;
            try
            {
                var payload = SyncService.BuildPayload(BuildSyncExport());
                var folder = _config.SyncFolder;
                var candidates = await System.Threading.Tasks.Task.Run(() =>
                {
                    SyncService.Push(folder, payload);
                    return SyncService.Scan(folder, SyncService.OwnFileName(), _config.SyncSeen);
                });
                _syncWarned = false;
                SetSyncPending(candidates);
            }
            catch (Exception ex)
            {
                if (!_syncWarned)
                {
                    _syncWarned = true;
                    Logger.Log("Sync", $"Check failed: {ex.Message}", "warn");
                }
            }
        }

        private void SetSyncPending(List<SyncCandidate> candidates)
        {
            _syncPending.Clear();
            _syncPending.AddRange(candidates);
            SyncPendingVisible = _syncPending.Count > 0;
            if (_syncPending.Count == 0) { SyncPendingText = ""; return; }

            var sources = _syncPending.Select(c => c.Label).Distinct().ToList();
            SyncPendingText = sources.Count == 1
                ? $"Sync: {_syncPending.Count} file(s) from {sources[0]}"
                : $"Sync: {_syncPending.Count} file(s), {sources.Count} machines";
            Logger.Log("Sync", $"Pending sync imports: {string.Join(", ", _syncPending.Select(c => c.FileName))}", "info");
        }

        /// <summary>Импортирует всё накопленное из папки-синка (клик по чипу в MAINTENANCE).</summary>
        private void ImportSyncedSettings()
        {
            if (_syncPending.Count == 0) return;
            var labels = string.Join(", ", _syncPending.Select(c => c.Label).Distinct());
            try
            {
                int added = 0, updated = 0, roots = 0;
                foreach (var candidate in _syncPending)
                {
                    var export = SyncService.Parse(File.ReadAllText(candidate.Path));
                    if (export == null) continue;
                    var r = ApplySyncedSettings(export);
                    added += r.added; updated += r.updated; roots += r.rootsAdded;
                    _config.SyncSeen[candidate.FileName] = candidate.Hash;
                }
                _store.Save(_config);
                _syncPending.Clear();
                SyncPendingVisible = false;
                SyncPendingText = "";
                StatusText = $"Sync imported: +{added}/~{updated} profiles, +{roots} roots ({labels})";
                Logger.Log("Sync", $"Sync import done ({labels}): +{added}/~{updated} profiles, +{roots} roots", "info");
                PushSyncNow(); // своё состояние изменилось — перезаписать свой файл в папке
            }
            catch (Exception ex)
            {
                StatusText = $"Sync import error: {ex.Message}";
                Logger.Log("Sync", $"Sync import failed: {ex.Message}", "error");
            }
        }

        private void SetSyncFolder()
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Select a folder synchronized between your machines (Dropbox, OneDrive, NAS). Profiles, project roots and theme travel through it automatically."
            };
            if (dialog.ShowDialog() != true) return;
            _config.SyncFolder = dialog.FolderName;
            _store.Save(_config);
            StatusText = $"Sync folder set: {Path.GetFileName(dialog.FolderName)}";
            Logger.Log("Sync", $"Sync folder set: {dialog.FolderName}", "info");
            _ = CheckSyncAsync(); // fire-and-forget: не ждём чек синка в UI-потоке
        }

        private void AddProjectRoot()
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Select a folder containing projects" };
            if (dialog.ShowDialog() != true) return;
            TryAddProjectRoot(dialog.FolderName);
        }

        /// <summary>Кнопка «+» строки в браузере дашборда: добавить папку, не заходя в неё.</summary>
        public bool AddProjectRootFromBrowser(string path)
        {
            var added = TryAddProjectRoot(path);
            // новый корень сразу выбирается: Projects покажет его файлы без лишнего клика
            if (added && ProjectRoots.Contains(path)) SelectedBrowserRoot = path;
            return added;
        }

        /// <summary>Ядро добавления корня: дедуп, сохранение, статус. false = уже был в списке.</summary>
        private bool TryAddProjectRoot(string path)
        {
            path = (path ?? "").Trim();
            if (path == "" || !Directory.Exists(path)) { StatusText = "Folder not found"; return false; }
            if (_config.ProjectRoots.Contains(path)) { StatusText = "Project folder already added"; return false; }
            _config.ProjectRoots.Add(path);
            _store.Save(_config);
            RefreshProjectRoots();
            StatusText = $"Project folder added: {Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar))}";
            Logger.Log("Browser", $"Project root added: {path}", "info");
            return true;
        }

        /// <summary>Реордер корней драг-н-дропом чипов в дашборде: принимает полный новый
        /// порядок, персистит в конфиг и доводит ObservableCollection до него Move-ами
        /// (CollectionChanged сам пушит в папку-синк и перестраивает чипы окна).</summary>
        public void ReorderProjectRoots(IEnumerable<string> order)
        {
            var list = order.ToList();
            if (list.Count != _config.ProjectRoots.Count || list.Any(p => !_config.ProjectRoots.Contains(p))) return;
            if (list.SequenceEqual(_config.ProjectRoots)) return; // ничего не поменяли
            _config.ProjectRoots = list;
            _store.Save(_config);
            for (var i = 0; i < list.Count; i++)
            {
                var idx = ProjectRoots.IndexOf(list[i]);
                if (idx >= 0 && idx != i) ProjectRoots.Move(idx, i);
            }
            Logger.Log("Browser", "Project roots reordered", "info");
        }

        private void RemoveProjectRoot(string? path)
        {
            if (path == null || !_config.ProjectRoots.Contains(path)) return;
            var result = MessageBox.Show($"Remove project folder \"{path}\"?", "FLOMASTER",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
            _config.ProjectRoots.Remove(path);
            _store.Save(_config);
            RefreshProjectRoots();
            StatusText = "Project folder removed";
        }



        private void RefreshRecentFiles()
        {
            RecentFiles.Clear();
            foreach (var r in _config.RecentFiles.Where(r => File.Exists(r.Path)).Take(20))
                RecentFiles.Add(r);
        }

        /// <summary>Зеркало конфигового pin-списка в ObservableCollection (окно слушает CollectionChanged).</summary>
        private void SyncPinnedProjectFiles()
        {
            PinnedProjectFiles.Clear();
            foreach (var f in _config.PinnedProjectFiles) PinnedProjectFiles.Add(f);
        }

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

    public class QuickCommand
    {
        public string Cmd { get; set; }
        public string Desc { get; set; }
    }

    /// <summary>Строка списка Projects: полный путь для открытия, относительный для метки.</summary>
    public class BrowserFile
    {
        public string FullPath { get; set; } = "";
        public string RelPath { get; set; } = "";
    }
}

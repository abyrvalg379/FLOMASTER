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
    public partial class MainViewModel : ViewModelBase
    {
        private readonly Config _config;
        private string _statusText = "Ready";
        private string _argsText = "";
        private Preset _selectedPreset;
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
                if (e.PropertyName is nameof(SelectedOcio) or nameof(SelectedPreset)) OnPropertyChanged(nameof(SelectedLaunchInfo));
                if (e.PropertyName is nameof(SelectedTheme) or nameof(AnimationEnabled) or nameof(TopMostEnabled)
                    or nameof(CheckUpdatesEnabled) or nameof(HotkeyEnabled) or nameof(Hotkey) or nameof(EnLayoutEnabled)
                    or nameof(NukeOcioInject) or nameof(NumLockEnabled) or nameof(EnLayoutAllApps)
                    or nameof(OcioCompatEnabled) or nameof(PainterOcioOfferEnabled))
                    ScheduleSyncPush();
            };
            _syncPushTimer.Tick += (_, _) => { _syncPushTimer.Stop(); if (_syncDirty) _ = CheckSyncAsync(); };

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
            // Снимок для синхронизации требует уже загруженных темы и настроек окна.
            _ = CheckSyncAsync();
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
        public string VersionLabel =>
            "v" + string.Join(".", (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version
                                    ?? new Version(2, 3, 2)).ToString().Split('.').Take(3));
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

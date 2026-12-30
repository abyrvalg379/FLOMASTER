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

        /// <summary>Старт свёрнутым в трей: окна не показываются до хоткея/клика по трею.</summary>
        public bool StartMinimized
        {
            get => _config.StartMinimized;
            set { _config.StartMinimized = value; _store.Save(_config); OnPropertyChanged(); }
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

        /// <summary>Проверка формата OCIO против библиотеки приложения до запуска (у каждой фичи —
        /// отключалка). false — запуск без проверки и предупреждений о несовместимости.</summary>
        public bool OcioCompatEnabled
        {
            get => _config.OcioCompatEnabled;
            set
            {
                _config.OcioCompatEnabled = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "OCIO compatibility check on" : "OCIO compatibility check off";
                Logger.Log("OcioCompat", $"Compatibility check {(value ? "enabled" : "disabled")}", "info");
            }
        }

        /// <summary>Painter: предложение переключить Legacy-проект в OCIO при открытии .spp.</summary>
        public bool PainterOcioOfferEnabled
        {
            get => _config.PainterOcioOfferEnabled;
            set
            {
                _config.PainterOcioOfferEnabled = value;
                _store.Save(_config);
                OnPropertyChanged();
                StatusText = value ? "Painter OCIO offer on" : "Painter OCIO offer off";
                Logger.Log("OcioCompat", $"Painter Legacy offer {(value ? "enabled" : "disabled")}", "info");
            }
        }

        /// <summary>Галочки уходят в службу перед каждым запуском — действуют без перезапуска.</summary>
        private void ApplyLaunchOptions()
        {
            if (_launch is LaunchService service)
            {
                service.OcioCompatCheck = _config.OcioCompatEnabled;
                service.PainterOcioOffer = _config.PainterOcioOfferEnabled;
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
                StatusText = value ? "Power boost on (High Performance while DCC runs)" : "Power boost off";
                OnPropertyChanged();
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
    }
}

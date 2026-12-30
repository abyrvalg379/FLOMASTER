using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FLOMASTER.Models
{
    /// <summary>Недавно открытый файл: путь + время открытия (для строки Recent с временем).</summary>
    public class RecentEntry
    {
        public string Path { get; set; } = "";
        [JsonIgnore] public bool Available { get; internal set; } = true;
        [JsonIgnore] public string DisplayPath => (Available ? "✓  " : "Offline · ") + Path;
        public DateTime LastOpened { get; set; } = DateTime.MinValue;
    }

    /// <summary>
    /// Миграция RecentFiles: конфиги до 2.7 хранили List&lt;string&gt;, 2.7 хранит List&lt;RecentEntry&gt;.
    /// Конвертер читает оба формата (строка → запись с MinValue), пишет только новый.
    /// </summary>
    public class RecentEntryListConverter : JsonConverter<List<RecentEntry>>
    {
        public override List<RecentEntry>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) return new List<RecentEntry>();
            var result = new List<RecentEntry>();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray) break;
                if (reader.TokenType == JsonTokenType.String)
                {
                    result.Add(new RecentEntry { Path = reader.GetString() ?? "" });
                    continue;
                }
                try
                {
                    using var doc = JsonDocument.ParseValue(ref reader);
                    var root = doc.RootElement;
                    var path = root.TryGetProperty("path", out var p) ? p.GetString() : null;
                    if (string.IsNullOrEmpty(path)) continue;
                    var entry = new RecentEntry { Path = path };
                    if (root.TryGetProperty("lastOpened", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.String &&
                        DateTime.TryParse(l.GetString(), out var t))
                        entry.LastOpened = t; // без ToLocalTime: пишем локальное «настенное» время как есть
                    result.Add(entry);
                }
                catch { /* битый элемент — пропустить, не валить весь конфиг */ }
            }
            return result;
        }

        public override void Write(Utf8JsonWriter writer, List<RecentEntry> value, JsonSerializerOptions options)
        {
            // СОВМЕСТИМОСТЬ: в JSON — только строки путей! Объекты в recentFiles ломали старые
            // сборки (≤2.6.x читают List<string> и объявляли конфиг БИТЫМ — 07.12 инстанс из
            // out\v2.6.3 затёр проекты через дурability-восстановление). Метки времени едут
            // параллельным ключом recentOpened (Config.RecentOpened, см. ConfigManager).
            writer.WriteStartArray();
            foreach (var e in value) writer.WriteStringValue(e.Path);
            writer.WriteEndArray();
        }
    }

    public class Config
    {
        public string Theme { get; set; } = "blender";
        public List<OcioConfig> OcioConfigs { get; set; } = new();
        public string DefaultOcio { get; set; } = "ACES 1.2";
        public List<Preset> Presets { get; set; } = new();
        public List<Profile> Profiles { get; set; } = new();

        /// <summary>Недавние файлы (2.7+: записи с временем; конфиги до 2.7 — строки, мигрирует конвертер).
        /// В JSON пишется СТРОКАМИ путей (legacy-совместимость со старыми сборками).</summary>
        [JsonConverter(typeof(RecentEntryListConverter))]
        public List<RecentEntry> RecentFiles { get; set; } = new();

        /// <summary>Метки времени RecentFiles (ISO, позиционно к recentFiles) — параллельный
        /// legacy-ключ: старые сборки его не знают и игнорируют (при их сохранении метки
        /// теряются — приемлемо), новые возвращают их на место в ConfigManager.Deserialize.</summary>
        public List<string> RecentOpened { get; set; } = new();

        /// <summary>Закреплённые файлы проектов — всегда сверху списка PROJECTS.</summary>
        public List<string> PinnedProjectFiles { get; set; } = new();

        public List<string> ScanPaths { get; set; } = new();
        public List<string> ProjectRoots { get; set; } = new();
        public bool AnimationEnabled { get; set; } = true;
        public bool TopMostEnabled { get; set; } = false;
        public bool CheckUpdates { get; set; } = true;
        /// <summary>Глобальный хоткей: показать/спрятать лаунчер поверх всего.</summary>
        public bool HotkeyEnabled { get; set; } = true;

        /// <summary>Сочетание глобального хоткея в каноническом виде («Ctrl+Alt+F» — дефолт).
        /// Битая строка при старте откатывается к дефолту (HotkeyService). Едет в SettingsExport.</summary>
        public string Hotkey { get; set; } = "Ctrl+Alt+F";

        /// <summary>Авто-английская раскладка в DCC (Houdini/Maya): фоновый сторож DccEnLayout.
        /// Преференс едет в SettingsExport; машинный эффект (exe в %LOCALAPPDATA%, HKCU Run,
        /// процесс) применяет EnLayoutService — сторож живёт независимо от лаунчера.</summary>
        public bool EnLayoutEnabled { get; set; } = false;

        /// <summary>Сторож раскладки/NumLock на ВСЕ приложения лаунчера (пресеты: Blender, Nuke,
        /// Painter…), а не только на список Houdini/Maya. false — прежний узкий список.
        /// Юзер 08.12: «расширить на все остальные приложения (Nuke, Blender, SP и тд)».</summary>
        public bool EnLayoutAllApps { get; set; } = true;

        /// <summary>Nuke (scope B): инжект OCIO в нативный колор-менеджмент Nuke (project config
        /// через plugin-скрипт в NUKE_PATH) вместо env-лока. false — старое поведение (env OCIO).</summary>
        public bool NukeOcioInject { get; set; } = true;

        /// <summary>Проверка формата OCIO против библиотеки приложения до запуска: несовместимый конфиг
        /// даёт предупреждение, запуск отменяется (разово можно согласиться на комплектный ACES 1.2).
        /// false — без проверки, как до v2.9.8.</summary>
        public bool OcioCompatEnabled { get; set; } = true;

        /// <summary>Painter: при открытии Legacy-.spp с выбранным OCIO предлагать переключить проект
        /// в OpenColorIO (только по согласию, проект не сохраняется). false — не предлагать.</summary>
        public bool PainterOcioOfferEnabled { get; set; } = true;

        /// <summary>NumLock ON при фокусе DCC (numpad-навигация не умирает): тот же сторож,
        /// что и авто-раскладка (DccEnLayout), работает и без неё.</summary>
        public bool NumLockEnabled { get; set; } = true;

        /// <summary>Preflight файлового запуска: предупреждать в статус-баре о недоступном
        /// корне проекта / полном диске / пропавшем OCIO-файле ДО старта DCC.</summary>
        public bool PreflightEnabled { get; set; } = true;

        /// <summary>PowerBoost: схема питания High Performance, пока запущен DCC; при выходе
        /// последнего прежняя схема восстанавливается (см. PowerBoostService).</summary>
        public bool PowerBoostEnabled { get; set; } = true;

        /// <summary>PowerBoost: GUID прежней схемы питания ("" = схему не меняли).
        /// Машинно-локально: в SettingsExport/синк не едет, переживает краш лаунчера.</summary>
        public string PowerPrevScheme { get; set; } = "";

        /// <summary>«Открыть в FLOMASTER» в контекстном меню проводника (verb HKCU, CLI --open).</summary>
        public bool ExplorerIntegration { get; set; } = true;

        /// <summary>DeviceName монитора, на котором оверлей был закрыт последний раз.</summary>
        public string OverlayScreenDeviceName { get; set; } = "";

        /// <summary>Оверлей поверх всех окон (отключается, если мешает).</summary>
        public bool OverlayTopmost { get; set; } = true;

        /// <summary>Хоткей открывает полноэкранный дашборд (false — маленькое окно).</summary>
        public bool HotkeyOpensDashboard { get; set; } = true;

        /// <summary>При старте показывать полноэкранный дашборд (false — маленькое окно).</summary>
        public bool StartupDashboard { get; set; } = false;

        /// <summary>Старт свёрнутым в трей: окна не показываются, лаунчер доступен по хоткею/трею.</summary>
        public bool StartMinimized { get; set; } = false;

        /// <summary>Классический маленький виджет MainWindow (LEGACY, заморожен): false — компакт-дашборд.</summary>
        public bool ClassicWidgetEnabled { get; set; } = false;

        /// <summary>Отступ компактного окна от верха/низа рабочей области (DIP).</summary>
        public double CompactMarginVertical { get; set; } = 0;

        /// <summary>Отступ компактного окна от правого края рабочей области (DIP).</summary>
        public double CompactMarginRight { get; set; } = 0;

        /// <summary>Bounds компактного вида (DIP). Width/Height ≤ 0 — не сохранялись: дефолт у правого края.</summary>
        public double CompactLeft { get; set; } = 0;
        public double CompactTop { get; set; } = 0;
        public double CompactWidth { get; set; } = 0;
        public double CompactHeight { get; set; } = 0;

        /// <summary>Последний успешный запуск (Resume-чип). null — запусков ещё не было;
        /// в конфиг не пишется (WhenWritingNull) — свежая установка без «null»-шума.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public LastLaunchInfo? LastLaunch { get; set; }

        /// <summary>Показывать Resume-чип в дашборде (запись LastLaunch идёт и при выкл).</summary>
        public bool ShowResumeChip { get; set; } = true;

        /// <summary>OCIO-оверрайд по корню проектов: путь корня → имя конфига ("" — нет оверрайда).</summary>
        public Dictionary<string, string> ProjectRootOcio { get; set; } = new();

        /// <summary>Shot-контекст: env-блок по корню проектов (путь корня → «KEY=VALUE» на строку,
        /// формат Profile.Env). Применяется к файловым запускам внутри корня поверх системного
        /// окружения; значения и аргументы раскрывают %PROJECT_ROOT% / %FILE% / %FILE_DIR%.
        /// Машино-локальный: в SettingsExport/синк не едет (как ProjectRootOcio).</summary>
        public Dictionary<string, string> ProjectRootEnv { get; set; } = new();

        /// <summary>Мета размер/дата в строках Projects дашборда.</summary>
        public bool ProjectFileDetailsEnabled { get; set; } = true;

        /// <summary>Акцентная подсветка хвоста версии _vNNN в именах Projects/Recent.</summary>
        public bool HighlightFileVersionEnabled { get; set; } = true;

        /// <summary>Адаптивная раскладка колонок дашборда (false — всегда 3 колонки).</summary>
        public bool AdaptiveLayoutEnabled { get; set; } = true;

        /// <summary>Относительные ширины колонок wide-дашборда (3 star-веса; дефолт 1.25 : 1 : 1).
        /// Меняются перетаскиванием разделителей колонок; нормализуются при загрузке.</summary>
        public List<double> DashboardColumnWeights { get; set; } = new() { 1.25, 1.0, 1.0 };

        /// <summary>Версия, которую юзер решил пропустить («v2.7.0»): баннер на неё не реагирует.</summary>
        public string SkipVersion { get; set; } = "";

        /// <summary>Масштаб интерфейса лаунчера (1.0 / 1.25 / 1.5), LayoutTransform поверх PMv2.</summary>
        public double UiScale { get; set; } = 1.0;

        /// <summary>Масштаб статус-бара (1.0 / 1.3 / 1.6): крупнее шрифты, чипы и иконки.</summary>
        public double StatusBarScale { get; set; } = 1.0;

        /// <summary>Поле поиска включено (Ctrl+K / строка в дашборде).</summary>
        public bool SearchEnabled { get; set; } = true;

        /// <summary>Минимальный уровень лога: debug / info / warn / error.</summary>
        public string LogLevel { get; set; } = "info";

        /// <summary>История поисковых запросов дашборда (cap 10, свежие сверху).</summary>
        public List<string> SearchHistory { get; set; } = new();

        /// <summary>Сортировка списка проектов: name (алфавит) | date (свежие сверху) | app (по софтам). Аддитивно.</summary>
        public string ProjectsSort { get; set; } = "name";

        /// <summary>
        /// Папка мультистанционного синка (наблюдаемая облаком/NAS). Машино-специфичная —
        /// в SettingsExport не едет. Пустая — фича выключена молча.
        /// </summary>
        public string SyncFolder { get; set; } = "";

        /// <summary>Обработанные файлы синка: имя файла → hash8 содержимого. Машино-локально,
        /// не экспортируется: файл, чей hash совпал с записанным, повторно не предлагается.</summary>
        public Dictionary<string, string> SyncSeen { get; set; } = new();
    }

    public class OcioConfig
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";

        // Запись = канон, поставляемый с установкой (ocio\config.ocio рядом с exe).
        // Путь канона перепривязывается при старте к файлу текущей установки:
        // сохранённый в launcher_config путь переживает установки/обновления
        // и законсервирует устаревшую копию (кейс второго ПК, 01.10).
        private bool? _canon;
        public bool IsCanon { get => _canon == true; set => _canon = value; }
        internal bool HasCanonFlag => _canon.HasValue;

        /// <summary>Встроенный конфиг установки (ocio\configs\*.ocio): рантайм-мердж из ConfigManager,
        /// не персистится и не едет в синк, удалять нельзя. «Как в Nuke» — готовые пресеты в комплекте.</summary>
        public bool BuiltIn { get; set; }

        /// <summary>
        /// Псевдо-запись «запуск без OCIO» (дефолтный колор-менеджмент приложения).
        /// Экземпляр инжектится VM в начало списка и НИКОГДА не попадает в
        /// launcher_config. Отличать осознанный «без OCIO» от сломанного конфига
        /// (пустой Path): иначе WARN «reinstall from zip» прилетит каждому,
        /// кто выбрал дефолт. Имя резервируется (ConfigManager.NoOcioName).
        /// </summary>
        public bool IsNoOcio { get; set; }
    }

    public class Preset
    {
        public string Name { get; set; } = "";
        public string Exe { get; set; } = "";

        // Аргументы, вшитые в пресет сканером (NukeX у единого бинарника Nuke 16+: --nukex).
        // Комбинируются с пользовательскими при каждом запуске, в профили не пишутся:
        // профиль хранит только юзерские аргументы и ссылку на пресет по имени.
        public string Args { get; set; } = "";

        // Родная .ico вместо иконки exe (NukeX: NukeXApp.ico рядом с общим бинарником).
        // Без неё плитки Nuke и NukeX неотличимы: exe один, иконки и подзаголовок совпадают.
        public string IconPath { get; set; } = "";

        public string CombineArgs(string userArgs)
        {
            var baked = (Args ?? "").Trim();
            var user = (userArgs ?? "").Trim();
            if (baked == "") return user;
            if (user == "") return baked;
            return $"{baked} {user}";
        }

        // Переопределения ролей OCIO на уровень запуска (роль -> colorspace).
        // Канонический .ocio никогда не модифицируется: при запуске собирается
        // вариант конфига в %APPDATA%\FLOMASTER\variants\ и OCIO указывает на него.
        public Dictionary<string, string>? RoleOverrides { get; set; }
    }

    /// <summary>
    /// Именованный слепок состояния запуска: пресет, аргументы, OCIO-конфиг.
    /// Ссылки по имени (пресет/конфиг могут редактироваться после создания профиля).
    /// Переопределения ролей не копируются — едут вместе с пресетом.
    /// </summary>
    public class Profile
    {
        public string Name { get; set; } = "";
        public string PresetName { get; set; } = "";
        public string OcioName { get; set; } = "";
        public string Args { get; set; } = "";

        // Переменные окружения профиля: «KEY=VALUE», строка на переменную. Мержится поверх
        // системного env при запуске профиля; пусто = ничего не трогать. Автоматический экспорт не включает локальные значения.
        public string Env { get; set; } = "";
    }

    /// <summary>Слепок последнего успешного запуска — источник Resume-чипа.</summary>
    public class LastLaunchInfo
    {
        public string PresetName { get; set; } = "";
        public string OcioName { get; set; } = "";
        /// <summary>Файл, с которым запускался (null — запуск был без файла).</summary>
        public string? FilePath { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class ThemeColors
    {
        public string Name { get; set; } = "";

        /// <summary>База кастомного слота (custom_theme.json): чьи цвета достраивают
        /// незаданные поля файла. Используется только ThemeManager.LoadCustomTheme.</summary>
        public string BasedOn { get; set; } = "";
        public string Bg { get; set; } = "";
        public string Panel { get; set; } = "";
        public string Accent { get; set; } = "";
        public string Text { get; set; } = "";
        public string Dim { get; set; } = "";
        public string Border { get; set; } = "";
        // Text color on accent-colored surfaces (light accents need dark text). Default white.
        public string AccentText { get; set; } = "#FFFFFF";
    }

    /// <summary>
    /// Файл переноса настроек между машинами. Машино-специфичное (пути exe, пути OCIO)
    /// сознательно НЕ экспортируется: пресеты матчатся по имени, пути остаются локальными.
    /// </summary>
    public class SettingsExport
    {
        public string App { get; set; } = "FLOMASTER";
        public string MachineName { get; set; } = "";
        public string ExportedAt { get; set; } = "";
        public string Theme { get; set; } = "";
        public bool AnimationEnabled { get; set; } = true;
        public bool TopMostEnabled { get; set; } = false;
        public bool CheckUpdates { get; set; } = true;
        /// <summary>Глобальный хоткей: показать/спрятать лаунчер поверх всего.</summary>
        public bool HotkeyEnabled { get; set; } = true;
        /// <summary>Сочетание глобального хоткея. Пустое (экспорты до этой версии) не трогает текущее.</summary>
        public string Hotkey { get; set; } = "";
        /// <summary>Nullable: экспорты до v2.6.2 поля не несут — null не трогает текущее состояние
        /// (bool-false молча выключал бы включённый сторож при импорте старого файла).</summary>
        public bool? EnLayoutEnabled { get; set; }

        /// <summary>Nullable: экспорты до v2.9 поля не несут — null не трогает текущее состояние.</summary>
        public bool? NukeOcioInject { get; set; }

        /// <summary>Nullable: экспорты до v2.9 поля не несут — null не трогает текущее состояние.</summary>
        public bool? NumLockEnabled { get; set; }

        /// <summary>Nullable: экспорты до этой версии поля не несут — null не трогает текущее состояние.</summary>
        public bool? EnLayoutAllApps { get; set; }

        /// <summary>Nullable: экспорты до v2.9.8 поля не несут — null не трогает текущее состояние.</summary>
        public bool? OcioCompatEnabled { get; set; }
        public bool? PainterOcioOfferEnabled { get; set; }
        public List<Profile> Profiles { get; set; } = new();
        public List<string> ProjectRoots { get; set; } = new();
    }
}

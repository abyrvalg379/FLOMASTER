using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    /// <summary>Хранилище конфига. Папка инъектится: тесты работают на temp, приложение — на %APPDATA%.</summary>
    public interface IConfigStore
    {
        Config Load();
        void Save(Config config);
    }

    public class ConfigManager : IConfigStore
    {
        // Зарезервированное имя канон-записи (сидинг с v2.0). Записи с этим именем
        // без явного флага — legacy-сидинг, мигрируют в IsCanon при загрузке.
        public const string CanonName = "ACES 1.2";

        // Резервированное имя псевдо-конфига «запуск без OCIO» (OcioConfig.IsNoOcio).
        // В launcher_config не хранится, но резервируется, чтобы пользовательский
        // конфиг с таким именем не конфликтовал с ним в списках/профилях.
        public const string NoOcioName = "No OCIO";

        /// <summary>
        /// Зафиксированные роли Blender (решение юзера 07.12, канон blender52-ocio-defaults):
        /// пайплайн печёт все текстуры в линейном ACEScg — автоматика Blender должна давать acescg.
        /// Контракт живёт в коде (как SP-роли) и самовосстанавливается в Load: blender-пресеты
        /// БЕЗ оверрайдов получают набор — переживает перезапись конфига, переустановку и импорт
        /// синка. Ручные оверрайды через панель OCIO ROLES главные (не трогаются).
        /// </summary>
        public static readonly Dictionary<string, string> BlenderRoleDefaults = new()
        {
            ["default_byte"] = "acescg",
            ["texture_paint"] = "acescg",
            ["matte_paint"] = "acescg",
        };

        /// <summary>Self-heal ролей Blender: true = были изменения (нужен Save).</summary>
        private static bool EnsureBlenderRoleDefaults(Config config)
        {
            var changed = false;
            foreach (var p in config.Presets)
            {
                if (p.RoleOverrides is { Count: > 0 }) continue; // ручные правки юзера не трогаем
                var n = (p.Name ?? "") + (p.Exe ?? "");
                if (!n.Contains("blender", StringComparison.OrdinalIgnoreCase)
                    && !n.Contains("k-cycle", StringComparison.OrdinalIgnoreCase)) continue;
                p.RoleOverrides = new Dictionary<string, string>(BlenderRoleDefaults);
                changed = true;
            }
            return changed;
        }

        /// <summary>Миграция регистра подписей 2.7: «NO OCIO» → «No OCIO», «ocio config» → «OCIO Config».
        /// Ссылки (DefaultOcio, профили) обновляются вместе с именами. true = были изменения.</summary>
        private static bool NormalizeNames(Config config)
        {
            var changed = false;
            foreach (var c in config.OcioConfigs)
            {
                if (c.Name == "NO OCIO") { c.Name = NoOcioName; changed = true; }
                else if (c.Name == "ocio config") { c.Name = "OCIO Config"; changed = true; }
            }
            if (config.DefaultOcio == "NO OCIO") { config.DefaultOcio = NoOcioName; changed = true; }
            else if (config.DefaultOcio == "ocio config") { config.DefaultOcio = "OCIO Config"; changed = true; }
            foreach (var p in config.Profiles)
                if (p.OcioName == "NO OCIO") { p.OcioName = NoOcioName; changed = true; }
                else if (p.OcioName == "ocio config") { p.OcioName = "OCIO Config"; changed = true; }
            return changed;
        }

        private readonly string _dir;
        private string ConfigPath => Path.Combine(_dir, "launcher_config.json");
        private string BackupPath => ConfigPath + ".bak";

        private static readonly JsonSerializerOptions WriteOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly JsonSerializerOptions ReadOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static Config? Deserialize(string json)
        {
            var config = JsonSerializer.Deserialize<Config>(json, ReadOptions);
            if (config != null)
            {
                // метки времени Recent едут параллельным ключом recentOpened (recentFiles —
                // строки для старых сборок) — вернуть их на место после десериализации
                for (int i = 0; i < config.RecentFiles.Count && i < config.RecentOpened.Count; i++)
                    if (DateTime.TryParse(config.RecentOpened[i], out var t))
                        config.RecentFiles[i].LastOpened = t;
            }
            return config;
        }

        private static string Serialize(Config config)
        {
            // recentFiles пишется строками (legacy: старые сборки ≤2.6.x читают List<string>
            // и на объектах объявляли конфиг битым — затирание проектов 07.12); метки времени —
            // позиционно в recentOpened (старые сборки ключ игнорируют)
            config.RecentOpened = new List<string>();
            foreach (var e in config.RecentFiles)
                config.RecentOpened.Add(e.LastOpened == DateTime.MinValue ? "" : e.LastOpened.ToString("o"));
            return JsonSerializer.Serialize(config, WriteOptions);
        }

        public ConfigManager() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FLOMASTER")) { }

        public ConfigManager(string dir)
        {
            _dir = dir;
        }

        public Config Load()
        {
            if (!File.Exists(ConfigPath))
            {
                Logger.Log("Config", "No config file found, creating default", "info");
                var defaultConfig = GetDefault();
                Save(defaultConfig);
                return defaultConfig;
            }

            try
            {
                var config = Deserialize(File.ReadAllText(ConfigPath));

                if (config == null)
                {
                    Logger.Log("Config", "Config deserialized to null, recovering", "warn");
                    BackupCorruptedConfig();
                    return Recover();
                }

                // свежая установка / миграция: поля projectRootOcio может не быть,
                // десериализатор может принести явный null — нормализуем до пустой мапы
                config.ProjectRootOcio ??= new();
                config.ProjectRootEnv ??= new();
                config.DashboardColumnWeights ??= new() { 1.25, 1.0, 1.0 };

                if (NormalizeColumnWeights(config) | NormalizePaths(config) | NormalizeNames(config) | EnsureBlenderRoleDefaults(config)) Save(config); // починенные пути/имена/роли/веса колонок персистятся
                Logger.Log("Config", $"Loaded: {config.Presets.Count} presets, theme={config.Theme}", "info");
                return config;
            }catch (JsonException ex)
            {
                Logger.Log("Config", $"JSON parse error: {ex.Message}", "error");
                BackupCorruptedConfig();
                return Recover();
            }
            catch (IOException ex)
            {
                Logger.Log("Config", $"IO error reading config: {ex.Message}", "error");
                return Recover();
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Log("Config", $"Access denied: {ex.Message}", "error");
                return Recover();
            }
        }

        public void Save(Config config)
        {
            try
            {
                if (!Directory.Exists(_dir))
                    Directory.CreateDirectory(_dir);

                WriteAtomic(Serialize(config), backup: true);
            }
            catch (IOException ex)
            {
                Logger.Log("Config", $"IO error saving config: {ex.Message}", "error");
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Log("Config", $"Access denied saving config: {ex.Message}", "error");
            }
        }

        /// <summary>Атомарная запись: tmp + File.Replace/File.Move — живой файл не бывает
        /// полузаписанным (прецедент «конфиг терялся» при падении посреди записи).
        /// backup: true — предыдущая хорошая копия уезжает в launcher_config.json.bak.</summary>
        private void WriteAtomic(string json, bool backup)
        {
            var tmp = ConfigPath + ".tmp";
            File.WriteAllText(tmp, json);
            if (backup && File.Exists(ConfigPath))
            {
                if (File.Exists(BackupPath)) File.Delete(BackupPath); // Replace перезаписывает бэкап не на всех ОС
                File.Replace(tmp, ConfigPath, BackupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tmp, ConfigPath, overwrite: true);
            }
        }

        /// <summary>Конфиг не читается: откат на последнюю хорошую копию (.bak), иначе дефолт.
        /// Пишет восстановленное БЕЗ ротации бэкапа — иначе .bak отравляется битым содержимым
        /// и следующее восстановление принесёт мусор.</summary>
        private Config Recover()
        {
            if (File.Exists(BackupPath))
            {
                try
                {
                    var recovered = Deserialize(File.ReadAllText(BackupPath));
                    if (recovered != null)
                    {
                        recovered.ProjectRootOcio ??= new();
                        recovered.ProjectRootEnv ??= new();
                        recovered.DashboardColumnWeights ??= new() { 1.25, 1.0, 1.0 };
                        NormalizeColumnWeights(recovered);
                        Logger.Log("Config", $"Config recovered from backup: {BackupPath}", "warn");
                        Heal(recovered);
                        return recovered;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log("Config", $"Backup unusable: {ex.Message}", "error");
                }
            }
            Logger.Log("Config", "No usable backup, falling back to defaults", "warn");
            var config = GetDefault();
            Heal(config);
            return config;
        }

        /// <summary>Веса колонок wide-дашборда: ровно 3 конечных положительных числа, иначе дефолт
        /// 1.25 : 1 : 1. Возвращает true, если конфиг был поправлен (нужен Save).</summary>
        public static bool NormalizeColumnWeights(Config config)
        {
            var w = config.DashboardColumnWeights;
            bool ok = w != null && w.Count == 3;
            if (ok)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (double.IsNaN(w[i]) || double.IsInfinity(w[i]) || w[i] <= 0.05) { ok = false; break; }
                }
            }
            if (ok) return false;
            config.DashboardColumnWeights = new List<double> { 1.25, 1.0, 1.0 };
            return true;
        }

        /// <summary>Перезапись битого файла вылеченным конфигом, без ротации .bak.</summary>
        private void Heal(Config config)
        {
            try
            {
                if (!Directory.Exists(_dir))
                    Directory.CreateDirectory(_dir);
                WriteAtomic(Serialize(config), backup: false);
            }
            catch (Exception ex)
            {
                Logger.Log("Config", $"Heal write failed: {ex.Message}", "warn");
            }
        }

        private void BackupCorruptedConfig()
        {
            try
            {
                var backupPath = ConfigPath + $".backup_{DateTime.Now:yyyyMMdd_HHmmss}";
                File.Copy(ConfigPath, backupPath, true);
                Logger.Log("Config", $"Corrupted config backed up to: {backupPath}", "warn");
            }
            catch (Exception ex)
            {
                Logger.Log("Config", $"Failed to backup corrupted config: {ex.Message}", "error");
            }
        }

        private Config GetDefault()
        {
            var ocioPath = FindOcioConfig();

            return new Config
            {
                Theme = "blender",
                OcioConfigs = new()
                {
                    new() { Name = CanonName, Path = ocioPath, IsCanon = true }
                },
                DefaultOcio = CanonName,
                Presets = new(),
                RecentFiles = new(),
                ScanPaths = new(),
                AnimationEnabled = true,
                TopMostEnabled = false
            };
        }

        private static string FindOcioConfig()
        {
            var searchPaths = new[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ocio", "config.ocio"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "ocio", "config.ocio"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "ocio", "config.ocio")
            };

            foreach (var path in searchPaths)
            {
                var fullPath = Path.GetFullPath(path);
                if (File.Exists(fullPath))
                {
                    Logger.Log("Config", $"Found OCIO config at: {fullPath}", "info");
                    return fullPath;
                }
            }

            Logger.Log("Config", "No OCIO config found in search paths", "warn");
            return null;
        }

        /// <summary>
        /// Встроенные конфиги установки (ocio\configs\*.ocio рядом с exe) — «как в Nuke»:
        /// готовые пресеты в комплекте (ACES 1.3, ACES 2.0 Studio от Academy, BSD-3-Clause).
        /// Рантайм-мердж в COLOR CONFIG из RefreshOcioConfigs: не персистятся, не едут в синк.
        /// </summary>
        public static List<OcioConfig> FindBuiltInConfigs()
        {
            var result = new List<OcioConfig>();
            var searchDirs = new[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ocio", "configs"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "ocio", "configs"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "ocio", "configs")
            };
            try
            {
                foreach (var dir in searchDirs)
                {
                    var full = Path.GetFullPath(dir);
                    if (!Directory.Exists(full)) continue;
                    foreach (var file in Directory.GetFiles(full, "*.ocio"))
                        result.Add(new OcioConfig
                        {
                            Name = Path.GetFileNameWithoutExtension(file),
                            Path = file,
                            BuiltIn = true
                        });
                    break; // первый найденный каталог configs — как в FindOcioConfig
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Config", $"Built-in OCIO scan failed: {ex.Message}", "warn");
            }
            return result;
        }

        /// <summary>
        /// Ремонт OCIO-путей (пустые и протухшие) + перепривязка канона. true — что-то изменено, нужно Save.
        /// Канон (IsCanon) следует за установкой: путь перепривязывается к ocio рядом с exe,
        /// потому что инсталлер/апдейтер синхронизируют именно эту папку. Сохранённый в
        /// launcher_config путь иначе законсервирует старую копию конфига навсегда.
        /// </summary>
        private bool NormalizePaths(Config config)
        {
            bool changed = false;
            var canonPath = FindOcioConfig();

            foreach (var ocio in config.OcioConfigs)
            {
                // миграция: «ACES 1.2» без флага — сидинг старых версий, это канон
                if (!ocio.IsCanon && ocio.Name == CanonName)
                {
                    ocio.IsCanon = true;
                    changed = true;
                }

                if (ocio.IsCanon)
                {
                    if (canonPath != null && !SameFile(ocio.Path, canonPath))
                    {
                        Logger.Log("Config", $"Canon '{ocio.Name}' follows shipped config: {canonPath} (was: {(string.IsNullOrEmpty(ocio.Path) ? "null" : ocio.Path)})", "info");
                        ocio.Path = canonPath;
                        changed = true;
                    }
                    else if (canonPath == null && !string.IsNullOrEmpty(ocio.Path) && File.Exists(ocio.Path))
                    {
                        // установка без папки ocio (exe-only апдейтер): сохранённый путь — единственный
                        // известный конфиг, оставляем; ApplyOcio предупредит, если и он протухнет
                        Logger.Log("Config", $"Canon '{ocio.Name}': shipped config not found next to exe, keeping {ocio.Path}", "warn");
                    }
                    continue;
                }

                // пользовательская запись: File.Exists(null/"") = false — чиним пустые
                // и протухшие пути (перепривязкой на канон установки)
                if (!File.Exists(ocio.Path))
                {
                    Logger.Log("Config", string.IsNullOrEmpty(ocio.Path)
                        ? $"OCIO '{ocio.Name}' has no file path, searching..."
                        : $"OCIO path not found: {ocio.Path}, searching...", "warn");
                    if (canonPath != null)
                    {
                        ocio.Path = canonPath;
                        changed = true;
                        Logger.Log("Config", $"OCIO path fixed to: {canonPath}", "info");
                    }
                }
            }

            if (config.OcioConfigs.Count == 0)
            {
                if (canonPath != null)
                {
                    config.OcioConfigs.Add(new() { Name = CanonName, Path = canonPath, IsCanon = true });
                    config.DefaultOcio = CanonName;
                    changed = true;
                    Logger.Log("Config", "Added default OCIO config", "info");
                }
            }

            return changed;
        }

        /// <summary>Тот же файл? Полные пути, без учёта регистра (Windows).</summary>
        private static bool SameFile(string? a, string b)
        {
            if (string.IsNullOrEmpty(a)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a, b, StringComparison.Ordinal); }
        }
    }
}

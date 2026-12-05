using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Dashboard
{
    /// <summary>
    /// Host-объект для HTML-дашборда (AddHostObjectToScript, window.flomaster): контракт моста —
    /// все методы async и возвращают JSON-строки. Тонкая обёртка над MainViewModel/сервисами:
    /// логика остаётся в VM, здесь — только сериализация и маршрутизация. Классика не тронута.
    /// </summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public class DashboardBridge : IDisposable
    {
        private static readonly JsonSerializerOptions Json = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly MainViewModel _vm;
        private readonly ProcessTracker _tracker;

        /// <summary>Push C# → JS (PostWebMessageAsJson): событие + полезная нагрузка.</summary>
        private readonly Action<string, object> _post;

        // подписки держим экземплярами: окно открывается/закрывается многократно —
        // без Dispose мосты копятся в VM, а _post мёртвого окна спамит warn в лог
        private readonly Action _onTrackerChanged;
        private readonly System.ComponentModel.PropertyChangedEventHandler _onVmChanged;

        public DashboardBridge(MainViewModel vm, ProcessTracker tracker, Action<string, object> post)
        {
            _vm = vm;
            _tracker = tracker;
            _post = post;

            _onTrackerChanged = () => _post("runningChanged", new { running = Running() });
            _tracker.Changed += _onTrackerChanged;

            // тему меняют и из классики (SettingsDialog) — токены уходят в HTML без перезагрузки
            _onVmChanged = (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.SelectedTheme))
                    _post("themeChanged", new { tokens = ThemeTokens(_vm.SelectedTheme) });
            };
            _vm.PropertyChanged += _onVmChanged;
        }

        /// <summary>Отписка от событий: зовётся из Closed окна рядом с Dispose трекера.</summary>
        public void Dispose()
        {
            _tracker.Changed -= _onTrackerChanged;
            _vm.PropertyChanged -= _onVmChanged;
        }

        // ---- состояние ----

        // Имена методов — camelCase под JS-контракт: COM-прокси WebView2 case-sensitive,
        // PascalCase давал «Unable to call method on non-function» на каждый вызов.
        // Проверка регистров — смоук-чек сверки bridge.js ↔ этот файл.

        public Task<string> getState()
        {
            var state = new
            {
                apps = _vm.Presets.Select(p => new
                {
                    id = p.Name,
                    name = p.Name,
                    exe = SafeFileName(p.Exe),
                    badge = string.IsNullOrWhiteSpace(p.Args) ? ""
                        : p.Args.Trim() == "--nukex" ? "X MODE" : p.Args.Trim().ToUpperInvariant(),
                    icon = IconService.GetPngDataUri(p.Exe, p.IconPath)
                }),
                roots = _vm.ProjectRoots.Select(root => new
                {
                    name = RootDisplayName(root),
                    files = _vm.GetProjectFiles(root).Select(f =>
                    {
                        var fi = new FileInfo(f);
                        return new
                        {
                            path = f,
                            name = fi.Name,
                            size = fi.Exists ? fi.Length : 0,
                            mtime = fi.Exists ? fi.LastWriteTimeUtc.Subtract(DateTime.UnixEpoch).TotalMilliseconds : 0
                        };
                    })
                }),
                recent = _vm.RecentFiles.Select(r => new
                {
                    path = r.Path,
                    lastOpened = r.LastOpened == DateTime.MinValue ? 0
                        : r.LastOpened.Subtract(DateTime.UnixEpoch).TotalMilliseconds
                }),
                roles = _vm.OcioRoleRows.Select(r => new
                {
                    key = r.RoleName,
                    value = RoleValue(r),
                    isOverride = r.IsOverridden
                }),
                configs = _vm.OcioConfigs.Select(c => new
                {
                    name = c.Name,
                    builtin = c.BuiltIn,
                    active = ReferenceEquals(c, _vm.SelectedOcio)
                }),
                profiles = _vm.Profiles.Select(p => new
                {
                    name = p.Name,
                    preset = p.PresetName,
                    ocio = p.OcioName
                }),
                running = Running(),
                settings = new
                {
                    theme = _vm.SelectedTheme,
                    topmost = _vm.TopMostEnabled,
                    // version: добавление к контракту (одобрено) — вер-чип HTML без хардкода
                    version = Version()
                },
                // токены активной темы — начальный рендер сразу в палитре приложения
                tokens = ThemeTokens(_vm.SelectedTheme)
            };
            return Task.FromResult(JsonSerializer.Serialize(state, Json));
        }

        // ---- команды ----

        public Task<string> launch(string appId, string configName)
        {
            var preset = _vm.Presets.FirstOrDefault(p => p.Name == appId);
            if (preset == null) return Ok($"Unknown app: {appId}");
            var cfg = _vm.OcioConfigs.FirstOrDefault(c => c.Name == configName);
            if (cfg != null) _vm.SelectedOcio = cfg;
            _vm.SelectedPreset = preset;
            _vm.LaunchCommand.Execute(null);
            return Ok($"Launch: {appId} · OCIO: {configName}");
        }

        public Task<string> openFile(string path) => Run(() =>
        {
            if (_vm.RecentFiles.Any(r => r.Path == path)) _vm.OpenRecentFile(path);
            else _vm.OpenProjectFile(path);
            return $"Open: {Path.GetFileName(path)}";
        });

        public Task<string> setConfig(string name) => Run(() =>
        {
            var cfg = _vm.OcioConfigs.FirstOrDefault(c => c.Name == name);
            if (cfg == null) return $"Unknown config: {name}";
            _vm.SelectedOcio = cfg;
            return $"OCIO config: {name}";
        });

        public Task<string> applyProfile(string name) => Run(() =>
        {
            var p = _vm.Profiles.FirstOrDefault(x => x.Name == name);
            if (p == null) return $"Unknown profile: {name}";
            _vm.ApplyProfile(p);
            return $"Profile applied: {name}";
        });

        public Task<string> saveProfile(string name) => Run(() =>
        {
            // имя приходит из HTML-инпута (prompt в WebView2 не работает) — сразу в CreateProfile,
            // минуя диалог SaveProfileCommand
            if (_vm.SelectedPreset == null) return "No app selected";
            return _vm.CreateProfile(name, _vm.SelectedPreset, _vm.SelectedOcio, _vm.ArgsText?.Trim() ?? "", _vm.EnvText?.Trim() ?? "")
                ? $"Profile saved: {name}"
                : "Profile not saved";
        });

        public Task<string> clearRecent() => Run(() =>
        {
            _vm.ClearRecentCommand.Execute(null);
            return "Recent cleared";
        });

        public Task<string> resetRoles() => Run(() =>
        {
            _vm.ResetRolesCommand.Execute(null);
            return "Roles reset to config";
        });

        public Task<string> focusRunning(int pid) =>
            Task.FromResult(JsonSerializer.Serialize(new { message = _tracker.Focus(pid) ? $"Focus: {pid}" : "No main window" }, Json));

        public Task<string> closeRunning(int pid) => Run(() =>
        {
            _tracker.Close(pid);
            return "Close requested";
        });

        public Task<string> rescan() => Run(() =>
        {
            _vm.RescanCommand.Execute(null);
            return "Rescan DCC installs";
        });

        public Task<string> addProjectRoot() => Run(() =>
        {
            _vm.AddProjectRootCommand.Execute(null);
            return "Add project folder…";
        });

        public Task<string> revealInExplorer(string path) => Run(() =>
        {
            if (File.Exists(path) || Directory.Exists(path))
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            return $"Reveal: {Path.GetFileName(path)}";
        });

        public Task<string> setTheme(string name) => Run(() =>
        {
            // в мост может прийти и ключ темы («maya»), и её Name («Maya») — нормализуем к ключу
            var theme = ThemeManager.GetTheme(name.ToLowerInvariant());
            _vm.SelectedTheme = theme.Name;
            _post("themeChanged", new { tokens = ThemeTokens(name) });
            return $"Theme: {theme.Name}";
        });

        // ---- токены темы: ThemeColors → CSS-переменные (применяются в bridge.js) ----

        public static Dictionary<string, string> ThemeTokens(string key)
        {
            var t = ThemeManager.GetTheme(key.ToLowerInvariant());
            // semantic-слой styles.css; primitives остаются как база акцентов/прочего.
            // panel-2 в ThemeColors нет — производная от Panel (чуть светлее, как в темах)
            return new Dictionary<string, string>
            {
                ["--bg"] = t.Bg,
                ["--panel"] = t.Panel,
                ["--panel-2"] = $"color-mix(in oklch, {t.Panel} 84%, white)",
                ["--border"] = t.Border,
                ["--text"] = t.Text,
                ["--dim"] = t.Dim,
                ["--accent"] = t.Accent,
                ["--accent-text"] = t.AccentText
            };
        }

        // ---- helpers ----

        private object Running() => _tracker.Snapshot()
            .Select(r => new { pid = r.Pid, name = r.Name })
            .ToArray();

        private void NotifyState() => _post("stateChanged", new { });

        private Task<string> Run(Func<string> action)
        {
            string message;
            try { message = action(); }
            catch (Exception ex) { message = $"Error: {ex.Message}"; }
            NotifyState();
            return Ok(message);
        }

        private static Task<string> Ok(string message) =>
            Task.FromResult(JsonSerializer.Serialize(new { message }, Json));

        /// <summary>DisplayText = "role: value (config)" — контракту нужно голое value (пикер ролей живёт в классике).</summary>
        private static string RoleValue(OcioRoleRow row)
        {
            var text = row.DisplayText ?? "";
            var i = text.IndexOf(": ", StringComparison.Ordinal);
            var value = i < 0 ? text : text[(i + 2)..];
            var cut = value.IndexOf("   (", StringComparison.Ordinal);
            return cut > 0 ? value[..cut] : value.TrimEnd();
        }

        private static string SafeFileName(string? path) =>
            string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path);

        /// <summary>Короткое имя корня = последний сегмент пути (как чипы в классике).</summary>
        private static string RootDisplayName(string root)
        {
            try { return new DirectoryInfo(root).Name; }
            catch { return root.TrimEnd('\\', '/'); }
        }

        private static string Version()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
}

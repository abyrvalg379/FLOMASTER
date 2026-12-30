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
        private OcioConfig _selectedOcio;

        private string _ocioWarningsText = "";
        private string _ocioOverrideWarnings = "";

        // Роли, значимые для пайплайна (порядок = порядок строк в UI)
        private static readonly string[] RoleUiOrder = { "scene_linear", "rendering", "data", "default_byte", "texture_paint", "reference" };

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

        /// <summary>Текущее имя OCIO для статус-бара (NO OCIO — псевдо-конфиг).</summary>
        public string CurrentOcioName => SelectedOcio?.Name ?? Services.ConfigManager.NoOcioName;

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
            // Не подменяем недоступный именованный конфиг первым элементом списка.
            var selected = OcioConfigs.FirstOrDefault(o => o.Name == _config.DefaultOcio);
            if (selected == null && !string.IsNullOrEmpty(_config.DefaultOcio))
            {
                selected = new OcioConfig { Name = _config.DefaultOcio, BuiltIn = true };
                OcioConfigs.Add(selected);
            }
            SelectedOcio = selected ?? OcioConfigs[0];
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
            if (!hasConfig) { OcioOverrideWarnings = ""; return; }

            List<KeyValuePair<string, string>> roles;
            Dictionary<string, string> colorspaces;
            try { (roles, colorspaces) = _ocio.Parse(SelectedOcio.Path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                OcioOverrideWarnings = "Cannot read OCIO: " + ex.Message;
                return;
            }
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
            UpdateOcioOverrideWarnings(roles, colorspaces);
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

        private void UpdateOcioOverrideWarnings(List<KeyValuePair<string, string>> roles,
            Dictionary<string, string> colorspaces)
        {
            var warns = new List<string>();
            try
            {
                if (SelectedPreset?.RoleOverrides is { } overrides)
                {
                    var names = new HashSet<string>(colorspaces.Keys);
                    foreach (var kv in overrides)
                        if (OcioService.ResolveColorSpace(names, kv.Value) == null)
                            warns.Add($"{kv.Key} -> '{kv.Value}' not in config, override will be dropped at launch");
                }
                if (string.Equals(Path.GetFileName(SelectedPreset?.Exe), "Adobe Substance 3D Painter.exe",
                    StringComparison.OrdinalIgnoreCase) &&
                    PainterOcioService.ResolveRoles(SelectedOcio.Path, roles, colorspaces, out _) is string warning)
                    warns.Add(warning);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warns.Add("Cannot read OCIO: " + ex.Message);
            }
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
    }
}

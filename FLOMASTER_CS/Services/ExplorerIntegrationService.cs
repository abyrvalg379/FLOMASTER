using System;
using System.IO;
using Microsoft.Win32;

namespace FLOMASTER.Services
{
    /// <summary>
    /// «Открыть в FLOMASTER» в контекстном меню проводника (verb HKCU\Software\Classes\&lt;ext&gt;\shell):
    /// правый клик по файлу проекта → CLI --open → тот же пайплайн, что клик в PROJECTS
    /// (роутинг по расширению, OCIO и shot-контекст корня). HKCU — без UAC; Apply(false) прибирает
    /// ключи целиком. Регистрация обновляется на каждом старте (самовосстановление после чисток).
    /// </summary>
    public static class ExplorerIntegrationService
    {
        private const string VerbName = "open_flomaster";

        public static void Apply(bool enabled, string exePath)
        {
            foreach (var ext in UiHelper.ProjectFileExtensions)
            {
                try
                {
                    var keyPath = $"Software\\Classes\\{ext}\\shell\\{VerbName}";
                    if (enabled && File.Exists(exePath))
                    {
                        using var key = Registry.CurrentUser.CreateSubKey(keyPath);
                        key.SetValue("", "Open in FLOMASTER");
                        key.SetValue("Icon", $"\"{exePath}\",0");
                        using var cmd = key.CreateSubKey("command");
                        cmd.SetValue("", $"\"{exePath}\" --open \"%1\"");
                        FixExtensionDefault(ext);
                    }
                    else
                    {
                        Registry.CurrentUser.DeleteSubKeyTree(keyPath, false);
                    }
                }
                catch (Exception ex) { Logger.Log("Explorer", $"{ext}: {ex.Message}", "warn"); }
            }
            Logger.Log("Explorer", enabled ? "context menu registered" : "context menu removed", "info");
        }

        /// <summary>
        /// CreateSubKey создаёт ключ расширения с ПУСТЫМ default — а пустой HKCU-ключ расширения
        /// ПЕРЕКРЫВАЕТ системную ассоциацию HKLM при резолве «чем открыть» (Blender/Maya переставали
        /// открываться двойным кликом — грабля 07.12, проверена на реестре). Чиним ровно как Windows:
        /// выставляем default из HKLM-ProgID. Осознанные значения не трогаем.
        /// </summary>
        private static void FixExtensionDefault(string ext)
        {
            using var key = Registry.CurrentUser.OpenSubKey($"Software\\Classes\\{ext}", writable: true);
            if (key == null || !string.IsNullOrEmpty(key.GetValue("") as string)) return;
            using var lm = Registry.LocalMachine.OpenSubKey($"Software\\Classes\\{ext}");
            var progId = lm?.GetValue("") as string;
            if (string.IsNullOrEmpty(progId)) return;
            key.SetValue("", progId);
            Logger.Log("Explorer", $"{ext}: association default restored to '{progId}'", "info");
        }
    }
}

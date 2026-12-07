using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Services
{
    /// <summary>
    /// Управление фоновым сторожем раскладки DccEnLayout (опция «Auto EN keyboard layout»):
    /// извлекает вшитый в сборку exe в %LOCALAPPDATA%\FLOMASTER, ведёт автозапуск (HKCU Run)
    /// и процесс. Сторож живёт независимо от лаунчера — Dispose только отписывается.
    /// Список процессов и механика переключения — tools\DccEnLayout\DccEnLayout.cs.
    /// </summary>
    public class EnLayoutService : IDisposable
    {
        private const string ExeName = "DccEnLayout";
        private const string LegacyExeName = "HoudiniEnLayout"; // standalone-версия до встройки в лаунчер
        private readonly MainViewModel _vm;
        private bool _disposed;

        private static string TargetDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FLOMASTER");
        private static string TargetPath => Path.Combine(TargetDir, ExeName + ".exe");

        public EnLayoutService(MainViewModel vm)
        {
            _vm = vm;
            _vm.PropertyChanged += OnVmPropertyChanged;
            // старт: привести машину к конфигу (вкл — освежить exe и поднять, выкл — прибрать)
            Apply();
        }

        private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.EnLayoutEnabled)
                || e.PropertyName == nameof(MainViewModel.NumLockEnabled)
                || e.PropertyName == nameof(MainViewModel.EnLayoutAllApps))
                Apply();
        }

        /// <summary>Аргументы сторожа: --numlock — NumLock ON при фокусе, --nolayout —
        /// авто-раскладка выключена (сторож живёт только ради NumLock). Список процессов:
        /// при включённом «All launcher apps» — ВСЕ приложения лаунчера (имена процессов из
        /// путей пресетов: Blender, Nuke, Painter…) ПЛЮС классические Houdini/Maya/mplay;
        /// иначе — дефолт сторожа (только Houdini/Maya). Имена с пробелами — в кавычках.</summary>
        public static string BuildGuardArgs(MainViewModel vm)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (!vm.EnLayoutEnabled) parts.Add("--nolayout");
            if (vm.NumLockEnabled) parts.Add("--numlock");
            if (vm.EnLayoutAllApps)
            {
                var names = new System.Collections.Generic.SortedSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "houdini", "houdinifx", "hindie", "houdinicore", "mplay", "maya"
                };
                foreach (var p in vm.Presets)
                {
                    var n = System.IO.Path.GetFileNameWithoutExtension(p.Exe ?? "");
                    if (!string.IsNullOrWhiteSpace(n)) names.Add(n);
                }
                foreach (var n in names)
                {
                    var ln = n.ToLowerInvariant();
                    parts.Add(ln.Contains(' ') ? "\"" + ln + "\"" : ln);
                }
            }
            return string.Join(" ", parts);
        }

        private void Apply()
        {
            try
            {
                RemoveLegacy(); // двойной сторож не нужен: одиночная инсталляция прибирается тихо
                if (_vm.EnLayoutEnabled || _vm.NumLockEnabled) Enable();
                else Disable();
            }
            catch (Exception ex)
            {
                Logger.Log("EnLayout", $"apply failed: {ex.Message}", "error");
                _vm.StatusText = "Keyboard guard: error (see log)";
            }
        }

        private void Enable()
        {
            var bytes = ReadEmbeddedExe();
            if (bytes == null)
            {
                Logger.Log("EnLayout", "embedded DccEnLayout.exe not found", "error");
                _vm.StatusText = "Keyboard guard: broken build (no embedded exe)";
                return;
            }

            Directory.CreateDirectory(TargetDir);
            // перезапись только при изменении байтов: бессмысленный рестарт бойкого сторожа не нужен
            var changed = !File.Exists(TargetPath) || !File.ReadAllBytes(TargetPath).SequenceEqual(bytes);
            if (changed)
            {
                KillProcess(ExeName); // exe может быть запущен — файл залочен
                WriteExeWithRetry(TargetPath, bytes);
            }

            // аргументы запуска: смена режима требует перезапуска сторожа (живой процесс
            // со старыми флагами не перестраивается) — маркер в файле рядом с exe
            var args = BuildGuardArgs(_vm);
            var argsFile = Path.Combine(TargetDir, ExeName + ".args");
            var argsChanged = !File.Exists(argsFile) || File.ReadAllText(argsFile) != args;

            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                key?.SetValue(ExeName, string.IsNullOrEmpty(args)
                    ? $"\"{TargetPath}\""
                    : $"\"{TargetPath}\" {args}");

            if (argsChanged || Process.GetProcessesByName(ExeName).Length == 0)
            {
                KillProcess(ExeName);
                Process.Start(new ProcessStartInfo(TargetPath) { UseShellExecute = true, Arguments = args });
                File.WriteAllText(argsFile, args);
            }

            Logger.Log("EnLayout",
                $"guard enabled ({(changed ? $"deployed {bytes.Length} b" : "up to date")}, args '{args}')", "info");
        }

        private void Disable()
        {
            KillProcess(ExeName);
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                key?.DeleteValue(ExeName, false);
            if (File.Exists(TargetPath)) File.Delete(TargetPath);
            var argsFile = Path.Combine(TargetDir, ExeName + ".args");
            if (File.Exists(argsFile)) File.Delete(argsFile);
            Logger.Log("EnLayout", "guard disabled", "info");
        }

        /// <summary>Standalone-инсталляции сторожа (HoudiniEnLayout и DccEnLayout из
        /// переносимого пакета): собственные HKCU Run-значения и папки в %LOCALAPPDATA%.
        /// Убить процесс и снять автозапуск, иначе два сторожа дерутся за одну раскладку.
        /// Run-значение у standalone-DccEnLayout то же имя — перетирается при Enable,
        /// здесь остаётся только папка.</summary>
        private static void RemoveLegacy()
        {
            KillProcess(LegacyExeName);
            // standalone-экземпляры DccEnLayout (запущены не из нашего %LOCALAPPDATA%\FLOMASTER)
            foreach (var p in Process.GetProcessesByName(ExeName))
                try { if (!string.Equals(p.MainModule?.FileName, TargetPath, StringComparison.OrdinalIgnoreCase)) p.Kill(); }
                catch { /* MainModule недоступен — не трогаем */ }
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                key?.DeleteValue(LegacyExeName, false);
                // значение DccEnLayout, указывающее вне нашей папки, — standalone: убрать
                // (Enable ниже перезапишет его каноническим путём)
                var v = key?.GetValue(ExeName) as string;
                if (v != null && !v.Contains(TargetDir, StringComparison.OrdinalIgnoreCase))
                    key?.DeleteValue(ExeName, false);
            }
            TryDeleteDirectory(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyExeName));
            TryDeleteDirectory(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ExeName));
        }

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch { /* залочено логом/процессом — не критично, автозапуска уже нет */ }
        }

        private static void KillProcess(string name)
        {
            var list = Process.GetProcessesByName(name);
            foreach (var p in list)
                try { p.Kill(); } catch { /* уже умер */ }
            // убитый процесс держит файл замком до собственного выхода: дождаться,
            // иначе WriteAllBytes падает «file is being used by another process»
            // (грабля 07.12: деплой сторожа отменялся целиком, exe оставался старый)
            foreach (var p in list)
                try { p.WaitForExit(3000); } catch { /* не ждался — ретрай записи справится */ }
        }

        private static void WriteExeWithRetry(string path, byte[] bytes)
        {
            for (int i = 1; ; i++)
            {
                try { File.WriteAllBytes(path, bytes); return; }
                catch (IOException) when (i < 3) { System.Threading.Thread.Sleep(300); }
            }
        }

        private static byte[]? ReadEmbeddedExe()
        {
            try
            {
                var sri = Application.GetResourceStream(
                    new Uri("pack://application:,,,/Resources/DccEnLayout.exe"));
                if (sri == null) return null;
                using (sri.Stream)
                using (var ms = new MemoryStream())
                {
                    sri.Stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _vm.PropertyChanged -= OnVmPropertyChanged;
        }
    }
}

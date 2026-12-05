using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    /// <summary>Запущенный инстанс DCC для HTML-дашборда (контракт: running[{pid,name}]).</summary>
    public sealed class RunningInstance
    {
        public int Pid { get; init; }
        public string Name { get; init; } = "";
        public string Exe { get; init; } = "";
    }

    /// <summary>
    /// Трекинг запущенных DCC: параллель OverlayWindow.RefreshRunningTiles/MatchPreset
    /// (классика не тронута). Событие Changed — только при смене состава, чтобы не спамить
    /// дашборд постами; тик как в классике — каждые 5 секунд.
    /// </summary>
    public class ProcessTracker : IDisposable
    {
        private readonly Func<IEnumerable<Preset>> _presets;
        private readonly DispatcherTimer _timer;
        private readonly List<Process> _tracked = new();
        private List<RunningInstance> _snapshot = new();
        private string _signature = "";

        public event Action? Changed;

        public ProcessTracker(Func<IEnumerable<Preset>> presets, int intervalSeconds = 5)
        {
            _presets = presets;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(intervalSeconds) };
            _timer.Tick += (_, _) => Refresh();
        }

        public void Start() { _timer.Start(); Refresh(); }
        public void Stop() => _timer.Stop();

        /// <summary>Последний снимок без пересканирования: getState зовёт часто, а GetProcesses — дорого.
        /// Свежесть держит тик таймера; перед запуском/закрытием зовём Refresh явно.</summary>
        public IReadOnlyList<RunningInstance> Snapshot() => _snapshot;

        public void Refresh()
        {
            DisposeTracked();
            var found = new List<RunningInstance>();
            foreach (var proc in Process.GetProcesses())
            {
                var preset = MatchPreset(proc);
                if (preset == null) { proc.Dispose(); continue; }
                _tracked.Add(proc);
                found.Add(new RunningInstance { Pid = proc.Id, Name = preset.Name, Exe = preset.Exe ?? "" });
            }

            _snapshot = found;
            var sig = string.Join(";", found.Select(x => x.Pid + ":" + x.Name));
            if (sig != _signature)
            {
                _signature = sig;
                Changed?.Invoke();
            }
        }

        /// <summary>Процесс соответствует пресету, если путь exe совпадает с путём из пресета (канон классики).</summary>
        private Preset? MatchPreset(Process proc)
        {
            string? path = null;
            try { path = proc.MainModule?.FileName; } catch { return null; }
            if (string.IsNullOrEmpty(path)) return null;

            foreach (var p in _presets())
            {
                if (string.IsNullOrWhiteSpace(p.Exe)) continue;
                string normalized;
                try { normalized = Path.GetFullPath(p.Exe); } catch { normalized = p.Exe; }
                if (string.Equals(normalized, path, StringComparison.OrdinalIgnoreCase)) return p;
            }
            return null;
        }

        /// <summary>Фокус на главное окно процесса: Refresh + fallback по top-level окнам (канон классики).</summary>
        public bool Focus(int pid)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                proc.Refresh();
                var hwnd = proc.MainWindowHandle;
                if (hwnd == IntPtr.Zero) hwnd = FindProcessWindow(pid);
                if (hwnd == IntPtr.Zero) return false;
                if (IsIconic(hwnd)) ShowWindow(hwnd, SwRestore);
                SetForegroundWindow(hwnd);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Мягкое закрытие (CloseMainWindow): приложение получает шанс сохраниться — как в классике.</summary>
        public bool Close(int pid)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                return proc.CloseMainWindow();
            }
            catch { return false; }
        }

        private static IntPtr FindProcessWindow(int pid)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var windowPid);
                if (windowPid == pid && IsWindowVisible(hwnd))
                {
                    found = hwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private void DisposeTracked()
        {
            foreach (var p in _tracked) { try { p.Dispose(); } catch { } }
            _tracked.Clear();
        }

        public void Dispose()
        {
            _timer.Stop();
            DisposeTracked();
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        private const int SwRestore = 9;
    }
}

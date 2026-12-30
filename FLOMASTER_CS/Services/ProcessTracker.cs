using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    // В снимке нет живых дескрипторов. Время запуска отличает повторно выданный PID.
    public sealed record RunningInstance(int Pid, string Name, string Exe, long Started, string Title);
    public sealed record ProcessSnapshot(RunningInstance[] Instances, bool AnyDcc);

    public sealed class ProcessTracker : IDisposable
    {
        private readonly Func<IEnumerable<Preset>> _presets;
        private readonly Func<(string Name, string Exe)[], bool, ProcessSnapshot> _scan;
        private readonly DispatcherTimer _timer = new();
        private RunningInstance[] _snapshot = Array.Empty<RunningInstance>();
        private bool _visible, _power, _disposed, _scanning, _again;
        private int _generation;

        public event Action? Changed;
        public event Action? MembershipChanged;
        public event Action? Polled;
        public bool AnyDcc { get; private set; }
        public bool HasResult { get; private set; }
        public TimeSpan? PollInterval => _timer.IsEnabled ? _timer.Interval : null;
        public IReadOnlyList<RunningInstance> Snapshot() => _snapshot;

        public ProcessTracker(Func<IEnumerable<Preset>> presets,
            Func<(string Name, string Exe)[], bool, ProcessSnapshot>? scan = null)
        {
            _presets = presets;
            _scan = scan ?? Scan;
            _timer.Tick += (_, _) => RequestRefresh();
        }

        public void SetDashboardVisible(bool visible) => Configure(visible, _power);
        public void SetPowerMonitoring(bool enabled) => Configure(_visible, enabled);

        private void Configure(bool visible, bool power)
        {
            if (_disposed || (_visible == visible && _power == power)) return;
            if (_visible && visible && !power) { _power = false; return; }
            _visible = visible;
            _power = power;
            ++_generation;
            _timer.Stop();
            HasResult = false;
            if (!visible && !power) { AnyDcc = false; return; }
            _timer.Interval = TimeSpan.FromSeconds(visible ? 5 : 20);
            _timer.Start();
            RequestRefresh();
        }

        // Таймер и изменения режима приходят с Dispatcher. Коллекции WPF читаем только здесь.
        public void RequestRefresh()
        {
            if (_disposed || !_timer.IsEnabled) return;
            if (_scanning) { _again = true; return; }
            _ = PollAsync();
        }

        private async Task PollAsync()
        {
            _scanning = true;
            var generation = _generation;
            var visible = _visible;
            ProcessSnapshot? result = null;
            try
            {
                var presets = _presets().Select(p => (p.Name, p.Exe)).ToArray();
                result = await Task.Run(() => _scan(presets, visible)).ConfigureAwait(false);
            }
            catch (Exception ex) { Logger.Log("Processes", ex.Message, "warn"); }

            // Хоткей может прийти из Win32 без SynchronizationContext. Публикуем только через Dispatcher.
            if (!_timer.Dispatcher.HasShutdownStarted)
                _ = _timer.Dispatcher.BeginInvoke(new Action(() => Publish(generation, result)));
        }

        private void Publish(int generation, ProcessSnapshot? result)
        {
            try
            {
                if (_disposed || generation != _generation || result == null) return;
                AnyDcc = result.AnyDcc;
                HasResult = true;
                var changed = _visible && !_snapshot.SequenceEqual(result.Instances);
                var membership = changed && !_snapshot.Select(p => (p.Pid, p.Started, p.Name, p.Exe))
                    .SequenceEqual(result.Instances.Select(p => (p.Pid, p.Started, p.Name, p.Exe)));
                if (changed) _snapshot = result.Instances;
                Polled?.Invoke();
                if (changed) Changed?.Invoke();
                if (membership) MembershipChanged?.Invoke();
            }
            catch (Exception ex) { Logger.Log("Processes", ex.Message, "warn"); }
            finally
            {
                _scanning = false;
                if (_again) { _again = false; RequestRefresh(); }
            }
        }

        public static ProcessSnapshot Scan((string Name, string Exe)[] presets, bool details) =>
            Scan(presets, details, pid => FindProcessWindow(pid).Title);

        internal static ProcessSnapshot Scan((string Name, string Exe)[] presets, bool details, Func<int, string?> windowTitle)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new Dictionary<string, (string Name, string Exe)>(StringComparer.OrdinalIgnoreCase);
            foreach (var preset in presets)
            {
                if (string.IsNullOrWhiteSpace(preset.Exe)) continue;
                names.Add(Path.GetFileNameWithoutExtension(preset.Exe));
                if (!details) continue;
                try { paths.TryAdd(Path.GetFullPath(preset.Exe), preset); }
                catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { }
            }
            if (names.Count == 0) return new(Array.Empty<RunningInstance>(), false);

            var found = new List<RunningInstance>();
            bool any = false;
            var processes = Process.GetProcesses();
            try
            {
                foreach (var proc in processes)
                {
                    try
                    {
                        if (!names.Contains(proc.ProcessName)) continue;
                        // PowerBoost, как и раньше, учитывает имя даже при отказе в доступе к модулю.
                        any = true;
                        if (!details) break;
                        var path = proc.MainModule?.FileName;
                        if (path == null || !paths.TryGetValue(path, out var preset)) continue;
                        var started = proc.StartTime.ToUniversalTime().Ticks;
                        var title = windowTitle(proc.Id);
                        if (string.IsNullOrWhiteSpace(title)) continue;
                        found.Add(new(proc.Id, preset.Name, preset.Exe, started, title));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception
                        or NotSupportedException or UnauthorizedAccessException) { /* Процесс завершился или недоступен. */ }
                }
            }
            finally { foreach (var proc in processes) proc.Dispose(); }
            found.Sort((a, b) => a.Pid.CompareTo(b.Pid));
            return new(found.ToArray(), any);
        }

        private Process? Open(RunningInstance? item)
        {
            if (_disposed || item == null || !_snapshot.Any(p => p.Pid == item.Pid && p.Started == item.Started)) return null;
            Process? proc = null;
            try
            {
                proc = Process.GetProcessById(item.Pid);
                if (proc.StartTime.ToUniversalTime().Ticks == item.Started && !proc.HasExited) return proc;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            proc?.Dispose();
            return null;
        }

        public bool Focus(int pid) => Focus(_snapshot.FirstOrDefault(p => p.Pid == pid));
        public bool Close(int pid) => Close(_snapshot.FirstOrDefault(p => p.Pid == pid));

        public bool Focus(RunningInstance? item)
        {
            try
            {
                using var proc = Open(item);
                if (proc == null) return false;
                var hwnd = FindProcessWindow(proc.Id).Handle;
                if (hwnd == IntPtr.Zero) return false;
                if (IsIconic(hwnd)) ShowWindow(hwnd, SwRestore);
                return SetForegroundWindow(hwnd);
            }
            catch { return false; }
        }

        public bool Close(RunningInstance? item)
        {
            try
            {
                using var proc = Open(item);
                return proc != null && RequestClose(proc);
            }
            catch { return false; }
        }

        public async Task<bool> CloseAndWaitAsync(RunningInstance item, CancellationToken token)
        {
            try
            {
                using var proc = Open(item);
                if (proc == null || token.IsCancellationRequested) return false;
                if (!RequestClose(proc)) return false;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await proc.WaitForExitAsync(timeout.Token);
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch (Exception ex) { Logger.Log("Restart", ex.Message, "warn"); return false; }
        }

        public void Dispose()
        {
            _disposed = true;
            _timer.Stop();
            _snapshot = Array.Empty<RunningInstance>();
            Changed = MembershipChanged = Polled = null;
        }

        private static bool RequestClose(Process proc)
        {
            var hwnd = FindProcessWindow(proc.Id).Handle;
            if (hwnd == IntPtr.Zero || !IsWindowEnabled(hwnd)) return false;
            if (IsIconic(hwnd)) ShowWindow(hwnd, SwRestore);
            GetWindowThreadProcessId(hwnd, out var owner);
            return owner == proc.Id && !proc.HasExited && PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }

        // Служебные окна и заставки не представляют рабочий экземпляр DCC.
        internal static bool IsWorkspace(string title, string windowClass, uint style, uint extended)
        {
            const uint toolWindow = 0x80, appWindow = 0x40000, thickFrame = 0x40000;
            return !string.IsNullOrWhiteSpace(title) && (extended & toolWindow) == 0 &&
                ((style & thickFrame) != 0 || (extended & appWindow) != 0) &&
                !windowClass.Contains("Splash", StringComparison.OrdinalIgnoreCase) &&
                windowClass != "PseudoConsoleWindow" && windowClass != "ConsoleWindowClass" &&
                title is not ("Output Window" or "Houdini Console" or "houdini");
        }

        private static (IntPtr Handle, string? Title) FindProcessWindow(int pid)
        {
            IntPtr found = IntPtr.Zero;
            string? title = null;
            long best = -1;
            var buffer = new System.Text.StringBuilder(1024);
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var windowPid);
                if (windowPid != pid || !IsWindowVisible(hwnd) || GetWindow(hwnd, 4) != IntPtr.Zero)
                    return true;
                if (GetWindowText(hwnd, buffer, buffer.Capacity) == 0) return true;
                var text = buffer.ToString();
                if (GetClassName(hwnd, buffer, buffer.Capacity) == 0 ||
                    !IsWorkspace(text, buffer.ToString(), GetWindowLongW(hwnd, -16), GetWindowLongW(hwnd, -20)))
                    return true;
                if (!GetWindowRect(hwnd, out var rect)) return true;
                var area = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
                if (area > best)
                {
                    best = area;
                    found = hwnd;
                    title = text;
                }
                return true;
            }, IntPtr.Zero);
            return (found, title);
        }

        private struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern uint GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder text, int length);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        private const int SwRestore = 9;
    }
}

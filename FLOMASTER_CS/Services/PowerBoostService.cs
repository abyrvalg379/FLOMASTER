using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Services
{
    /// <summary>
    /// PowerBoost: схема питания «Высокая производительность», пока запущен любой DCC-пресет
    /// (ноутбуки не троттлятся на Balanced во время рендера/симуляции). При закрытии последнего
    /// DCC прежняя схема восстанавливается. Состояние «мы меняли схему» хранится в
    /// Config.PowerPrevScheme (машинно-локально, в синк не едет) — переживает краш лаунчера.
    /// Выключается галкой PowerBoostEnabled.
    /// </summary>
    public class PowerBoostService : IDisposable
    {
        private static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

        private readonly MainViewModel _vm;
        private readonly DispatcherTimer _timer;
        private bool _disposed;

        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern uint PowerGetActiveScheme(IntPtr rootPowerKey, out IntPtr schemeGuid);
        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern uint PowerSetActiveScheme(IntPtr rootPowerKey, ref Guid schemeGuid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        public PowerBoostService(MainViewModel vm)
        {
            _vm = vm;
            _vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.PowerBoostEnabled)) Reconcile();
            };
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _timer.Tick += (_, _) => Reconcile();
            _timer.Start();
            Reconcile();
        }

        /// <summary>Таблица переходов (чистая — юнит-тестируемая): что делать при (enabled, anyDcc, boosted).</summary>
        public static string NextAction(bool enabled, bool anyDcc, bool boosted) =>
            !enabled ? (boosted ? "restore" : "none")
            : anyDcc ? (boosted ? "none" : "boost")
            : (boosted ? "restore" : "none");

        private void Reconcile()
        {
            try
            {
                var boosted = !string.IsNullOrEmpty(_vm.PowerPrevScheme);
                var action = NextAction(_vm.PowerBoostEnabled, AnyDccRunning(), boosted);
                switch (action)
                {
                    case "boost": Boost(); break;
                    case "restore": Restore(); break;
                }
            }
            catch (Exception ex)
            {
                Logger.Log("PowerBoost", $"reconcile failed: {ex.Message}", "warn");
            }
        }

        private bool AnyDccRunning()
        {
            var names = new HashSet<string>(
                _vm.Presets.Select(p => System.IO.Path.GetFileNameWithoutExtension(p.Exe ?? "")
                    .ToLowerInvariant()).Where(n => n.Length > 0));
            if (names.Count == 0) return false;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (names.Contains(p.ProcessName.ToLowerInvariant())) { p.Dispose(); return true; }
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            return false;
        }

        private void Boost()
        {
            // восстановление после краша: PowerPrevScheme уже заполнен — схема уже «наша»,
            // прежнюю не перезаписываем (иначе сохраним HighPerf как «прежнюю» и не восстановим никогда)
            if (string.IsNullOrEmpty(_vm.PowerPrevScheme))
            {
                var current = GetActiveScheme();
                if (current == null) return;
                if (current.Value == HighPerformance) { _vm.PowerPrevScheme = current.Value.ToString(); return; }
                _vm.PowerPrevScheme = current.Value.ToString();
            }
            SetActiveScheme(HighPerformance);
            Logger.Log("PowerBoost", "power plan -> High Performance (DCC running)", "info");
        }

        private void Restore()
        {
            if (Guid.TryParse(_vm.PowerPrevScheme, out var prev) && prev != HighPerformance)
            {
                SetActiveScheme(prev);
                Logger.Log("PowerBoost", $"power plan restored -> {prev}", "info");
            }
            _vm.PowerPrevScheme = "";
        }

        private static Guid? GetActiveScheme()
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero) return null;
            try { return Marshal.PtrToStructure<Guid>(ptr); }
            finally { LocalFree(ptr); }
        }

        private static void SetActiveScheme(Guid scheme)
        {
            var g = scheme;
            var err = PowerSetActiveScheme(IntPtr.Zero, ref g);
            if (err != 0) Logger.Log("PowerBoost", $"PowerSetActiveScheme failed: {err}", "warn");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _timer.Stop();
        }
    }
}

using System;
using System.Runtime.InteropServices;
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
        private readonly ProcessTracker? _tracker;
        private bool _disposed;

        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern uint PowerGetActiveScheme(IntPtr rootPowerKey, out IntPtr schemeGuid);
        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern uint PowerSetActiveScheme(IntPtr rootPowerKey, ref Guid schemeGuid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private readonly Func<Guid?> _read;
        private readonly Func<Guid, bool> _set;
        private readonly Func<bool> _running;

        public PowerBoostService(MainViewModel vm, ProcessTracker tracker, Func<Guid?>? read = null,
            Func<Guid, bool>? set = null) : this(vm, read ?? GetActiveScheme, set ?? SetActiveScheme,
                () => tracker.AnyDcc, tracker) { }

        public PowerBoostService(MainViewModel vm, Func<Guid?> read, Func<Guid, bool> set,
            Func<bool> running, ProcessTracker? tracker = null)
        {
            _vm = vm;
            _read = read;
            _set = set;
            _running = running;
            _tracker = tracker;
            _vm.PropertyChanged += OnSettingsChanged;
            if (_tracker != null) _tracker.Polled += Reconcile;
            Configure();
        }

        private void Configure()
        {
            _tracker?.SetPowerMonitoring(_vm.PowerBoostEnabled);
            Reconcile();
        }

        /// <summary>Таблица переходов (чистая — юнит-тестируемая): что делать при (enabled, anyDcc, boosted).</summary>
        public static string NextAction(bool enabled, bool anyDcc, bool boosted) =>
            !enabled ? (boosted ? "restore" : "none")
            : anyDcc ? (boosted ? "none" : "boost")
            : (boosted ? "restore" : "none");

        private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.PowerBoostEnabled)) Configure();
        }

        private void Reconcile()
        {
            try
            {
                var boosted = !string.IsNullOrEmpty(_vm.PowerPrevScheme);
                var enabled = !_disposed && _vm.PowerBoostEnabled;
                if (enabled && _tracker is { HasResult: false }) return;
                var action = NextAction(enabled, enabled && _running(), boosted);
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

        private void Boost()
        {
            var current = _read();
            if (current == null || current == HighPerformance) return;
            // Записываем исходную схему до переключения на случай аварийного выхода.
            _vm.PowerPrevScheme = current.Value.ToString();
            if (!_set(HighPerformance))
            {
                _vm.PowerPrevScheme = "";
                _vm.StatusText = "Power boost: Windows could not activate High Performance";
                return;
            }
            Logger.Log("PowerBoost", "power plan -> High Performance (DCC running)", "info");
        }

        private void Restore()
        {
            if (Guid.TryParse(_vm.PowerPrevScheme, out var prev) && prev != HighPerformance)
            {
                var current = _read();
                if (current == null) return;
                // Ручное изменение схемы пользователем имеет приоритет.
                if (current == HighPerformance)
                {
                    if (!_set(prev))
                    {
                        _vm.StatusText = "Power boost: restore failed, will retry";
                        return;
                    }
                    Logger.Log("PowerBoost", $"power plan restored -> {prev}", "info");
                }
            }
            _vm.PowerPrevScheme = "";
        }

        private static Guid? GetActiveScheme()
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero) return null;
            try { return Marshal.PtrToStructure<Guid>(ptr); }
            finally { LocalFree(ptr); }
        }

        private static bool SetActiveScheme(Guid scheme)
        {
            var g = scheme;
            var err = PowerSetActiveScheme(IntPtr.Zero, ref g);
            if (err != 0) Logger.Log("PowerBoost", $"PowerSetActiveScheme failed: {err}", "warn");
            return err == 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_tracker != null)
            {
                _tracker.Polled -= Reconcile;
                _tracker.SetPowerMonitoring(false);
            }
            _vm.PropertyChanged -= OnSettingsChanged;
            Reconcile();
        }
    }
}

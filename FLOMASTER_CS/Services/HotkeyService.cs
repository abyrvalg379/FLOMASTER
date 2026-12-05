using System;
using System.Windows.Interop;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Services
{
    /// <summary>
    /// Глобальный хоткей (сочетание настраивается, дефолт Ctrl+Alt+F) на уровне приложения:
    /// message-only окно вместо hwnd главного окна — работает и когда главное окно не создано
    /// (старт с дашборда). HotkeyOpensDashboard — тоггл дашборда, иначе тоггл маленького окна.
    /// </summary>
    public class HotkeyService : IDisposable
    {
        private const int HOTKEY_ID = 0xF10;
        private const int WM_HOTKEY = 0x0312;
        private static readonly IntPtr HwndMessage = new IntPtr(-3);

        private readonly MainViewModel _vm;
        private readonly Action _toggleDashboard;
        private readonly Action _toggleWindow;
        private HwndSource? _source;
        private bool _registered;

        public HotkeyService(MainViewModel vm, Action toggleDashboard, Action toggleWindow)
        {
            _vm = vm;
            _toggleDashboard = toggleDashboard;
            _toggleWindow = toggleWindow;

            var parameters = new HwndSourceParameters("FLOMASTER.hotkey")
            {
                PositionX = 0,
                PositionY = 0,
                Width = 0,
                Height = 0,
                WindowStyle = 0,
                ParentWindow = HwndMessage,
                HwndSourceHook = Hook
            };
            _source = new HwndSource(parameters);

            Apply();
            _vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(MainViewModel.HotkeyEnabled) or nameof(MainViewModel.Hotkey))
                    Apply();
            };
        }

        private void Apply()
        {
            if (_source == null) return;
            if (_registered)
            {
                UnregisterHotKey(_source.Handle, HOTKEY_ID);
                _registered = false;
            }
            if (!_vm.HotkeyEnabled) return;

            var raw = _vm.Hotkey ?? "";
            var spec = HotkeyParser.Parse(raw) ?? HotkeyParser.DefaultSpec;
            if (spec.Display != raw.Trim())
                Logger.Log("Hotkey", $"Unparseable hotkey '{raw}', falling back to {HotkeyParser.Default}", "warn");
            // MOD_NOREPEAT: автоповтор клавиатуры не дёргает тоггл
            _registered = RegisterHotKey(_source.Handle, HOTKEY_ID, spec.Modifiers | HotkeyParser.ModNoRepeat, spec.Vk);
            Logger.Log("Hotkey",
                _registered ? $"Registered {spec.Display}" : $"RegisterHotKey failed for {spec.Display} (combination busy?)",
                _registered ? "info" : "warn");
        }

        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                // legacy: тоггл дашборда/маленького окна по рульке; новый мир — всегда
                // OverlayWindow в текущей форме (компакт или широкий — каким оно есть)
                if (_vm.HotkeyOpensDashboard || !_vm.ClassicWidgetEnabled) _toggleDashboard();
                else _toggleWindow();
                handled = true;
            }
            return IntPtr.Zero;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public void Dispose()
        {
            if (_registered && _source != null) UnregisterHotKey(_source.Handle, HOTKEY_ID);
            _registered = false;
            _source?.Dispose();
            _source = null;
        }
    }
}

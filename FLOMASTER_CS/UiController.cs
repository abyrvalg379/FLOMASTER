using System;
using System.Linq;
using System.Windows;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using WinForms = System.Windows.Forms;

namespace FLOMASTER
{
    /// <summary>
    /// Единственный владелец окон приложения: маленькое окно и дашборд создаются/показываются
    /// здесь — стартовый UI (StartupDashboard), Show из трея, тогглы хоткея.
    /// </summary>
    public class UiController
    {
        private readonly MainViewModel _vm;
        private MainWindow? _window;
        // текущий дашборд: OverlayWindow (classic) либо DashboardWindow (HTML, beta) — по Config
        private Window? _overlay;
        // последняя форма OverlayWindow (компакт/дашборд) — трей/хоткей открывают «в последнем виде»
        private bool _overlayCompact;

        public UiController(MainViewModel vm)
        {
            _vm = vm;
            _overlayCompact = !_vm.StartupDashboard; // старт по рульке: компакт по умолчанию
            _vm.PropertyChanged += (_, e) =>
            {
                if (_overlay == null) return;
                if (e.PropertyName == nameof(MainViewModel.OverlayTopmost))
                {
                    // компакт живёт по «Always on top» (TopMostEnabled), не по «Dashboard on top»
                    if (_overlay is OverlayWindow { CompactMode: true }) return;
                    _overlay.Topmost = _vm.OverlayTopmost;
                }
                else if (e.PropertyName == nameof(MainViewModel.TopMostEnabled))
                {
                    if (_overlay is OverlayWindow { CompactMode: true }) _overlay.Topmost = _vm.TopMostEnabled;
                }
            };
        }

        /// <summary>Первое окно при старте: Start minimized — сразу в трей; legacy — маленькое окно/дашборд
        /// по-старому; новый мир — компакт-дашборд («Start with dashboard» = сразу Wide).</summary>
        public void ShowStartupUi()
        {
            if (_vm.StartMinimized) return; // окна по хоткею/клику по трею
            if (_vm.ClassicWidgetEnabled)
            {
                if (_vm.StartupDashboard) ShowOverlay();
                else ShowWindow();
                return;
            }
            ShowOverlay(); // форма берётся из _overlayCompact (выше выведен из StartupDashboard)
        }

        /// <summary>Show из трея: окно в последнем виде (компакт/дашборд); legacy — по-старому.</summary>
        public void ShowUi()
        {
            if (_vm.ClassicWidgetEnabled)
            {
                if (_vm.StartupDashboard) { ShowOverlay(); return; }
                ShowWindow();
                return;
            }
            ShowOverlay();
        }

        // ---- Дашборд ----

        /// <summary>
        /// Свап: legacy — дашборд ↔ маленькое окно (старый мир, MainWindow заморожен);
        /// новый мир — тоггл компакт ↔ дашборд в одном OverlayWindow (форма переживает закрытие).
        /// </summary>
        public void SwitchLauncher()
        {
            if (_vm.ClassicWidgetEnabled)
            {
                bool toDashboard = !(_overlay is { IsVisible: true });
                if (toDashboard)
                {
                    ShowOverlay();
                    if (_window is { IsVisible: true }) _window.Hide();
                }
                else
                {
                    ShowWindow();
                    _overlay?.Close();
                }
                _vm.HotkeyOpensDashboard = toDashboard;
                Logger.Log("Ui", $"Switched to {(toDashboard ? "dashboard" : "widget")}", "info");
                return;
            }

            if (_overlay is OverlayWindow ow)
            {
                ow.ToggleCompact();
                return;
            }
            // окно закрыто — открыть сразу в целевой форме (тумблер инверсит последнюю)
            _overlayCompact = !_overlayCompact;
            ShowOverlay();
            Logger.Log("Ui", $"Opened {(_overlayCompact ? "compact" : "dashboard")} form", "info");
        }

        /// <summary>Оверлей сменил форму ⇱/⇩ — запомнить для трея/хоткея и синхронить рульку.</summary>
        public void OnOverlayFormChanged(bool compact)
        {
            _overlayCompact = compact;
            // флаг исторически значит «текущий экран — дашборд»: держим синхронным с формой
            _vm.HotkeyOpensDashboard = !compact;
            Logger.Log("Ui", $"Form → {(compact ? "compact" : "dashboard")}", "info");
        }

        /// <summary>Открыт и активен — закрыть; свёрнут — поднять; иначе — открыть/активировать.</summary>
        public void ToggleDashboard()
        {
            if (_overlay != null)
            {
                if (_overlay.WindowState == WindowState.Minimized)
                {
                    _overlay.WindowState = WindowState.Normal;
                    _overlay.Activate();
                    return;
                }
                if (_overlay.IsActive)
                {
                    _overlay.Close();
                    return;
                }
                _overlay.Activate();
                return;
            }
            ShowOverlay();
            Logger.Log("Hotkey", "Overlay opened", "info");
        }

        private void ShowOverlay()
        {
            if (_overlay != null)
            {
                _overlay.Activate();
                return;
            }

            // приоритет монитора: конфиг (переживает рестарт) -> монитор маленького окна, если есть -> primary
            WinForms.Screen? preferred = null;
            var saved = _vm.OverlayScreenDeviceName;
            if (!string.IsNullOrEmpty(saved))
                preferred = WinForms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == saved);

            if (_vm.DashboardHtmlEnabled)
            {
                var dash = new Dashboard.DashboardWindow(_vm, new ProcessTracker(() => _vm.Presets), preferred, this);
                dash.Topmost = _vm.OverlayTopmost;
                dash.Closing += (_, _) =>
                {
                    try
                    {
                        _vm.OverlayScreenDeviceName = WinForms.Screen.FromHandle(
                            new System.Windows.Interop.WindowInteropHelper(dash).Handle).DeviceName;
                    }
                    catch { }
                };
                dash.Closed += (_, _) => _overlay = null;
                _overlay = dash;
                dash.Show();
                dash.Activate();
            }
            else
            {
                // форма: новый мир — компакт/дашборд по памяти; legacy — всегда дашборд (старый мир)
                bool startCompact = !_vm.ClassicWidgetEnabled && _overlayCompact;
                var overlay = new OverlayWindow(_vm, _window, preferred, this, startCompact);
                overlay.Topmost = startCompact ? _vm.TopMostEnabled : _vm.OverlayTopmost;
                overlay.Closing += (_, _) =>
                {
                    try
                    {
                        _vm.OverlayScreenDeviceName = WinForms.Screen.FromHandle(
                            new System.Windows.Interop.WindowInteropHelper(overlay).Handle).DeviceName;
                    }
                    catch { }
                };
                overlay.Closed += (_, _) => _overlay = null;
                _overlay = overlay;
                overlay.Show();
                overlay.Activate();
            }
            CheckSync();
        }

        /// <summary>Открытие дашборда — повод перечитать папку синка (молча, если не задана).</summary>
        private async void CheckSync()
        {
            // async void уместен: верхнеуровневый вызов по событию; исключение не должно ронять UI-поток
            try { await _vm.CheckSyncAsync(); }
            catch (Exception ex) { Logger.Log("Sync", $"Check failed: {ex.Message}", "warn"); }
        }

        // ---- Маленькое окно ----

        /// <summary>Видно и активно — спрятать; иначе — показать и поднять.</summary>
        public void ToggleWindow()
        {
            var w = EnsureWindow();
            if (w.IsVisible && w.IsActive)
            {
                w.Hide();
                return;
            }
            ShowWindow();
        }

        public void ShowWindow()
        {
            var w = EnsureWindow();
            w.Show();
            w.WindowState = WindowState.Normal;
            w.Activate();
            // всплытие поверх DCC: Win32-topmost на миг, WPF-биндинг Topmost не трогаем
            var handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            SetWindowPos(handle, HwndTopmost, 0, 0, 0, 0, SwpNomove | SwpNosize | SwpShowwindow);
            SetWindowPos(handle, HwndNotTopmost, 0, 0, 0, 0, SwpNomove | SwpNosize);
        }

        private MainWindow EnsureWindow()
        {
            if (_window != null) return _window;
            _window = new MainWindow(_vm, this);
            _window.Closed += (_, _) => _window = null;
            return _window;
        }

        // ---- Win32: разовое всплытие маленького окна ----
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        private static readonly IntPtr HwndTopmost = new IntPtr(-1);
        private static readonly IntPtr HwndNotTopmost = new IntPtr(-2);
        private const uint SwpNomove = 0x2, SwpNosize = 0x1, SwpShowwindow = 0x40;
    }
}

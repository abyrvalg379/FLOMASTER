using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;

namespace FLOMASTER
{
    public partial class OverlayWindow
    {
        // ---- Призрак движения (слоёная панель) ----
        // Прозрачность ОСНОВНОМУ окну не повесить: WS_EX_LAYERED ПОСЛЕ создания к окну WPF
        // не приклеивается (проба 07.12: стиль не ставится, SetLayeredWindowAttributes → err 87),
        // AllowsTransparency даёт UpdateLayeredWindow → SetWindowRgn игнорируется → вернётся
        // дрожь краёв. Призрак — классическое слоёное окно (WS_EX_LAYERED СРАЗУ при создании):
        // альфа и регион на нём работают штатно, клик-сквозь через WS_EX_TRANSPARENT.
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern ushort RegisterClassExW(ref WndClassEx cls);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr CreateWindowExW(uint exStyle, string cls, string title, uint style,
            int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(uint color);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // DWMWA_WINDOW_CORNER_PREFERENCE (33): 1=DONOTROUND, 2=ROUND. На Win10 атрибут не
        // поддерживается — вызов тихо игнорируется, углы остаются прямыми (фолбэк).
        private void SetWindowCorner(int pref)
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            try { DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int)); } catch { }
        }

        /// <summary>Скругление углов только у компакта в покое: дашборд (рабочая область),
        /// ручной ресайз и полёт формы — DONOTROUND, чтобы DWM-кроп не «дышал» на кадрах.</summary>
        private void RefreshWindowCorners()
        {
            bool round = _compact && WindowState == WindowState.Normal
                && !_inFormSwitch && !_stretchActive && !_edgeDrag;
            SetWindowCorner(round ? 2 : 1);
        }

        /// <summary>Дефолт компакта: полоса у правого края рабочей области (ширина — параметр,
        /// дефолт 420). Через него же налету едут Compact margins.</summary>
        private void ApplyCompactBounds(double? width = null)
        {
            double w = width ?? 420;
            if (double.IsNaN(w) || w <= 0) w = 420;
            SetBoundsRaw(UiHelper.ComputeCompactBounds(
                WorkingAreaDip(), _vm.CompactMarginVertical, _vm.CompactMarginRight, w));
        }

        /// <summary>Целевой rect компакта: СОХРАНЁННЫЙ (expand сохранил — collapse восстанавливает),
        /// если он валиден на текущих мониторах; иначе дефолт у края. Из текущего состояния окна
        /// ничего не выводится.</summary>
        private Rect CompactTargetRect()
        {
            Rect? saved = null;
            if (_vm.HasCompactBounds)
            {
                var (l, t, w, h) = _vm.CompactBounds;
                saved = new Rect(l, t, w, h);
            }
            return UiHelper.ResolveCompactBounds(
                saved, AllWorkAreasDip(), WorkingAreaDip(),
                _vm.CompactMarginVertical, _vm.CompactMarginRight);
        }

        /// <summary>Компакт на место: целевой rect одним атомарным вызовом.</summary>
        private void RestoreCompactBounds() => SetBoundsRaw(CompactTargetRect());

        /// <summary>Сейв bounds компакта в конфиг — только compact-форма и Normal-состояние
        /// (max-rect не канон; там берём RestoreBounds). Rect валидируется: мусор не пишем —
        /// пишем дефолтную полосу (страховка от старта за экраном).</summary>
        private void TrySaveCompactBounds()
        {
            if (!_compact || _boundsLock) return;
            Rect r = WindowState == WindowState.Normal
                ? new Rect(Left, Top, Width, Height)
                : new Rect(RestoreBounds.X, RestoreBounds.Y, RestoreBounds.Width, RestoreBounds.Height);
            if (double.IsNaN(r.Width) || r.Width <= 0 || double.IsNaN(r.Height) || r.Height <= 0) return;
            if (!UiHelper.IsCompactBoundsValid(r, AllWorkAreasDip()))
                r = UiHelper.ComputeCompactBounds(WorkingAreaDip(), _vm.CompactMarginVertical, _vm.CompactMarginRight);
            _vm.SaveCompactBounds(r.X, r.Y, r.Width, r.Height);
        }

        /// <summary>Сейв с дебаунсом: таск/ресайз не пишут конфиг на каждый пиксель.</summary>
        private void ScheduleCompactSave()
        {
            if (!_compact || _boundsLock || _inFormSwitch) return; // итог анимации сохранит FinishFormSwitch
            _compactSaveDebounce.Stop();
            _compactSaveDebounce.Start();
        }

        /// <summary>Смена формы ⇱/⇩ одним тогглом: запомнить место компакта, переключить геометрию.
        /// Из Maximized/full-bleed тоггл ВСЕГДА схлопывает в компакт (по спеке: ⇩ — один клик),
        /// а не «половинит» переходом через Normal.</summary>
        public void ToggleCompact()
        {
            if (WindowState != WindowState.Normal) { CollapseFromMaximized(); return; }
            SetCompact(!_compact);
        }

        /// <summary>Схлопывание из Maximized в компакт атомарно: флаг + Normal + сохранённые
        /// compact bounds (SetBoundsRaw под локом — mid-state не виден). WPF-restore после
        /// un-maximize не должен перебить геометрию — страховка повтором на Loaded.</summary>
        private void CollapseFromMaximized()
        {
            if (_compact) TrySaveCompactBounds(); // compact до maximize: в конфиг уходит RestoreBounds
            _compact = true;
            WindowState = WindowState.Normal;
            Topmost = _vm.TopMostEnabled;
            AnimatedWrapPanel.PauseAnimations = true; // первый arrange — мгновенно, без «доезжания»
            ApplyFormBounds(); // → RestoreCompactBounds → SetBoundsRaw: сохранённый rect
            var seq = ++_formSwitchSeq;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (seq != _formSwitchSeq) return; // новый переход гейты снимет сам
                if (_compact && WindowState == WindowState.Normal) ApplyFormBounds();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (seq != _formSwitchSeq) return;
                AnimatedWrapPanel.PauseAnimations = false;
            }), System.Windows.Threading.DispatcherPriority.Background);
            Raise(nameof(CompactMode));
            Raise(nameof(FormSwitchIcon));
            Raise(nameof(FormSwitchTooltip));
            _ui?.OnOverlayFormChanged(true);
            RefreshWindowCorners();
        }

        private void SetCompact(bool compact)
        {
            if (_compact == compact) return;
            if (_stretchActive) CompleteFormAnimNow(); // предыдущий переход достраиваем мгновенно
            if (_compact) TrySaveCompactBounds(); // expand: СНАЧАЛА сохранить текущие компактные bounds
            _compact = compact;
            WindowState = WindowState.Normal; // форма живёт в Normal; maximize — системная, не форма
            ++_formSwitchSeq;
            Raise(nameof(CompactMode));
            Raise(nameof(FormSwitchIcon));
            Raise(nameof(FormSwitchTooltip));
            _ui?.OnOverlayFormChanged(_compact);

            // expand: запомнить свёртку секций аккордеона (вернём на схлопывании); сам layout
            // не трогаем до фаз, где контент уже невидим — иначе компакт мигнёт пересборкой
            if (!_compact) _accSnapshot = (_accProjects, _accProfiles, _accRecent, _accRoles);

            // «Пружины» (snap к монитору, StateChanged) гаснут на весь переход: их перезаписи
            // bounds прилипали к краю экрана ВТОРЫМ положением («окошко, прилипшее к экрану»).
            _inFormSwitch = true;
            AnimatedWrapPanel.PauseAnimations = true;
            if (_vm.AnimationEnabled && IsLoaded)
            {
                StartFormAnimation(_compact ? CompactTargetRect() : WorkingAreaDip());
            }
            else
            {
                // мгновенный путь: контент готов ДО смены геометрии (режим фиксирован),
                // геометрия прыгает одним атомарным кадром — после прыжка мутаций дерева нет
                if (_compact) RestoreAccordionSnapshot();
                _layoutModeOverride = _compact ? "narrow" : "wide";
                ApplyDashboardLayout(); // структура контента — ДО смены геометрии
                ApplyFormBounds();
                _layoutModeOverride = null;
                FinishFormSwitch();
            }
        }

        /// <summary>Вернуть свёртку секций аккордеона, запомненную перед раскрытием (в narrow).</summary>
        private void RestoreAccordionSnapshot()
        {
            if (_accSnapshot is { } snap)
            {
                (_accProjects, _accProfiles, _accRecent, _accRoles) = snap;
                _accSnapshot = null;
            }
        }

        /// <summary>Финал перехода формы: topmost по форме, один точный layout-проход под финальную
        /// геометрию; гейт пружин держится до Background — асинхронные LocationChanged/StateChanged
        /// прыжка не должны переписывать bounds.</summary>
        private void FinishFormSwitch()
        {
            _layoutModeOverride = null;
            // слоты мгновенно до первого arrange новой формы; снятие — ниже Render (Background):
            // иначе плитки «доезжают» 220мс из слотов старой формы (рывок при ⇱/⇩)
            var seq = _formSwitchSeq;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (seq != _formSwitchSeq) return; // уже идёт следующий переход — гейты снимет он
                AnimatedWrapPanel.PauseAnimations = false;
                _inFormSwitch = false;
                RefreshWindowCorners(); // компакт в покое — скруглён, дашборд — прямые
                if (_compact) ScheduleCompactSave(); // сейв — после снятия гейта (иначе не пройдёт)
            }), System.Windows.Threading.DispatcherPriority.Background);
            // topmost по форме: компакт наследует «Always on top», дашборд — «Dashboard on top»
            Topmost = _compact ? _vm.TopMostEnabled : _vm.OverlayTopmost;
            ComputeUpdatePanelLayout();
            ApplyDashboardLayout();
        }

        // ---- Переход формы ⇱/⇩ v4: живой контент + анимированный регион ----

        private static bool BadRect(Rect r) => r.Width < 2 || r.Height < 2
            || double.IsNaN(r.X) || double.IsNaN(r.Y)
            || double.IsNaN(r.Width) || double.IsNaN(r.Height)
            || double.IsInfinity(r.Width) || double.IsInfinity(r.Height);

        private static bool RectContains(Rect outer, Rect inner)
        {
            const double tol = 0.75;
            return inner.X >= outer.X - tol && inner.Y >= outer.Y - tol
                && inner.Right <= outer.Right + tol && inner.Bottom <= outer.Bottom + tol;
        }

        /// <summary>Старт перехода формы к целевому rect dst. Геометрия обязана быть вложенной
        /// (expand: компакт внутри work area; collapse: компакт внутри текущего окна), иначе —
        /// мгновенный прыжок без анимации.</summary>
        private void StartFormAnimation(Rect dst)
        {
            var src = new Rect(Left, Top, Width, Height);
            bool expanding = !_compact;
            bool compatible = !BadRect(src) && !BadRect(dst)
                && RectContains(expanding ? dst : src, expanding ? src : dst);
            if (!compatible)
            {
                _layoutModeOverride = _compact ? "narrow" : "wide";
                SetBoundsRaw(dst);
                UpdateLayout();
                FinishFormSwitch();
                SetContentOpacity(1);
                RefreshWindowCorners();
                return;
            }
            _stretchSrc = src;
            _stretchDst = dst;
            _stretchHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var ps = System.Windows.PresentationSource.FromVisual(this);
            _stretchK = ps?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            _stretchActive = true;
            SetContentOpacity(1);
            EnterFormPhase(expanding ? FormSwitchPhase.ExpandFadeOut : FormSwitchPhase.CollapseShrink,
                expanding ? ExpandFadeOutMs : CollapseShrinkMs);
            CompositionTarget.Rendering -= OnFormFrame;
            CompositionTarget.Rendering += OnFormFrame;
        }

        private void EnterFormPhase(FormSwitchPhase phase, double ms)
        {
            _formPhase = phase;
            _formPhaseMs = Math.Max(1, ms);
            _formPhaseStartTicks = Stopwatch.GetTimestamp();
        }

        private double FormPhaseProgress()
        {
            double ms = (Stopwatch.GetTimestamp() - _formPhaseStartTicks) * 1000.0 / Stopwatch.Frequency;
            return Math.Clamp(ms / _formPhaseMs, 0, 1);
        }

        /// <summary>Фаза expand после гашения компакта: окно = рабочая область, широкая раскладка
        /// построена скрыто одним проходом; регион стоит на бывшем компакте и сейчас поедет
        /// к полному окну. Контент с этого момента НЕ перекладывается.</summary>
        private void PrepExpandReveal()
        {
            SetContentOpacity(0);
            SetWindowCorner(1); // дальше окно = рабочая область: прямые углы (DONOTROUND)
            _layoutModeOverride = "wide";
            SetBoundsRaw(_stretchDst); // окно = рабочая область; контент невидим — прыжка не видно
            UpdateLayout();
            _formLayingOut = true;
            try
            {
                ApplyDashboardLayout(); // финальная wide-раскладка — один раз и неподвижно
                UpdateLayout();
            }
            finally { _formLayingOut = false; }
            ApplyRegionTo(_stretchHandle, _stretchSrc, _stretchDst, _stretchK);
            EnterFormPhase(FormSwitchPhase.ExpandReveal, ExpandRevealMs);
        }

        /// <summary>Конец сжатия: окно прыгает на компакт (видимая область та же — шва нет),
        /// строится узкая раскладка, затем короткое проявление контента.</summary>
        private void PrepCollapseFadeIn()
        {
            SetContentOpacity(0);
            SetBoundsRaw(_stretchDst); // компакт-rect
            ClearStretchRegion();
            SetWindowCorner(2); // окно уже компакт — сразу система скругляет углы (ROUND)
            RestoreAccordionSnapshot(); // свёртки секций — до narrow-раскладки
            _layoutModeOverride = "narrow";
            UpdateLayout();
            _formLayingOut = true;
            try
            {
                ApplyDashboardLayout();
                UpdateLayout();
            }
            finally { _formLayingOut = false; }
            EnterFormPhase(FormSwitchPhase.CollapseFadeIn, CollapseFadeInMs);
        }

        private void OnFormFrame(object? sender, EventArgs e)
        {
            if (!_stretchActive) return;
            double t = FormPhaseProgress();
            switch (_formPhase)
            {
                case FormSwitchPhase.ExpandFadeOut:
                    SetContentOpacity(1 - SmoothStep(t));
                    if (t >= 1) PrepExpandReveal();
                    break;

                case FormSwitchPhase.ExpandReveal:
                {
                    double ev = EaseOutCubic(t);
                    var visible = new Rect(
                        _stretchSrc.X + (_stretchDst.X - _stretchSrc.X) * ev,
                        _stretchSrc.Y + (_stretchDst.Y - _stretchSrc.Y) * ev,
                        _stretchSrc.Width + (_stretchDst.Width - _stretchSrc.Width) * ev,
                        _stretchSrc.Height + (_stretchDst.Height - _stretchSrc.Height) * ev);
                    ApplyRegionTo(_stretchHandle, visible, _stretchDst, _stretchK);
                    // контент проявляется в первой ~65% полёта: панель не пустая и не «бац»
                    SetContentOpacity(SmoothStep(Math.Clamp((t - 0.02) / 0.63, 0, 1)));
                    if (t >= 1) CompleteFormAnimNow();
                    break;
                }

                case FormSwitchPhase.CollapseShrink:
                {
                    double ev = SmoothStep(t);
                    var visible = new Rect(
                        _stretchSrc.X + (_stretchDst.X - _stretchSrc.X) * ev,
                        _stretchSrc.Y + (_stretchDst.Y - _stretchSrc.Y) * ev,
                        _stretchSrc.Width + (_stretchDst.Width - _stretchSrc.Width) * ev,
                        _stretchSrc.Height + (_stretchDst.Height - _stretchSrc.Height) * ev);
                    ApplyRegionTo(_stretchHandle, visible, _stretchSrc, _stretchK);
                    SetContentOpacity(1 - SmoothStep(Math.Clamp(t / 0.55, 0, 1)));
                    if (t >= 1) PrepCollapseFadeIn();
                    break;
                }

                case FormSwitchPhase.CollapseFadeIn:
                    SetContentOpacity(SmoothStep(t));
                    if (t >= 1) CompleteFormAnimNow();
                    break;
            }
        }

        private static double SmoothStep(double t) => t * t * (3 - 2 * t);
        private static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);

        /// <summary>Остановка перехода: окно на финальном rect, регион снят, контент виден,
        /// финальный layout-проход и снятие гейтов — через FinishFormSwitch.</summary>
        private void CompleteFormAnimNow()
        {
            if (!_stretchActive) return;
            DetachFormAnim();
            ClearStretchRegion();
            SetBoundsRaw(_stretchDst);
            UpdateLayout();
            FinishFormSwitch();
            SetContentOpacity(1);
        }

        /// <summary>Отмена полёта без записи bounds (maximize на лету / закрытие окна).
        /// Если логически уже компакт, а окно ещё на work area — вернуть его на компакт-rect.</summary>
        private void CancelStretch()
        {
            if (!_stretchActive) return;
            DetachFormAnim();
            ClearStretchRegion();
            if (_compact && WindowState == WindowState.Normal)
            {
                SetBoundsRaw(_stretchDst);
                UpdateLayout();
            }
            _layoutModeOverride = null;
            FinishFormSwitch();
            SetContentOpacity(1);
        }

        private void DetachFormAnim()
        {
            _stretchActive = false;
            _formPhase = FormSwitchPhase.None;
            CompositionTarget.Rendering -= OnFormFrame;
        }

        /// <summary>Видимая область = rect из полёта. Несёт призрак (полупрозрачная панель);
        /// без призрака — фолбэк на само окно. Ручной ресайз за край (edge drag).</summary>
        private void MoveGhostRegion(Rect visible, Rect origin)
        {
            var h = _ghostHwnd != IntPtr.Zero ? _ghostHwnd : _stretchHandle;
            ApplyRegionTo(h, visible, origin, _stretchK);
        }

        /// <summary>Регион окна hwnd = visible (координаты окна, физ. пиксели; origin — rect
        /// окна, относительно которого считаем). Система принимает владение регионом —
        /// на каждый тик свежий CreateRectRgn.</summary>
        private static void ApplyRegionTo(IntPtr hwnd, Rect visible, Rect origin, double k)
        {
            if (hwnd == IntPtr.Zero) return;
            int x1 = (int)Math.Round((visible.X - origin.X) * k);
            int y1 = (int)Math.Round((visible.Y - origin.Y) * k);
            int x2 = (int)Math.Round((visible.Right - origin.X) * k);
            int y2 = (int)Math.Round((visible.Bottom - origin.Y) * k);
            SetWindowRgn(hwnd, CreateRectRgn(x1, y1, x2, y2), true);
        }

        private void ClearStretchRegion()
        {
            if (_stretchHandle == IntPtr.Zero) return;
            SetWindowRgn(_stretchHandle, IntPtr.Zero, true); // полный rect (он уже финальный)
            _stretchHandle = IntPtr.Zero;
        }

        /// <summary>Прозрачность всего контента окна (дети RootGrid) на время перехода: opacity,
        /// не Visibility — биндинги видимости не трогаем.</summary>
        private void SetContentOpacity(double opacity)
        {
            double v = Math.Clamp(opacity, 0, 1);
            if (Math.Abs(_contentOpacity - v) < 0.002) return;
            _contentOpacity = v;
            foreach (UIElement el in RootGrid.Children) el.Opacity = v;
        }

        /// <summary>Весь UI скрыт на время ручного ресайза (edge drag) и появляется в момент
        /// отпускания. Opacity детям — биндинги видимости не трогаем.</summary>
        private bool _contentHidden;
        private void SetContentHidden(bool hidden)
        {
            if (_contentHidden == hidden) return;
            _contentHidden = hidden;
            SetContentOpacity(hidden ? 0 : 1);
        }

        // ---- Призрак движения: слоёная полупрозрачная панель (фон «стеклянный») ----
        private delegate IntPtr GhostProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential,
            CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private struct WndClassEx
        {
            public uint cbSize;
            public uint style;
            public GhostProcDelegate lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string? lpszMenuName;
            public string lpszClassName;
            public IntPtr hIconSm;
        }

        private const uint WsPopup = 0x80000000;
        private const uint WsExGhost = 0x80000 /*LAYERED*/ | 0x80 /*TOOLWINDOW*/ | 0x8 /*TOPMOST*/ | 0x20 /*TRANSPARENT*/;
        private const uint SwpShowWindow = 0x40;
        private const uint SwpHideWindow = 0x80;
        private IntPtr _ghostHwnd;
        private IntPtr _ghostBrush;
        private GhostProcDelegate? _ghostProc; // поле — делегат против GC

        private static IntPtr GhostProc(IntPtr h, uint m, IntPtr w, IntPtr l) => DefWindowProcW(h, m, w, l);

        /// <summary>Призрак готов: класс + окно. Класс со своей кистью (цвет BgBrush темы) —
        /// «STATIC» не годится, его фон общий на процесс.</summary>
        private void EnsureGhost()
        {
            if (_ghostHwnd != IntPtr.Zero) return;
            _ghostProc = GhostProc;
            var c = (TryFindResource("BgBrush") as System.Windows.Media.SolidColorBrush)?.Color
                ?? System.Windows.Media.Colors.Black;
            _ghostBrush = CreateSolidBrush((uint)(c.R | (c.G << 8) | (c.B << 16)));
            var cls = new WndClassEx
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<WndClassEx>(),
                lpfnWndProc = _ghostProc,
                hbrBackground = _ghostBrush,
                lpszClassName = "FLOMASTER_GhostPanel"
            };
            if (RegisterClassExW(ref cls) == 0 && _ghostHwnd == IntPtr.Zero)
            {
                // класс уже зарегистрирован прошлым вызовом — окно создадим ниже
            }
            _ghostHwnd = CreateWindowExW(WsExGhost, "FLOMASTER_GhostPanel", "", WsPopup,
                0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>Призрак показан на rect origin (как и основное окно в движении), видимая
        /// область — регионом; основное окно на время движения гасится пустым регионом.</summary>
        private void StartGhost(Rect visible, Rect origin)
        {
            EnsureGhost();
            if (_ghostHwnd == IntPtr.Zero) return;
            SetLayeredWindowAttributes(_ghostHwnd, 0, 153 /* 0.6 */, 0x2 /*LWA_ALPHA*/);
            SetWindowPos(_ghostHwnd, new IntPtr(-1) /*HWND_TOPMOST*/,
                (int)Math.Round(origin.X * _stretchK), (int)Math.Round(origin.Y * _stretchK),
                (int)Math.Round(origin.Width * _stretchK), (int)Math.Round(origin.Height * _stretchK),
                SwpNoActivate | SwpShowWindow);
            ApplyRegionTo(_ghostHwnd, visible, origin, _stretchK);
            if (_stretchHandle != IntPtr.Zero)
                SetWindowRgn(_stretchHandle, CreateRectRgn(0, 0, 0, 0), true); // основное невидимо
        }

        private void StopGhost()
        {
            if (_ghostHwnd != IntPtr.Zero)
                SetWindowPos(_ghostHwnd, IntPtr.Zero, 0, 0, 0, 0,
                    SwpNoZOrder | SwpNoActivate | SwpHideWindow);
            if (_stretchHandle != IntPtr.Zero) SetWindowRgn(_stretchHandle, IntPtr.Zero, true);
        }
    }
}

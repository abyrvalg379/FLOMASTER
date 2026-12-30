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
        // ---- Мониторы: открытие на мониторе лаунчера, слежение за перетаскиванием ----

        private void PositionOnOwnerScreen()
        {
            // приоритет: монитор, где оверлей был закрыт в прошлый раз -> монитор лаунчера -> primary
            if (_preferredScreen != null &&
                System.Windows.Forms.Screen.AllScreens.Any(s => s.DeviceName == _preferredScreen.DeviceName))
            {
                _screen = _preferredScreen;
                ApplyFormBounds();
                return;
            }
            try
            {
                if (_owner != null)
                    _screen = System.Windows.Forms.Screen.FromHandle(
                        new System.Windows.Interop.WindowInteropHelper(_owner).Handle);
            }
            catch { }
            _screen ??= System.Windows.Forms.Screen.PrimaryScreen
                ?? System.Windows.Forms.Screen.AllScreens[0];
            ApplyFormBounds();
        }

        /// <summary>Геометрия по текущей форме: компакт — полоса у края/сохранённые bounds,
        /// дашборд — рабочая область (как и всегда до компакта).</summary>
        private void ApplyFormBounds()
        {
            if (_compact) RestoreCompactBounds();
            else ApplyScreenBounds();
        }

        private void ApplyScreenBounds()
        {
            // WorkArea — минус панель задач: Normal-состояние оверлея = «всё видно, панель не перекрыта».
            // Bounds физические (PMv2); WPF-координаты — DIP: делим на масштаб целевого монитора
            var b = _screen.WorkingArea;
            double k = ScaleOf(_screen);
            SetBoundsRaw(new Rect(b.Left / k, b.Top / k, b.Width / k, b.Height / k));
        }

        private Rect WorkingAreaDip()
        {
            var b = _screen.WorkingArea;
            double k = ScaleOf(_screen);
            return new Rect(b.Left / k, b.Top / k, b.Width / k, b.Height / k);
        }

        /// <summary>Все work areas мониторов в DIP (у каждого свой масштаб) — для валидации bounds.</summary>
        private List<Rect> AllWorkAreasDip()
        {
            var list = new List<Rect>();
            foreach (var s in System.Windows.Forms.Screen.AllScreens)
            {
                var b = s.WorkingArea;
                double k = ScaleOf(s);
                list.Add(new Rect(b.Left / k, b.Top / k, b.Width / k, b.Height / k));
            }
            return list;
        }

        // программная запись bounds: слушатели (snap/сейвы) не пересчитывают mid-state
        // (Left уже новый, Width ещё старый) — источник затирания конфига фул-скрин размерами
        private bool _boundsLock;

        private void SetBoundsRaw(Rect r)
        {
            _boundsLock = true;
            try
            {
                // ОДИН SetWindowPos: WPF-сеттеры Left/Width зовут SetWindowPos каждый,
                // и DWM успевал показать промежуточный кадр («полоса у левого края со старым
                // размером, потом разворот»). Атомарно — один кадр на всю геометрию.
                var src = System.Windows.PresentationSource.FromVisual(this);
                var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (src?.CompositionTarget == null || handle == IntPtr.Zero)
                {
                    Left = r.Left; Top = r.Top; Width = r.Width; Height = r.Height;
                    return;
                }
                var m = src.CompositionTarget.TransformToDevice; // DIP → физические пиксели
                // Ширина/высота — из ОКРУГЛЁННЫХ правого/нижнего краёв: правый край в полёте
                // ⇱/⇩ фиксирован и не должен дрожать от поштучного Round (±1px на кадр)
                int x = (int)Math.Round(r.Left * m.M11);
                int y = (int)Math.Round(r.Top * m.M22);
                int cx = (int)Math.Round(r.Right * m.M11) - x;
                int cy = (int)Math.Round(r.Bottom * m.M22) - y;
                // SwpNoCopyBits: Windows не копирует старый буфер в новую область —
                // нет «растянутого старого кадра» и лишней работы при ресайзе
                SetWindowPos(handle, IntPtr.Zero, x, y, cx, cy,
                    SwpNoZOrder | SwpNoActivate | SwpNoCopyBits);
            }
            finally { _boundsLock = false; }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        private const uint SwpNoZOrder = 0x4;
        private const uint SwpNoActivate = 0x10;
        private const uint SwpNoCopyBits = 0x100;

        // регион окна: анимация формы ⇱/⇩ идёт КЛИПОМ (SetWindowRgn), а не ресайзом rect —
        // rect окна в полёте не меняется, DWM не перекомпозит поверхность (нет «правого края»)
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

        // альфа призрака (SetLayeredWindowAttributes работает только на окнах, созданных
        // WS_EX_LAYERED сразу — см. «Призрак движения»)
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        // ---- Ресайз за край мышью: регион вместо rect (юзер: «правый край дрожит налево») ----
        // Системный ресайз тянет rect каждый кадр — DWM показывает старую поверхность, она
        // отстаёт от левого края → правый визуально «дрожит налево». Край ловим сами: rect
        // во время тяги СТОИТ на work area, видимая область едет регионом — как полёт ⇱/⇩.
        private bool _edgeDrag;
        private int _edgeDragEdges;        // 1=L 2=R 4=T 8=B
        private Point _edgeDragStart;      // курсор в момент старта (экран, DIP)
        private Rect _edgeDragStartRect;
        private Rect _edgeDragRect;        // текущий rect тяги (финал — в него ставим окно)
        private Rect _edgeDragOrigin;      // опорный rect региона (work area)
        private const double EdgeGrip = 6; // зона края (как прежний ResizeBorderThickness)
        private const double MinWindowHeight = 200;

        private int HitTestEdge(Point p)
        {
            int e = 0;
            if (p.X <= EdgeGrip) e |= 1;
            else if (p.X >= Width - EdgeGrip) e |= 2;
            if (p.Y <= EdgeGrip) e |= 4;
            else if (p.Y >= Height - EdgeGrip) e |= 8;
            return e;
        }

        private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_edgeDrag) { UpdateEdgeDrag(); return; }
            if (_stretchActive) return;
            int edges = HitTestEdge(e.GetPosition(this));
            // ВАЖНО: Mouse.SetCursor(null) = НЕВИДИМЫЙ курсор (не «штатный») — юзер-баг
            // «курсор не отображается». Переопределяем через свойство Cursor: null — без
            // переопределения, штатные курсоры элементов (Hand и пр.) живут.
            if (edges == 0)
            {
                if (!ReferenceEquals(Cursor, null)) Cursor = null;
                return;
            }
            Cursor = edges switch
            {
                5 or 10 => Cursors.SizeNWSE,
                6 or 9 => Cursors.SizeNESW,
                1 or 2 => Cursors.SizeWE,
                _ => Cursors.SizeNS
            };
        }

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || _edgeDrag || _stretchActive) return;
            if (WindowState != WindowState.Normal) return; // из Maximized — не мудрим
            int edges = HitTestEdge(e.GetPosition(this));
            if (edges == 0) return;
            BeginEdgeDrag(edges);
            e.Handled = true;
        }

        private void Window_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || !_edgeDrag) return;
            EndEdgeDrag();
            e.Handled = true;
        }

        private void BeginEdgeDrag(int edges)
        {
            _edgeDrag = true;
            SetWindowCorner(1); // ручной ресайз: без DWM-кропа (край не «дышит»)
            _edgeDragEdges = edges;
            var ps = System.Windows.PresentationSource.FromVisual(this);
            _stretchK = ps?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            _stretchHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var c = System.Windows.Forms.Cursor.Position;
            _edgeDragStart = new Point(c.X / _stretchK, c.Y / _stretchK);
            _edgeDragStartRect = new Rect(Left, Top, Width, Height);
            _edgeDragRect = _edgeDragStartRect;
            _edgeDragOrigin = WorkingAreaDip();
            _inSizeMove = true; // все старые гейты тяги: пружины/сейвы/слоты
            AnimatedWrapPanel.PauseAnimations = true;
            SetContentHidden(true); // плитки исчезают + фон полупрозрачный
            SetBoundsRaw(_edgeDragOrigin); // rect — на весь work area; видимость — регионом
            StartGhost(_edgeDragStartRect, _edgeDragOrigin);
            CaptureMouse();
        }

        private void UpdateEdgeDrag()
        {
            var c = System.Windows.Forms.Cursor.Position;
            double dx = c.X / _stretchK - _edgeDragStart.X;
            double dy = c.Y / _stretchK - _edgeDragStart.Y;
            var r = _edgeDragStartRect;
            int e = _edgeDragEdges;
            if ((e & 1) != 0) { double w = Math.Max(400, r.Width - dx); r.X = r.Right - w; r.Width = w; }
            if ((e & 2) != 0) r.Width = Math.Max(400, r.Width + dx);
            if ((e & 4) != 0) { double h = Math.Max(MinWindowHeight, r.Height - dy); r.Y = r.Bottom - h; r.Height = h; }
            if ((e & 8) != 0) r.Height = Math.Max(MinWindowHeight, r.Height + dy);
            r.Intersect(_edgeDragOrigin); // регион не выходит за окно (rect = work area)
            _edgeDragRect = r;
            MoveGhostRegion(r, _edgeDragOrigin);
        }

        private void EndEdgeDrag()
        {
            if (!_edgeDrag) return;
            _edgeDrag = false;
            Mouse.Capture(null);
            SetBoundsRaw(_edgeDragRect);
            StopGhost();
            ClearStretchRegion();
            _inSizeMove = false;
            AnimatedWrapPanel.PauseAnimations = false;
            ComputeUpdatePanelLayout();
            ApplyDashboardLayout();
            SetContentHidden(false); // плитки появляются в момент отпускания
            RefreshWindowCorners(); // компакт в покое — снова скруглён
            ScheduleCompactSave();
        }

        // ---- Тяга окна мышью (WM_ENTERSIZEMOVE/EXITSIZEMOVE): не воевать с пользователем ----
        private const int WmEnterSizeMove = 0x0231;
        private const int WmExitSizeMove = 0x0232;
        private bool _inSizeMove;

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmEnterSizeMove)
            {
                _inSizeMove = true;
                AnimatedWrapPanel.PauseAnimations = true; // слоты мгновенно — контент строго за рамкой
            }
            else if (msg == WmExitSizeMove)
            {
                _inSizeMove = false;
                AnimatedWrapPanel.PauseAnimations = false;
                _dragLayoutTimer.Stop();
                // финальный проход сразу: пороги/капы/чипы — точно на месте после тяги
                ComputeUpdatePanelLayout();
                ApplyDashboardLayout();
                SetContentHidden(false); // плитки появляются в момент отпускания
                SnapToMonitorIfChanged(); // реальный переезд на монитор — один раз, после тяги
                ScheduleCompactSave();
            }
            return IntPtr.Zero;
        }

        private void SnapToMonitorIfChanged()
        {
            if (_boundsLock || _inSizeMove || _inFormSwitch) return; // mid-state записи, тяга мышью и переход ⇱/⇩ — не воюем
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;

            var hmon = MonitorFromWindow(handle, MONITOR_DEFAULTTONEAREST);
            if (hmon == IntPtr.Zero) return;

            // какой Screen соответствует текущему hmon — сравнением DeviceName
            System.Windows.Forms.Screen? match = null;
            try
            {
                var info = new MONITORINFOEX();
                info.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFOEX));
                if (GetMonitorInfo(hmon, ref info))
                {
                    match = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(
                        s => s.DeviceName == info.szDevice);
                }
            }
            catch { }

            // сравнение по DeviceName: WinForms.Screen.Equals — reference-equality,
            // «смена монитора» могла сработать без смены монитора (пружина при ресайзе)
            if (match != null && !string.Equals(match.DeviceName, _screen.DeviceName, StringComparison.OrdinalIgnoreCase))
            {
                _screen = match;
                // компакт приезжает краем нового монитора с той же шириной; дашборд — как всегда
                if (_compact) { ApplyCompactBounds(Width); TrySaveCompactBounds(); }
                else ApplyScreenBounds();
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [System.Runtime.InteropServices.DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint dpiX, out uint dpiY);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr hmon, ref MONITORINFOEX info);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(System.Drawing.Point pt, uint flags);
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        private static double ScaleOf(System.Windows.Forms.Screen screen)
        {
            try
            {
                var pt = new System.Drawing.Point(
                    screen.Bounds.Left + screen.Bounds.Width / 2,
                    screen.Bounds.Top + screen.Bounds.Height / 2);
                var hmon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                if (hmon == IntPtr.Zero) return 1.0;
                if (GetDpiForMonitor(hmon, MDT_EFFECTIVE_DPI, out uint dx, out _) == 0 && dx > 0)
                    return dx / 96.0;
                return 1.0;
            }
            catch { return 1.0; }
        }
    }
}

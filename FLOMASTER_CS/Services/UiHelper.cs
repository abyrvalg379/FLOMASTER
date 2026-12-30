using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    public static class UiHelper
    {
        // Расширения файлов проектов: источник для drag&drop, Recent и панели Projects.
        // Только родные форматы DCC. .fbx/.obj/.stl — обмен/выпечка, НЕ проекты (решение юзера;
        // «STL» бывает именем проекта, а не форматом — не повторить эту путаницу).
        public static readonly string[] ProjectFileExtensions =
            { ".blend", ".spp", ".ma", ".mb", ".hip", ".hiplc", ".hipnc", ".nk" };

        /// <summary>Pinned-first: закреплённые сверху (в порядке pin-списка), остальные — в исходном порядке.</summary>
        public static List<string> PinnedFirst(IEnumerable<string> files, IEnumerable<string> pins)
        {
            var pinList = pins.ToList();
            var result = new List<string>();
            foreach (var p in pinList)
                if (files.Contains(p)) result.Add(p);
            result.AddRange(files.Where(f => !pinList.Contains(f)));
            return result;
        }

        /// <summary>Время для строки Recent: сегодня — HH:mm, старше — dd.MM.yy; времени нет — пусто.</summary>
        public static string TimeLabel(DateTime t)
        {
            if (t == DateTime.MinValue) return "";
            return t.Date == DateTime.Today ? t.ToString("HH:mm") : t.ToString("dd.MM.yy");
        }

        /// <summary>Дата файла для меты Projects: dd.MM текущий год, dd.MM.yy прошлых (рядом с TimeLabel).</summary>
        public static string FileDateLabel(DateTime t)
        {
            if (t == DateTime.MinValue) return "";
            return t.Year == DateTime.Today.Year ? t.ToString("dd.MM") : t.ToString("dd.MM.yy");
        }

        /// <summary>Размер файла для меты Projects: B/KB/MB/GB, 1 знак после запятой для MB+.
        /// Разделитель — точка (как в концепте), инвариантно от локали.</summary>
        public static string FormatSize(long bytes)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (bytes < 1024) return $"{bytes} B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return $"{kb.ToString("0", inv)} KB";
            double mb = kb / 1024.0;
            return mb < 1024
                ? $"{mb.ToString("0.0", inv)} MB"
                : $"{(mb / 1024.0).ToString("0.0", inv)} GB";
        }

        /// <summary>
        /// Хвост версии _vNNN непосредственно перед расширением (case-insensitive):
        /// (base, versionSuffix) = («scene», «_v003») для scene_v003.blend; суффикс пуст — версии нет.
        /// Расширение в разбор не входит — оно идёт после суффикса и рендерится отдельным Run.
        /// </summary>
        public static (string BaseName, string VersionSuffix) SplitVersionSuffix(string fileName)
        {
            var name = System.IO.Path.GetFileName(fileName ?? "");
            var dot = name.LastIndexOf('.');
            var stem = dot > 0 ? name[..dot] : name;
            var m = System.Text.RegularExpressions.Regex.Match(stem, @"_v\d+$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? (stem[..m.Index], stem[m.Index..]) : (stem, "");
        }

        /// <summary>
        /// Режим раскладки дашборда по ширине окна: wide (3 колонки, >= 1100) / narrow
        /// (компакт-аккордеон). Цель выбирается сразу по порогу за один вызов;
        /// гистерезис ±hysteresis только УДЕРЖИВАЕТ текущий режим в полосе у границы.
        /// </summary>
        public static string ComputeLayoutMode(double width, string? current = null, double hysteresis = 20)
        {
            const double wideMin = 1100;
            string direct = width >= wideMin ? "wide" : "narrow";
            if (string.IsNullOrEmpty(current) || current == direct) return direct;
            return Math.Abs(width - wideMin) <= hysteresis ? current : direct;
        }

        /// <summary>Перенос чипов запущенных на свою строку под поиск: сворачиваемся, когда
        /// поле < minField; разворачиваемся только когда поле УВЕРЕНО больше (minField +
        /// hysteresis) — иначе порог «флопает» при тяге края и правая колонка дёргается.
        /// currentlyWrapped — текущее состояние (гистерезис его держит).</summary>
        public static bool ShouldWrapRunningChips(double bandWidth, double chipsWidth,
            bool currentlyWrapped = false, double gap = 8, double minField = 160, double hysteresis = 24)
        {
            if (bandWidth <= 0) return false;
            double field = bandWidth - chipsWidth - gap;
            return currentlyWrapped ? field < minField + hysteresis : field < minField;
        }

        /// <summary>Геометрия компактного вида (DIP): полоса у правого края рабочей области.
        /// Высота = рабочая область минус вертикальные отступы; ширина — параметр (дефолт 420).
        /// workArea — рабочая область целевого монитора в DIP.</summary>
        public static System.Windows.Rect ComputeCompactBounds(
            System.Windows.Rect workArea, double marginVertical = 0, double marginRight = 0, double width = 420)
        {
            double w = width > 0 ? width : 420;
            double mv = marginVertical < 0 ? 0 : marginVertical;
            double mr = marginRight < 0 ? 0 : marginRight;
            double h = Math.Max(120, workArea.Height - 2 * mv);
            return new System.Windows.Rect(workArea.Right - mr - w, workArea.Top + mv, w, h);
        }

        /// <summary>Bounds компакта валидны: целиком помещаются в ОДИН из work areas (ширина/высота
        /// не больше его). Страховка от рассинхронов (max-rect, отключённый монитор, другой DPI):
        /// невалидный rect — сброс к дефолтной полосе, иначе окно стартует за экраном навсегда.</summary>
        public static bool IsCompactBoundsValid(
            System.Windows.Rect bounds, IReadOnlyList<System.Windows.Rect> workAreas)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0
                || double.IsNaN(bounds.Width) || double.IsNaN(bounds.Height)) return false;
            const double eps = 0.5;
            foreach (var wa in workAreas)
            {
                if (bounds.Width <= wa.Width + eps && bounds.Height <= wa.Height + eps
                    && bounds.Left >= wa.Left - eps && bounds.Top >= wa.Top - eps
                    && bounds.Right <= wa.Right + eps && bounds.Bottom <= wa.Bottom + eps)
                    return true;
            }
            return false;
        }

        /// <summary>Итоговый rect компакта при показе: сохранённый (expand сохранил — collapse
        /// восстанавливает), если он валиден на текущих мониторах; иначе дефолтная полоса у края.</summary>
        public static System.Windows.Rect ResolveCompactBounds(
            System.Windows.Rect? saved, IReadOnlyList<System.Windows.Rect> workAreas,
            System.Windows.Rect defaultWorkArea, double marginVertical = 0, double marginRight = 0)
        {
            if (saved is { } s && IsCompactBoundsValid(s, workAreas)) return s;
            return ComputeCompactBounds(defaultWorkArea, marginVertical, marginRight);
        }

        /// <summary>Кривая скольжения формы ⇱/⇩: равномерная скорость (±20% от средней)
        /// с мягкими концами. ease-in-out юзером отвергнут («выезд должен быть равномерным» —
        /// разгон/торможение читались как рывки); скольжение — почти линейное.</summary>
        public static double EaseGlide(double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            return t - 0.2 * Math.Sin(2 * Math.PI * t) / (2 * Math.PI);
        }

        /// <summary>Линейная интерполяция rect (DIP) для растягивания формы ⇱/⇩.
        /// t вне [0..1] клампится: крайние значения обязаны быть точными.</summary>
        public static System.Windows.Rect LerpRect(System.Windows.Rect a, System.Windows.Rect b, double t)
        {
            if (t <= 0) return a;
            if (t >= 1) return b;
            return new System.Windows.Rect(
                a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t,
                a.Width + (b.Width - a.Width) * t,
                a.Height + (b.Height - a.Height) * t);
        }

        /// <summary>Версионный сегмент «_vNNN»: полный сегмент в любом месте имени (конвенция
        /// владельца: ovfx_w03_roto_v008_mkovalev.nk), ignorecase; за сегментом — разделитель
        /// (_/.) или конец. Хвостовые буквы (shot_v003draft) и v в начале имени (v003_scene) — не версия.</summary>
        private static readonly System.Text.RegularExpressions.Regex VersionSegmentRe =
            new(@"_v(\d+)(?=_|\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase
                | System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>Разбор версионного имени файла: срезает ПОСЛЕДНИЙ версионный сегмент
        /// вместе с ведущим «_» (стем включает расширение: name_v012.blend → name.blend).
        /// null — файла без версии.</summary>
        public static (string Stem, int Version)? ParseVersionedName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            var name = System.IO.Path.GetFileName(fileName);
            var matches = VersionSegmentRe.Matches(name);
            if (matches.Count == 0) return null;
            var m = matches[^1];
            if (!int.TryParse(m.Groups[1].Value, out var n)) return null;
            return (name.Remove(m.Index, m.Length), n);
        }

        /// <summary>Ключ группы версий: стем без версионного сегмента + расширение, без учёта
        /// регистра. Разные юзер-суффиксы (_mkovalev/_akrasnovitskii) — разные ключи (группы).</summary>
        public static string? VersionGroupKey(string fileName) =>
            ParseVersionedName(fileName)?.Stem.ToLowerInvariant();

        /// <summary>Номер версии (0 — не версионный файл).</summary>
        public static int VersionNumber(string fileName) =>
            ParseVersionedName(fileName)?.Version ?? 0;

        /// <summary>Три Runs для подсветки версионного сегмента где угодно в имени: head +
        /// сегмент («_vNNN», акцент) + остаток с расширением. name_v012.blend → (name, _v012,
        /// .blend); ovfx_w03_roto_v008_mkovalev.nk → (ovfx_w03_roto, _v008, _mkovalev.nk).
        /// null — файла без версии (строка рендерится целиком head'ом).</summary>
        public static (string Head, string Version, string Tail)? SplitVersionRuns(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            var name = System.IO.Path.GetFileName(fileName);
            var matches = VersionSegmentRe.Matches(name);
            if (matches.Count == 0) return null;
            var m = matches[^1];
            return (name[..m.Index], m.Value, name[(m.Index + m.Length)..]);
        }

        /// <summary>Самый глубокий корень, содержащий файл (вложенные корни: глубже побеждает).
        /// Сравнение путей — без учёта регистра и слэшей; возвращает исходную строку корня.</summary>
        public static string? FindDeepestProjectRoot(string filePath, IEnumerable<string> roots)
        {
            if (string.IsNullOrEmpty(filePath)) return null;
            var f = NormalizePath(filePath);
            string? best = null;
            var bestLen = -1;
            foreach (var r in roots)
            {
                if (string.IsNullOrWhiteSpace(r)) continue;
                var n = NormalizePath(r).TrimEnd('\\');
                if (n.Length == 0) continue;
                if (f.Equals(n, StringComparison.OrdinalIgnoreCase)
                    || f.StartsWith(n + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    if (n.Length > bestLen) { best = r; bestLen = n.Length; }
                }
            }
            return best;
        }

        /// <summary>Нормализация пути для сравнения: слэши в обратные, без хвостового слэша.</summary>
        public static string NormalizePath(string path) =>
            (path ?? "").Replace('/', '\\').TrimEnd('\\');

        /// <summary>
        /// Preflight файлового запуска: предупреждения об окружении ДО старта DCC (не блокирует).
        /// Корень проекта недоступен (отвалился NAS), диск почти полон, OCIO-файл пропал —
        /// лучше узнать до того, как DCC откроется с пустой сценой. Возвращает предупреждения
        /// через "; " или "" — всё в порядке.
        /// </summary>
        public static string PreflightCheck(string filePath, string? projectRoot, string? ocioPath)
        {
            var warnings = new List<string>();
            try
            {
                if (!string.IsNullOrEmpty(projectRoot) && !Directory.Exists(projectRoot))
                    warnings.Add("project root is not reachable");
                try
                {
                    var root = Path.GetPathRoot(Path.GetFullPath(filePath));
                    if (!string.IsNullOrEmpty(root))
                    {
                        var drive = new DriveInfo(root);
                        if (drive.IsReady && drive.AvailableFreeSpace < 500L * 1024 * 1024)
                            warnings.Add($"low disk space ({drive.AvailableFreeSpace / (1024 * 1024)} MB left)");
                    }
                }
                catch { /* UNC/сетевые пути не меряем — не мешаем запуску */ }
                if (!string.IsNullOrEmpty(ocioPath) && !File.Exists(ocioPath))
                    warnings.Add("OCIO config file is missing");
            }
            catch { }
            return string.Join("; ", warnings);
        }

        /// <summary>История поиска: дедуп без учёта регистра, свежий сверху, cap. Мутирует список.</summary>
        public static void PushSearchHistory(List<string> history, string query, int cap = 10)
        {
            var q = (query ?? "").Trim();
            if (q.Length == 0) return;
            history.RemoveAll(x => x.Equals(q, StringComparison.OrdinalIgnoreCase));
            history.Insert(0, q);
            if (history.Count > cap) history.RemoveAt(cap);
        }

        /// <summary>Заголовок чипа группы запущенных инстансов: «NukeX 17.1v2 ×3».</summary>
        public static string RunningGroupLabel(string presetName, int count) => $"{presetName} ×{count}";

        /// <summary>Детерминированный цвет по корню проекта (hue из хэша): бейдж проекта в Recent.</summary>
        public static SolidColorBrush RootBrush(string root)
        {
            unchecked
            {
                var h = 17;
                foreach (var c in root ?? "") h = h * 31 + c;
                return HslBrush(Math.Abs(h) % 360 / 360.0, 0.55, 0.58);
            }
        }

        private static SolidColorBrush HslBrush(double h, double s, double l)
        {
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            double p = 2 * l - q;
            double Chan(double t)
            {
                if (t < 0) t += 1;
                if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 1.0 / 2) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            }
            var b = new SolidColorBrush(Color.FromRgb((byte)Math.Round(Chan(h + 1.0 / 3) * 255),
                (byte)Math.Round(Chan(h) * 255), (byte)Math.Round(Chan(h - 1.0 / 3) * 255)));
            b.Freeze();
            return b;
        }

        /// <summary>
        /// Режим записи хоткея — первым делом в PreviewKeyDown окна, ДО Esc-слоёв:
        /// Esc — отмена, валидное сочетание — записать, только модификатор — ждать,
        /// прочее — подсказка. true = событие съедено (e.Handled выставлен).
        /// </summary>
        public static bool HandleHotkeyRecordingPreview(ViewModels.MainViewModel vm, KeyEventArgs e)
        {
            if (!vm.HotkeyRecording) return false;
            // под зажатым Alt реальная клавиша приезжает в SystemKey
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                vm.HotkeyRecording = false;
                vm.StatusText = "Hotkey unchanged";
            }
            else
            {
                var combo = HotkeyParser.FromWpf(key, Keyboard.Modifiers);
                if (combo != null)
                {
                    vm.Hotkey = combo;
                    vm.HotkeyRecording = false;
                    vm.StatusText = $"Hotkey set to {vm.Hotkey}";
                }
                else if (!HotkeyParser.IsModifierKey(key))
                    vm.StatusText = "Use a modifier (Ctrl/Alt/Shift/Win) + letter, digit or F1–F12";
            }
            e.Handled = true;
            return true;
        }

        /// <summary>
        /// Тематический диалог ввода (замена серого VB InputBox). Возвращает строку
        /// или null при отмене. Enter = OK, Esc = отмена.
        /// </summary>
        public static string ShowInputDialog(string title, string prompt, string defaultValue = "")
        {
            var dlg = new Window
            {
                Title = title,
                Width = 380,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false
            };
            dlg.SetResourceReference(Window.BackgroundProperty, "BgBrush");

            var input = new TextBox
            {
                Text = defaultValue,
                Margin = new Thickness(0, 0, 0, 12),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12
            };
            input.SetResourceReference(TextBox.ForegroundProperty, "TextBrush");
            input.SetResourceReference(TextBox.BackgroundProperty, "BgBrush");
            input.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush");
            input.SetResourceReference(TextBox.CaretBrushProperty, "TextBrush");

            TextBlock Label(string key)
            {
                var tb = new TextBlock { FontSize = 11 };
                tb.SetResourceReference(TextBlock.ForegroundProperty, key);
                return tb;
            }

            var promptLabel = Label("DimBrush");
            promptLabel.Text = prompt;

            // BtnStyle живёт на уровне приложения — диалогам он доступен так же, как MainWindow
            var btnStyle = (Style)Application.Current.Resources["BtnStyle"];
            var ok = new Button { Content = "OK", Width = 90, Style = btnStyle };
            var cancel = new Button { Content = "Cancel", Width = 90, Style = btnStyle };

            bool confirmed = false;
            void Confirm()
            {
                confirmed = true;
                dlg.Close();
            }

            ok.Click += (_, _) => Confirm();
            cancel.Click += (_, _) => dlg.Close();
            input.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { Confirm(); e.Handled = true; }
            };
            dlg.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) dlg.Close();
            };
            dlg.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            cancel.Margin = new Thickness(8, 0, 0, 0);

            var content = new StackPanel { Margin = new Thickness(16) };
            content.Children.Add(promptLabel);
            content.Children.Add(input);
            content.Children.Add(buttons);
            dlg.Content = content;

            ApplySatelliteChrome(dlg, title);
            dlg.ShowDialog();
            return confirmed ? input.Text : null;
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int pref, int size);
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwcpRound = 2;

        /// <summary>Скругление углов окна (Windows 11): на Win10 API молча игнорируется.</summary>
        public static void RoundCorners(Window w)
        {
            try
            {
                void Apply(object s, EventArgs e)
                {
                    var handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                    if (handle == IntPtr.Zero) return;
                    int pref = DwmwcpRound;
                    DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref pref, sizeof(int));
                }
                var existing = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                if (existing != IntPtr.Zero) Apply(null, null);   // handle уже есть (SourceInitialized уже сработал)
                else w.SourceInitialized += Apply;
            }
            catch { /* Win10 и старше — просто острые углы */ }
        }

        /// <summary>
        /// Окна-спутники в теме главного окна: своя полоса заголовка (название + крестик),
        /// без системной рамки, с тонкой обводкой. Контент переносится под полосу.
        /// </summary>
        private static void ApplySatelliteChrome(Window w, string title)
        {
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;

            var caption = new Grid { Height = 32, Background = (Brush)Application.Current.Resources["PanelBrush"] };
            var label = new TextBlock
            {
                Text = title,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                FontSize = 10
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            caption.Children.Add(label);

            var close = new Button
            {
                Content = "\uE8BB",
                FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                FontSize = 10,
                Width = 40,
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            close.SetResourceReference(Button.BackgroundProperty, "PanelBrush");
            close.SetResourceReference(Button.ForegroundProperty, "TextBrush");
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(close, true);
            close.Click += (_, _) => w.Close();
            caption.Children.Add(close);

            w.AllowsTransparency = true;
            RoundCorners(w);

            var chrome = new System.Windows.Shell.WindowChrome
            {
                CaptionHeight = 32,
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                ResizeBorderThickness = new Thickness(0),
                UseAeroCaptionButtons = false
            };
            System.Windows.Shell.WindowChrome.SetWindowChrome(w, chrome);
            RoundCorners(w);

            var oldContent = w.Content;
            w.Content = null;
            var border = new System.Windows.Controls.Border
            {
                BorderThickness = new Thickness(1),
                BorderBrush = (Brush)Application.Current.Resources["BorderBrush"],
                CornerRadius = new CornerRadius(10),
                Child = oldContent as System.Windows.UIElement
            };
            w.SizeChanged += (_, e) =>
                border.Clip = new System.Windows.Media.RectangleGeometry(
                    new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 10, 10);
            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(caption, Dock.Top);
            dock.Children.Add(caption);
            if (border.Child != null) dock.Children.Add(border);
            w.Content = dock;
        }

        public static Window CreateLogWindow(string logContent, Window owner)
        {
            var logWindow = new Window
            {
                Title = "FLOMASTER — Log",
                Width = 700,
                Height = owner.Height,
                Background = Brushes.Black,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Owner = owner
            };

            PlaceBeside(logWindow, owner);

            var textBox = new TextBox
            {
                Text = logContent,
                IsReadOnly = true,
                Background = Brushes.Black,
                Foreground = Brushes.LimeGreen,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(8)
            };

            logWindow.Content = textBox;
            ApplySatelliteChrome(logWindow, "FLOMASTER — Log");
            return logWindow;
        }

        /// Размещение рядом с владельцем: справа если влезает, иначе слева (как окно логов).
        private static void PlaceBeside(Window window, Window owner)
        {
            var workArea = SystemParameters.WorkArea;
            const double gap = 8;
            double ownerRight = owner.Left + owner.Width;
            double spaceRight = workArea.Right - ownerRight;
            double spaceLeft = owner.Left - workArea.Left;
            double x;
            if (spaceRight >= window.Width)
                x = ownerRight + gap;
            else if (spaceLeft >= window.Width)
                x = owner.Left - gap - window.Width;
            else if (spaceRight >= spaceLeft)
                x = Math.Min(ownerRight + gap, workArea.Right - window.Width);
            else
                x = Math.Max(workArea.Left, owner.Left - gap - window.Width);

            window.Left = x;
            window.Top = owner.Top;
        }

        /// <summary>
        /// Пикер colorspaces для роли: окно рядом с лаунчером (высота и позиция следуют
        /// за окном лаунчера), поиск сверху, дерево групп по family (как Color Space menu
        /// в Blender), колесо мыши скроллит везде. Цвета — из ресурсов темы приложения,
        /// поэтому пикер меняется вместе со сменой темы. onPick(null) = вернуть из конфига.
        /// </summary>
        public static Window CreateColorspacePicker(Window owner, string roleName, string? currentName,
            Dictionary<string, string> colorspaces,
            Action<string?> onPick)
        {
            var picker = new Window
            {
                Title = $"Colorspace — {roleName}",
                Width = 340,
                Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Owner = owner
            };
            picker.SetResourceReference(Window.BackgroundProperty, "BgBrush");

            // высота и позиция следуют за окном лаунчера
            void SyncWithOwner()
            {
                picker.Height = owner.Height;
                PlaceBeside(picker, owner);
            }
            SyncWithOwner();
            SizeChangedEventHandler onOwnerSize = (_, _) => SyncWithOwner();
            owner.SizeChanged += onOwnerSize;
            picker.Closed += (_, _) => owner.SizeChanged -= onOwnerSize;

            var search = new TextBox
            {
                Margin = new Thickness(8, 8, 8, 4),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12
            };
            search.SetResourceReference(TextBox.ForegroundProperty, "TextBrush");
            search.SetResourceReference(TextBox.BackgroundProperty, "BgBrush");
            search.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush");
            search.SetResourceReference(TextBox.CaretBrushProperty, "TextBrush");

            // без внешнего ScrollViewer: у TreeView свой скролл — колесо работает везде
            var tree = new TreeView
            {
                BorderThickness = new Thickness(0),
                Margin = new Thickness(8, 0, 8, 8)
            };
            tree.SetResourceReference(TreeView.BackgroundProperty, "BgBrush");

            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(search, Dock.Top);
            dock.Children.Add(search);
            dock.Children.Add(tree);
            picker.Content = dock;

            TextBlock Label(string key, bool bold = false)
            {
                var tb = new TextBlock { FontSize = 11, FontWeight = bold ? FontWeights.Bold : FontWeights.Regular };
                tb.SetResourceReference(TextBlock.ForegroundProperty, key);
                return tb;
            }

            TreeViewItem LeafItem(string name)
            {
                var isCurrent = name == currentName;
                var item = new TreeViewItem { Tag = name };
                var label = Label("AccentBrush", isCurrent);
                label.Text = name;
                item.Header = label;
                item.Selected += (_, _) =>
                {
                    picker.Close();
                    onPick(name);
                };
                return item;
            }

            void Fill(string filter)
            {
                tree.Items.Clear();
                filter = filter.Trim();

                var inherit = new TreeViewItem();
                var inheritLabel = Label("DimBrush", currentName == null);
                inheritLabel.Text = "(config default)";
                inherit.Header = inheritLabel;
                inherit.Selected += (_, _) =>
                {
                    picker.Close();
                    onPick(null);
                };
                tree.Items.Add(inherit);

                if (filter.Length == 0)
                {
                    // дерево по family, все группы свернуты: Utility/Aliases -> Aliases ...
                    var familyItems = new Dictionary<string, TreeViewItem>(StringComparer.Ordinal);
                    foreach (var name in colorspaces.Keys)
                    {
                        var parts = (string.IsNullOrEmpty(colorspaces[name]) ? "Misc" : colorspaces[name]).Split('/');
                        TreeViewItem? parent = null;
                        var path = "";
                        foreach (var part in parts)
                        {
                            path = path == "" ? part : path + "/" + part;
                            if (!familyItems.TryGetValue(path, out var node))
                            {
                                var header = Label("DimBrush");
                                header.Text = part;
                                node = new TreeViewItem { Header = header, Focusable = false };
                                familyItems[path] = node;
                                (parent == null ? tree.Items : parent.Items).Add(node);
                            }
                            parent = node;
                        }
                        parent?.Items.Add(LeafItem(name));
                    }
                }
                else
                {
                    // поиск: плоский список совпадений по имени
                    foreach (var name in colorspaces.Keys
                                 .Where(n => n.Contains(filter, StringComparison.OrdinalIgnoreCase))
                                 .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                        tree.Items.Add(LeafItem(name));
                }
            }

            search.TextChanged += (_, _) => Fill(search.Text);
            Fill("");
            ApplySatelliteChrome(picker, "Colorspace — " + roleName);
            return picker;
        }
    }
}

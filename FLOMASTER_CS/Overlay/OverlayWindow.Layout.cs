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
        // ---- Адаптивная раскладка колонок: 3 → 2 → 1 по ширине окна ----

        private string _layoutMode = "";

        /// <summary>Перестройка колонок по ширине: wide (3 колонки) / narrow (компакт-аккордеон).
        /// Высота Grid и капы зависят от фактического размера — обновляются каждый вызов.</summary>
        private void ApplyDashboardLayout()
        {
            if (_stretchActive && !_formLayingOut) return; // полёт: скрытая подготовка — только явный вызов
            // _layoutModeOverride — переход ⇱/⇩: режим фиксируется на время анимации
            // (expand — сразу wide), иначе ComputeLayoutMode переключил бы его посреди движения
            var mode = _layoutModeOverride
                ?? (_vm.AdaptiveLayoutEnabled
                    ? UiHelper.ComputeLayoutMode(ActualWidth, _layoutMode)
                    : "wide");
            if (mode != _layoutMode)
            {
                _layoutMode = mode;
                ApplyLayoutStructure(mode);
                Raise(nameof(AccordionMode)); // компакт-плитки следуют за режимом
                if (mode == "wide") RestoreSectionHeaders(); // live-возврат: свёртка не должна «залипать»
            }

            var narrow = mode == "narrow";
            // внешний скролл — только общий стек narrow; в wide ползунок гасим, иначе он
            // перекрывает resize-грип и живёт поверх колонок с их собственными скроллами
            RootScroller.VerticalScrollBarVisibility = narrow ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            // Grid внутри ScrollViewer измеряется в бесконечность — в wide фиксируем высоту
            // под вьюпорт (гард: до первого layout ActualHeight=0 схлопнул бы контент)
            ContentGrid.Height = narrow || RootScroller.ActualHeight < 100
                ? double.NaN
                : RootScroller.ActualHeight;
            // поля колонок: в narrow у Projects не должно быть своего правого отступа —
            // иначе её заголовки уходят вправо от общего края Config-чипа/плиток/Recent
            Col2Wrap.Margin = narrow ? new Thickness(0) : new Thickness(0, 0, 26, 0);

            // единая кромка компакт-режима: шапка, поиск, контент и статус-бар — одной ширины
            // с общими полями; в wide всё живёт своими историческими отступами
            if (narrow)
            {
                const double pad = 24;
                // марджин кромки — НЕ во время тяги: пересчёт по транзиентно-неверной ширине
                // бара прыгал туда-сюда («правый край дрожит»); финал — на выходе из тяги
                if (!_inSizeMove) ContentGrid.Margin = CompactContentMargin(pad);
                HeaderBand.Margin = new Thickness(pad, 16, pad, 12); // правое 12 → общий кромка
                SearchBand.Margin = new Thickness(pad, 0, pad, 16);
                SearchHost.HorizontalAlignment = HorizontalAlignment.Stretch;
                SearchHost.MaxWidth = double.PositiveInfinity;
                SearchHost.MinWidth = 160; // порог переноса чипов: поле сжимается до 160, дальше — перенос
                StatusBarCtl.HorizontalInset = pad;
                // кромка col1: панель без правого отступа, чип — без правого марджина стиля;
                // AppsList компенсирует правый зазор плиток (0,0,10,10) — край плиток ровно по кромке
                Col1Panel.Margin = new Thickness(0);
                OcioConfigChip.Margin = new Thickness(0, 0, 0, 10);
                AppsList.Margin = new Thickness(0, 0, -10, 0);
            }
            else
            {
                ContentGrid.Margin = new Thickness(36, 0, 36, 12);
                HeaderBand.Margin = new Thickness(36, 22, 12, 14);
                SearchBand.Margin = new Thickness(36, 0, 36, 20);
                SearchHost.HorizontalAlignment = HorizontalAlignment.Left;
                SearchHost.MaxWidth = 720;
                // факт до фиксапа d5c521b: поле Wide держал MinWidth=420 (TextBox автоширина
                // по контенту, MaxWidth=720 не срабатывал) — возвращаем именно его
                SearchHost.MinWidth = 420;
                StatusBarCtl.HorizontalInset = 20;
                Col1Panel.Margin = new Thickness(0, 0, 26, 0); // 26 + колонка-разделитель 10 = прежний зазор 36
                OcioConfigChip.Margin = new Thickness(0, 0, 10, 10);
                AppsList.Margin = new Thickness(0);
            }

            // narrow: аккордеон — секции свёрнуты, скролл нужен только спискам Projects/Recent
            // (кап ~40% окна); приложения — якорь без скролла, зоны без капа
            var capList = narrow ? Math.Max(240, ActualHeight * 0.4) : double.PositiveInfinity;
            Col1Scroller.MaxHeight = double.PositiveInfinity;
            Col3Scroller.MaxHeight = double.PositiveInfinity;
            ProjectFilesFrame.MaxHeight = capList;
            Col2Wrap.RowDefinitions[3].Height = narrow ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            RecentFrame.Height = narrow ? double.NaN : 460;
            RecentFrame.MaxHeight = capList;

            // в narrow зоны без баров: Disabled (не Hidden!) — Hidden резервирует полосу справа
            // и уводит правый край Config-чипа/плиток/Recent левее заголовков аккордеона;
            // у списков Projects/Recent внутренний бар остаётся (единственное допустимое место)
            var zoneBar = narrow ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            Col1Scroller.VerticalScrollBarVisibility = zoneBar;
            Col3Scroller.VerticalScrollBarVisibility = zoneBar;
            ProjectFilesScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            RecentScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

            ApplyAccordion(); // вид секций (аккордеон narrow / эталон wide) следует за режимом
            UpdateSearchRowLayout(); // поиск+чипы: соседи либо перенос чипов на свою строку
        }

        // шаблоны панели плиток — создаются один раз (пересоздание на каждый проход лейаута
        // висело в тяжёлом пути переключения ⇱/⇩)
        private static readonly ItemsPanelTemplate WideAppsPanel = CreateAppsPanel(narrow: false);
        private static readonly ItemsPanelTemplate NarrowAppsPanel = CreateAppsPanel(narrow: true);

        private static ItemsPanelTemplate CreateAppsPanel(bool narrow)
        {
            var panelFactory = new FrameworkElementFactory(narrow
                ? typeof(System.Windows.Controls.Primitives.UniformGrid)
                : typeof(AnimatedWrapPanel));
            if (narrow)
                panelFactory.SetValue(System.Windows.Controls.Primitives.UniformGrid.ColumnsProperty, 2);
            return new ItemsPanelTemplate(panelFactory);
        }

        private void ApplyLayoutStructure(string mode)
        {
            if (_colDragging) EndColumnDrag(commit: true); // структура пересобирается — тягу завершаем
            ContentGrid.ColumnDefinitions.Clear();
            ContentGrid.RowDefinitions.Clear();
            // плитки приложений: narrow — строгая сетка 2 в ряд (якорь режима), wide — wrap с драгом;
            // шаблоны кэшированы — пересоздание FrameworkElementFactory на каждый проход бессмысленно
            AppsList.ItemsPanel = mode == "narrow" ? NarrowAppsPanel : WideAppsPanel;
            if (mode == "narrow")
            {
                // компакт-стек: конфиг+приложения → проекты → профили+recent+роли
                ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ContentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                ContentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                ContentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Place(Col1Scroller, 0, 0, 1);
                Place(Col2Wrap, 0, 1, 1);
                Place(Col3Scroller, 0, 2, 1);
                Place(ColResize1, 0, 0, 1);
                Place(ColResize2, 0, 0, 1);
                ColResize1.Visibility = Visibility.Collapsed; // разделители — только в wide
                ColResize2.Visibility = Visibility.Collapsed;
            }
            else
            {
                // wide: 3 колонки контента + 2 тянущихся разделителя (ширины — из конфига)
                var w = _vm.DashboardColumnWeights;
                ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w[0], GridUnitType.Star) });
                ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColGripWidth) });
                ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w[1], GridUnitType.Star) });
                ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColGripWidth) });
                ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w[2], GridUnitType.Star) });
                ContentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                Place(Col1Scroller, 0, 0, 1);
                Place(Col2Wrap, 2, 0, 1);
                Place(Col3Scroller, 4, 0, 1);
                Place(ColResize1, 1, 0, 1);
                Place(ColResize2, 3, 0, 1);
                ColResize1.Visibility = Visibility.Visible;
                ColResize2.Visibility = Visibility.Visible;
            }
        }

        private static void Place(FrameworkElement el, int column, int row, int columnSpan)
        {
            Grid.SetColumn(el, column);
            Grid.SetRow(el, row);
            Grid.SetColumnSpan(el, columnSpan);
        }

        // ---- Ширины колонок wide-дашборда: тяга разделителей, двойной клик — сброс ----

        private const double ColGripWidth = 10;
        private const double MinColumnWidth = 220;
        private bool _colDragging;
        private int _colDragGrip; // 0 — между колонками 1/2, 1 — между 2/3
        private double _colDragStartX;
        private double _colDragStart0, _colDragStart1, _colDragStart2;
        private double _colDragCur0, _colDragCur1, _colDragCur2;

        private static void SetGripLine(Border grip, string brushKey, double opacity)
        {
            if (grip.Child is not Border line) return;
            line.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, brushKey);
            line.Opacity = opacity;
        }

        private void ColResize_MouseEnter(object sender, MouseEventArgs e)
        {
            if (_colDragging || sender is not Border g) return;
            SetGripLine(g, "AccentBrush", 0.9);
        }

        private void ColResize_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_colDragging || sender is not Border g) return;
            SetGripLine(g, "BorderBrush", 0.45);
        }

        private void ColResize_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Border grip || e.ChangedButton != MouseButton.Left) return;
            if (_layoutMode != "wide" || _stretchActive || _inFormSwitch || _inSizeMove) return;
            if (ContentGrid.ColumnDefinitions.Count != 5) return;
            if (e.ClickCount == 2)
            {
                ResetColumnWidths(); // двойной клик по разделителю — дефолт 1.25 : 1 : 1
                e.Handled = true;
                return;
            }
            _colDragging = true;
            _colDragGrip = ReferenceEquals(grip, ColResize1) ? 0 : 1;
            _colDragStartX = e.GetPosition(ContentGrid).X;
            _colDragStart0 = ContentGrid.ColumnDefinitions[0].ActualWidth;
            _colDragStart1 = ContentGrid.ColumnDefinitions[2].ActualWidth;
            _colDragStart2 = ContentGrid.ColumnDefinitions[4].ActualWidth;
            _colDragCur0 = _colDragStart0;
            _colDragCur1 = _colDragStart1;
            _colDragCur2 = _colDragStart2;
            grip.CaptureMouse();
            Mouse.OverrideCursor = Cursors.SizeWE;
            SetGripLine(grip, "AccentBrush", 1.0);
            e.Handled = true;
        }

        private void ColResize_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_colDragging) return;
            double dx = e.GetPosition(ContentGrid).X - _colDragStartX;
            double a = _colDragGrip == 0 ? _colDragStart0 : _colDragStart1;
            double b = _colDragGrip == 0 ? _colDragStart1 : _colDragStart2;
            double pair = a + b;
            if (pair < 2 * MinColumnWidth) return; // слишком узкая пара — тягу игнорируем
            double newA = Math.Clamp(a + dx, MinColumnWidth, pair - MinColumnWidth);
            double newB = pair - newA;
            if (_colDragGrip == 0) { _colDragCur0 = newA; _colDragCur1 = newB; }
            else { _colDragCur1 = newA; _colDragCur2 = newB; }
            // пиксели на время тяги — колонки точно следуют за курсором; на отпускании — star из весов
            ContentGrid.ColumnDefinitions[0].Width = new GridLength(_colDragCur0, GridUnitType.Pixel);
            ContentGrid.ColumnDefinitions[2].Width = new GridLength(_colDragCur1, GridUnitType.Pixel);
            ContentGrid.ColumnDefinitions[4].Width = new GridLength(_colDragCur2, GridUnitType.Pixel);
            e.Handled = true;
        }

        private void ColResize_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_colDragging) return;
            EndColumnDrag(commit: true);
            e.Handled = true;
        }

        private void ColResize_LostCapture(object sender, MouseEventArgs e)
        {
            if (!_colDragging) return;
            EndColumnDrag(commit: true);
        }

        private void EndColumnDrag(bool commit)
        {
            if (!_colDragging) return;
            _colDragging = false;
            Mouse.OverrideCursor = null;
            if (Mouse.Captured is UIElement cap) cap.ReleaseMouseCapture();
            SetGripLine(ColResize1, ColResize1.IsMouseOver ? "AccentBrush" : "BorderBrush",
                ColResize1.IsMouseOver ? 0.9 : 0.45);
            SetGripLine(ColResize2, ColResize2.IsMouseOver ? "AccentBrush" : "BorderBrush",
                ColResize2.IsMouseOver ? 0.9 : 0.45);
            if (!commit) return;
            double total = _colDragCur0 + _colDragCur1 + _colDragCur2;
            if (total <= 0) return;
            bool moved = Math.Abs(_colDragCur0 - _colDragStart0) >= 0.01
                || Math.Abs(_colDragCur1 - _colDragStart1) >= 0.01
                || Math.Abs(_colDragCur2 - _colDragStart2) >= 0.01;
            if (moved)
            {
                _vm.SaveDashboardColumnWeights(_colDragCur0, _colDragCur1, _colDragCur2);
            }
            ApplyColumnWeightsFromConfig();
        }

        private void ResetColumnWidths()
        {
            _vm.SaveDashboardColumnWeights(1.25, 1.0, 1.0);
            ApplyColumnWeightsFromConfig();
        }

        private void ApplyColumnWeightsFromConfig()
        {
            if (_layoutMode != "wide" || ContentGrid.ColumnDefinitions.Count != 5) return;
            var w = _vm.DashboardColumnWeights;
            ContentGrid.ColumnDefinitions[0].Width = new GridLength(w[0], GridUnitType.Star);
            ContentGrid.ColumnDefinitions[2].Width = new GridLength(w[1], GridUnitType.Star);
            ContentGrid.ColumnDefinitions[4].Width = new GridLength(w[2], GridUnitType.Star);
        }

        /// <summary>Марджин контента compact-режима: правый = pad − резерв страничного скроллбара.
        /// Бар живёт в полосе отступа (pad 24 > ширина бара), кромка шапки/поиска/контента/статус-бара
        /// остаётся одной и при баре, и без; ширина контента (W − 2·pad) от бара не зависит —
        /// появление бара не делает рефлоу. Резерв меряется рантаймом (ActualWidth − ViewportWidth),
        /// а не константой: фактическая ширина бара зависит от темы/DPI.</summary>
        private Thickness CompactContentMargin(double pad)
        {
            double reserve = RootScroller.ActualWidth - RootScroller.ViewportWidth;
            if (reserve < 0.5) reserve = 0;
            return new Thickness(pad, 8, pad - reserve, 12);
        }

        /// <summary>Страничный бар появился/исчез (разворот секций, ресайз) — пересчитать
        /// компенсацию; без этого кромка поиска/шапки/статуса выпирала правее контента.</summary>
        private void RootScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_layoutMode != "narrow") return;
            if (_inSizeMove || _boundsLock || (_stretchActive && !_formLayingOut)) return; // тяга/запись/растягивание — кромку не трогаем

            var m = CompactContentMargin(24);
            if (Math.Abs(ContentGrid.Margin.Right - m.Right) > 0.25) ContentGrid.Margin = m;
        }

        /// <summary>Строка поиска: поиск и чипы запущенных — соседние колонки сетки (зазор 8,
        /// оверлей исключён); если поле сжалось бы ниже своего MinWidth (160 narrow / 420 wide)
        /// — чипы переносятся на строку под поиском (ВЛЕВО — решение владельца). Правый −8
        /// компенсирует хвостовой марджин последней пилюли — край чипа на кромке контента.
        /// Зовётся при раскладке и после ребилда чипов.</summary>
        private void UpdateSearchRowLayout()
        {
            if (_inSizeMove || (_stretchActive && !_formLayingOut)) return; // тяга/растягивание: без перекидываний через
                                     // порог — иначе правая колонка (чипы) «флопает» туда-сюда;
                                     // финальный проход на выходе расставит
            RunningList.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool wrap = SearchEnabled
                && UiHelper.ShouldWrapRunningChips(SearchBand.ActualWidth, RunningList.DesiredSize.Width,
                    currentlyWrapped: _searchWrapped, minField: SearchHost.MinWidth);
            if (wrap)
            {
                Grid.SetRow(RunningList, 1);
                Grid.SetColumn(RunningList, 0);
                Grid.SetColumnSpan(RunningList, 2);
                Grid.SetColumnSpan(SearchHost, 2);
                RunningList.Margin = new Thickness(0, 8, -8, 0);
            }
            else
            {
                Grid.SetRow(RunningList, 0);
                Grid.SetColumn(RunningList, 1);
                Grid.SetColumnSpan(RunningList, 1);
                Grid.SetColumnSpan(SearchHost, 1);
                RunningList.Margin = new Thickness(8, 0, -8, 0);
            }
            if (wrap != _searchWrapped)
            {
                _searchWrapped = wrap;
                AnimateWrapRowJump(); // плавный перенос чипов через порог (Launcher animation)
            }
        }

        private bool _searchWrapped;

        /// <summary>Перенос чипов на свою строку/обратно — скольжение220мс (как панели проекта),
        /// чтобы порог не «дёргал» строку при растягивании. Выкл «Launcher animation» — мгновенно.</summary>
        private void AnimateWrapRowJump()
        {
            if (!_vm.AnimationEnabled || !IsLoaded) return;
            var tt = new TranslateTransform();
            RunningList.RenderTransform = tt;
            tt.BeginAnimation(TranslateTransform.YProperty,
                new System.Windows.Media.Animation.DoubleAnimation(_searchWrapped ? -8 : 8, 0, TimeSpan.FromMilliseconds(220))
                { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
            RunningList.BeginAnimation(OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(220)));
        }

        // ---- Аккордеон компакт-режима (Narrow): секции свёрнуты в заголовки ----

        // сессионное состояние развёрнутости (в конфиг не пишется, живёт в пределах окна)
        private bool _accProjects, _accProfiles, _accRecent, _accRoles;

        /// <summary>Компакт-режим активен (Narrow): аккордеон секций и ужатые плитки.</summary>
        public bool AccordionMode => _layoutMode == "narrow";

        private void AccProjects_Click(object sender, RoutedEventArgs e) { _accProjects = !_accProjects; ApplyAccordion(); }
        private void AccProfiles_Click(object sender, RoutedEventArgs e) { _accProfiles = !_accProfiles; ApplyAccordion(); }
        private void AccRecent_Click(object sender, RoutedEventArgs e) { _accRecent = !_accRecent; ApplyAccordion(); }
        private void AccRoles_Click(object sender, RoutedEventArgs e) { _accRoles = !_accRoles; ApplyAccordion(); }

        /// <summary>
        /// Вид секций: narrow без поиска — аккордеон (заголовки со счётчиками, контент по свёртке);
        /// wide или поиск — штатный эталон/фильтр. Состояние свёртки сессионное.
        /// В wide ОБЯЗАТЕЛЕН откат narrow-переопределений: иначе свёрнутый аккордеон
        /// остаётся навсегда (блокер live-перехода Narrow→Wide).
        /// </summary>
        private bool _accApplying;

        private void ApplyAccordion()
        {
            if (_accApplying) return;
            _accApplying = true;
            try { ApplyAccordionCore(); }
            finally { _accApplying = false; }
        }

        private void ApplyAccordionCore()
        {
            bool narrow = _layoutMode == "narrow";
            bool search = !string.IsNullOrEmpty(SearchBox.Text.Trim());
            bool acc = narrow && !search;

            AccProjects.Visibility = Vis(acc);
            AccProfiles.Visibility = Vis(acc);
            AccRecent.Visibility = Vis(acc);
            AccRoles.Visibility = Vis(acc);

            if (acc)
            {
                // счётчики/контекст — по текущим данным; пустая секция — серый заголовок без счётчика
                AccProjects.Title = "PROJECTS";
                AccProjects.Subtitle = string.IsNullOrEmpty(_vm.SelectedBrowserRoot) ? "" : RootDisplayName(_vm.SelectedBrowserRoot);
                AccProjects.Count = ProjectFileTiles.Count;
                AccProjects.IsEmpty = ProjectFileTiles.Count == 0;
                AccProjects.IsExpanded = _accProjects;

                AccProfiles.Title = "PROFILES";
                AccProfiles.Subtitle = "";
                AccProfiles.Count = ProfileTiles.Count;
                AccProfiles.IsEmpty = ProfileTiles.Count == 0;
                AccProfiles.IsExpanded = _accProfiles;

                AccRecent.Title = "RECENT FILES";
                AccRecent.Subtitle = "";
                AccRecent.Count = RecentTiles.Count;
                AccRecent.IsEmpty = RecentTiles.Count == 0;
                AccRecent.IsExpanded = _accRecent;

                AccRoles.Title = "OCIO ROLES";
                AccRoles.Subtitle = "";
                AccRoles.Count = RoleRows.Count;
                AccRoles.IsEmpty = RoleRows.Count == 0;
                AccRoles.IsExpanded = _accRoles;
            }

            if (narrow && !search)
            {
                // якорь режима — Applications всегда развёрнута (страховка от залипания после фильтра)
                AppsHeader.Visibility = Visibility.Visible;
                AppsList.Visibility = Visibility.Visible;
                // обёртки «маркер+текст» гаснут: их место — Acc (одинокие маркеры-полоски не нужны)
                ProjectsTitleBlock.Visibility = Visibility.Collapsed;
                ProfilesSection.Visibility = Visibility.Collapsed;
                RecentTitleBlock.Visibility = Visibility.Collapsed;
                RolesHeader.Visibility = Visibility.Collapsed;

                ProjectsHeader.Visibility = Vis(_accProjects);
                RootsList.Visibility = Vis(_accProjects);
                ProjectFilesFrame.Visibility = _accProjects && ProjectFileTiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                ProjectsEmpty.Visibility = _accProjects && ProjectFileTiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                ProfilesHeader.Visibility = Vis(_accProfiles);
                ProfilesList.Visibility = _accProfiles && ProfileTiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                ProfilesEmpty.Visibility = _accProfiles && ProfileTiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                RecentHeader.Visibility = Vis(_accRecent);
                RecentFrame.Visibility = _accRecent && RecentTiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                RecentEmpty.Visibility = _accRecent && RecentTiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                RolesBody.Visibility = Vis(_accRoles);
                return;
            }

            // wide или поиск: откат narrow-переопределений — заголовки секций возвращаются,
            // контенту задаёт эталон (wide без поиска) либо фильтр (поиск)
            ProjectsTitleBlock.Visibility = Visibility.Visible;
            ProfilesSection.Visibility = Visibility.Visible;
            RecentTitleBlock.Visibility = Visibility.Visible;
            // роли не searchable — при поиске секция гаснет целиком (не оставляем пустой заголовок)
            RolesHeader.Visibility = search ? Visibility.Collapsed : Visibility.Visible;
            if (!search)
            {
                RestoreSectionHeaders(); // ВСЕ обёртки/колонтитулы: свёртка их гасила — вернуть
                UpdateSectionVisibility();
                AppsSection.Visibility = Visibility.Visible;
                RolesSection.Visibility = Visibility.Visible;
                RolesBody.Visibility = Visibility.Visible;
            }
        }

        /// <summary>Полный возврат заголовков/вспомогательных строк секций из свёртки narrow:
        /// без этого live-переход Narrow→Wide оставлял col2 без заголовка и висящие статусы.</summary>
        private void RestoreSectionHeaders()
        {
            AppsHeader.Visibility = Visibility.Visible;
            ProjectsHeader.Visibility = Visibility.Visible;
            ProfilesHeader.Visibility = Visibility.Visible;
            RecentHeader.Visibility = Visibility.Visible;
            RolesHeader.Visibility = Visibility.Visible;
            RootsList.Visibility = Visibility.Visible;
            ProjectsTitleBlock.Visibility = Visibility.Visible;
            ProfilesSection.Visibility = Visibility.Visible;
            RecentTitleBlock.Visibility = Visibility.Visible;
            // страховка на живых переходах: статус-бар и внешний скроллер не должны гаснуть
            StatusBarCtl.Visibility = Visibility.Visible;
            RootScroller.Visibility = Visibility.Visible;
        }

        private static Visibility Vis(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    }
}

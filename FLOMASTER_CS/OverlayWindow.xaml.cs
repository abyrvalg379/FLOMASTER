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
    /// <summary>
    /// Полноэкранный дашборд: конфиг-чипы, плитки приложений, проекты, профили,
    /// роли, последние файлы, аргументы и быстрые настройки. Открывается на мониторе
    /// лаунчера; перетаскивается за шапку и подстраивается под мониторы.
    /// Esc или повторный хоткей — закрыть.
    /// </summary>
    public partial class OverlayWindow : Window, INotifyPropertyChanged
    {

        private readonly MainViewModel _vm;
        private readonly Window? _owner;
        private readonly UiController? _ui;
        private readonly System.Windows.Forms.Screen? _preferredScreen;
        private System.Windows.Forms.Screen _screen = System.Windows.Forms.Screen.PrimaryScreen
            ?? System.Windows.Forms.Screen.AllScreens[0];

        private readonly System.Windows.Threading.DispatcherTimer _searchDebounce;

        // дебаунс сейва bounds компакта (LocationChanged/SizeChanged → конфиг через 400мс)
        private readonly System.Windows.Threading.DispatcherTimer _compactSaveDebounce = new()
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };

        // тяга мышью: layout-проход дашборда троттлингом (не чаще раза в интервал),
        // а не на каждый WM_SIZE — иначе per-event инвалидации дёргают контент
        private readonly System.Windows.Threading.DispatcherTimer _dragLayoutTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };

        private void ScheduleDragLayout()
        {
            if (_dragLayoutTimer.IsEnabled) return; // проход уже запланирован — не дублируем
            _dragLayoutTimer.Start();
        }

        // Переход ⇱/⇩: на время перехода «пружины» геометрии гаснут (_inFormSwitch):
        // snap к монитору и StateChanged не должны переписывать bounds ПОСЛЕ программной
        // записи — окно «прилипало» к краю экрана вторым положением.
        private bool _inFormSwitch;
        private string? _layoutModeOverride; // фикс режима контента на время перехода (expand — сразу wide)

        // Раскрытие/сворачивание ⇱/⇩ v4: живой контент + движущаяся прорезь окна.
        // Прежние заходы (масштаб, живой рефлоу, снапшоты, пустая полупрозрачная панель-призрак)
        // отвергнуты. Окно на время полёта стоит на ФИНАЛЬНОМ rect, поэтому поверхность не
        // перекомпозится и layout не дрожит: двигается только регион окна (SetWindowRgn), а
        // контент остаётся живым и чётким. Смена формы — короткий crossfade:
        //   expand:   компакт гаснет → окно прыгает на work area (скрытая подготовка wide-раскладки) →
        //             регион растёт от компакт-rect до полного, контент проявляется по ходу;
        //   collapse: регион сжимается к компакту, контент гаснет → окно на компакт, узкая
        //             раскладка → контент быстро проявляется.
        // Невложенная геометрия (окно сдвинуто/другой монитор) — мгновенный путь.
        private const double ExpandFadeOutMs = 90;
        private const double ExpandRevealMs = 340;
        private const double CollapseShrinkMs = 300;
        private const double CollapseFadeInMs = 110;

        private enum FormSwitchPhase { None, ExpandFadeOut, ExpandReveal, CollapseShrink, CollapseFadeIn }
        private FormSwitchPhase _formPhase;
        private long _formPhaseStartTicks;
        private double _formPhaseMs;
        private double _contentOpacity = 1.0;
        private bool _formLayingOut; // разрешить ApplyDashboardLayout во время скрытой подготовки
        private bool _stretchActive;
        private Rect _stretchSrc;
        private Rect _stretchDst;
        private IntPtr _stretchHandle;
        private double _stretchK = 1.0;
        private (bool Projects, bool Profiles, bool Recent, bool Roles)? _accSnapshot;
        // растущий токен перехода: фоновые разблокировщики завершённого перехода не должны
        // снять гейты нового (быстрый повторный клик ⇱/⇩)
        private int _formSwitchSeq;

        // компакт-виджет: то же окно, сжатое в полосу у правого края (аккордеон = narrow-режим)
        private bool _compact;

        // сессионное раскрытие групп версий PROJECTS; _searchFlat — поиск показывает группы плоско
        private readonly HashSet<string> _expandedVersions = new(StringComparer.OrdinalIgnoreCase);
        private bool _searchFlat;

        /// <summary>Компакт-форма активна (узкое окно у края); false — полноэкранный дашборд.</summary>
        public bool CompactMode => _compact;

        /// <summary>Иконка кнопки формы: ⇱ развернуть в дашборд (E740 FullScreen) / ⇩ сжать в компакт
        /// (E73F BackToWindow). Maximized/full-bleed — всегда ⇩: тоггл оттуда схлопывает.</summary>
        public string FormSwitchIcon =>
            (_compact && WindowState == WindowState.Normal) ? "" : "";

        /// <summary>Подсказка кнопки формы — следует за видимым состоянием (компакт ↔ полный вид).</summary>
        public string FormSwitchTooltip =>
            (_compact && WindowState == WindowState.Normal) ? "Expand to dashboard" : "Switch to compact widget";

        /// <summary>Resume-чип (прокси VM): видимость, подпись «Resume: Maya · file», иконка app.</summary>
        public bool ResumeVisible => _vm.ResumeVisible;
        public string ResumeLabel => _vm.ResumeLabel;
        public ImageSource? ResumeIcon { get; private set; }

        private void UpdateResumeIcon()
        {
            var preset = _vm.Presets.FirstOrDefault(p => p.Name == _vm.LastLaunchPresetName);
            ResumeIcon = preset == null ? null : ExtractIcon(preset.Exe, preset.IconPath);
            Raise(nameof(ResumeIcon));
        }

        // INPC окна: живые тексты (статус/апдейт/варнинги) приходят из VM через прокси
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        /// <param name="owner">Маленькое окно, если создано (старт с дашборда — null).</param>
        /// <param name="ui">Владелец окон — кнопка свапа дашборд↔виджет в шапке.</param>
        /// <param name="startCompact">Старт компакт-виджетом (новый мир); false — дашборд.</param>
        public OverlayWindow(MainViewModel viewModel, Window? owner, ProcessTracker tracker,
            System.Windows.Forms.Screen? preferredScreen = null, UiController? ui = null,
            bool startCompact = false)
        {
            InitializeComponent();
            _vm = viewModel;
            _tracker = tracker;
            _ui = ui;
            _owner = owner;
            _preferredScreen = preferredScreen;
            _compact = startCompact;
            DataContext = this;

            BuildAppAndProfileTiles();
            UpdateConfigChip();
            UpdateResumeIcon();
            RebuildProjectSortChips();
            RebuildRootChips();
            RebuildProjectFiles();
            RebuildRecentTiles();
            UpdateSectionVisibility();
            RunningList.Visibility = Visibility.Collapsed;
            RefreshRunningTiles();
            _tracker.Changed += RefreshRunningTiles;

            // Дашборд — полноценный UI: мутации из дашборда же перерисовывают плитки
            NotifyCollectionChangedEventHandler onPresets = (_, _) => QueueRefresh(RebuildAppTiles);
            _vm.Presets.CollectionChanged += onPresets;
            NotifyCollectionChangedEventHandler onOcioConfigs = (_, _) => UpdateConfigChip();
            _vm.OcioConfigs.CollectionChanged += onOcioConfigs;
            NotifyCollectionChangedEventHandler onProjectRoots = (_, _) => { QueueRefresh(RebuildRootChips); QueueRefresh(RebuildRecentTiles); };
            _vm.ProjectRoots.CollectionChanged += onProjectRoots;
            NotifyCollectionChangedEventHandler onPinnedProjectFiles = (_, _) => QueueRefresh(RebuildProjectFiles);
            _vm.PinnedProjectFiles.CollectionChanged += onPinnedProjectFiles;

            // история поиска: фокус в пустой поиск — дропдаун недавних запросов
            SearchBox.GotKeyboardFocus += (_, _) =>
            {
                if (SearchBox.Text.Length > 0 || !_vm.SearchHistoryList.Any()) return;
                var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, PlacementTarget = SearchBox };
                foreach (var item in _vm.SearchHistoryList.ToList())
                {
                    var mi = new MenuItem { Header = item };
                    mi.Click += (_, _) => { SearchBox.Text = item; SearchBox.CaretIndex = item.Length; };
                    menu.Items.Add(mi);
                }
                if (menu.Items.Count > 0) menu.IsOpen = true;
            };
            NotifyCollectionChangedEventHandler onProfiles = (_, _) => QueueRefresh(RebuildProfileTiles);
            _vm.Profiles.CollectionChanged += onProfiles;
            NotifyCollectionChangedEventHandler onRecentFiles = (_, _) => QueueRefresh(RebuildRecentTiles);
            _vm.RecentFiles.CollectionChanged += onRecentFiles;

            // статус-бар: настройка/журнал/трей — хозяин окна решает, что открывать.
            // ГРАБЛЯ (третий раз): DataContext дашборда = сам OverlayWindow (прокси), НЕ VM —
            // без явного DataContext биндинги статус-бара мертвы (пустые чипы/статус).
            StatusBarCtl.DataContext = _vm;
            StatusBarCtl.SettingsRequested += (_, _) => OpenSettings();
            StatusBarCtl.LogRequested += (_, _) => LogBtn_Click(this, new RoutedEventArgs());
            StatusBarCtl.TrayMinimizeRequested += (_, _) => Hide(); // иконка в трее остаётся

            // Живые тексты (статус, апдейт, варнинги) — прокси-свойства с INPC

            _vm.PropertyChanged += OnViewModelChanged;
            Closed += (_, _) =>
            {
                _tracker.Changed -= RefreshRunningTiles;
                _windowLifetime.Cancel();
                _windowLifetime.Dispose();
                StatusBarCtl.DataContext = null;
                _searchDebounce?.Stop();
                _dragLayoutTimer.Stop();
                _compactSaveDebounce.Stop();
                ++_browserScanGeneration;
                _vm.PropertyChanged -= OnViewModelChanged;
                _vm.Presets.CollectionChanged -= onPresets;
                _vm.OcioConfigs.CollectionChanged -= onOcioConfigs;
                _vm.ProjectRoots.CollectionChanged -= onProjectRoots;
                _vm.PinnedProjectFiles.CollectionChanged -= onPinnedProjectFiles;
                _vm.Profiles.CollectionChanged -= onProfiles;
                _vm.RecentFiles.CollectionChanged -= onRecentFiles;
            };

            PositionOnOwnerScreen();
            // тяга окна за край/шапку (modal size/move loop): snap и скольжение слотов гасим —
            // иначе окно «пружинит», а контент догоняет рамку 220мс-перезапусками каждый кадр
            SourceInitialized += (_, _) =>
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                System.Windows.Interop.HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
                // Win11: DWM скругляет углы ЛЮБОГО top-level окна, включая безрамочное.
                // Компакт в покое — ROUND; дашборд, ресайз и анимация — DONOTROUND (иначе
                // кроп по радиусу «дышит» кадрами и трясёт плитки — грабля 07.12).
                RefreshWindowCorners();
            };
            LocationChanged += (_, _) => { SnapToMonitorIfChanged(); ScheduleCompactSave(); };
            StateChanged += (_, _) =>
            {
                // кнопка формы следует за видимым состоянием (Maximized → ⇩ схлопнуть)
                Raise(nameof(FormSwitchIcon));
                Raise(nameof(FormSwitchTooltip));
                // maximize/minimize на лету убивает растягивание — не воюем с системным состоянием
                if (_stretchActive && WindowState != WindowState.Normal) CancelStretch();
                RefreshWindowCorners();
                if (_boundsLock || _inFormSwitch) return;
                // maximize — системная, не форма; его rect не канон компакта (сейвы — только Normal),
                // restore — назад в форму по сохранённым bounds
                if (WindowState == WindowState.Normal) ApplyFormBounds();
            };
            Closing += (_, _) => { CancelStretch(); TrySaveCompactBounds(); }; // bounds компакта переживают закрытие
            // ширина свободной полосы под панель обновления зависит от фактического размера окна;
            // там же — перестройка колонок по ширине (адаптив, APPEARANCE)
            SizeChanged += (_, _) =>
            {
                if (_inFormSwitch)
                {
                    // программный прыжок ⇱/⇩: SetWindowPos доставляет WM_SIZE СИНХРОННО —
                    // полный layout-проход здесь тормозил прыжок на сотни мс («полсекунды
                    // мигает компакт»). Режим/капы/марджины — FinishFormSwitch после прыжка.
                    return;
                }
                if (_inSizeMove)
                {
                    // тяга мышью: полный layout-проход — троттлингом (не чаще раза в80мс),
                    // не на каждый WM_SIZE: per-event инвалидации и есть дрожь контента.
                    // UI на время тяги скрыт (юзер: «при ресайзе вручную плитки тоже пусть
                    // исчезают») — скрыть по ФАКТУ изменения размера (чистый таск не гасит)
                    SetContentHidden(true);
                    ScheduleDragLayout();
                    return;
                }
                ComputeUpdatePanelLayout();
                ApplyDashboardLayout();
                ScheduleCompactSave();
            };
            Loaded += (_, _) => { ComputeUpdatePanelLayout(); ApplyDashboardLayout(); };
            // ресайз за край мышью — свой (регион вместо rect), системный ResizeBorderThickness=0
            PreviewMouseMove += Window_PreviewMouseMove;
            PreviewMouseDown += Window_PreviewMouseDown;
            PreviewMouseUp += Window_PreviewMouseUp;
            LostMouseCapture += (_, _) => { if (_edgeDrag) EndEdgeDrag(); };
            // панель обновления — член семьи шторок: появление с анимацией (биндинг видимости не трогаем)
            UpdatePanel.IsVisibleChanged += (_, e) =>
            {
                if (e.NewValue is true) AnimateDrawerIn(UpdatePanel, -80, 0, alreadyVisible: true); // выезд слева
            };

            // debounce поиска: 250 мс после последнего нажатия — без дрожи при быстром наборе
            _compactSaveDebounce.Tick += (_, _) => { _compactSaveDebounce.Stop(); TrySaveCompactBounds(); };
            _dragLayoutTimer.Tick += (_, _) =>
            {
                _dragLayoutTimer.Stop();
                ComputeUpdatePanelLayout();
                ApplyDashboardLayout();
                ScheduleCompactSave();
            };
            _searchDebounce = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(65)
            };
            _searchDebounce.Tick += (_, _) =>
            {
                _searchDebounce.Stop();
                // поиск ⇄ плоский вид групп версий: ребилд только на «переходе», не на каждый символ
                bool flat = SearchBox.Text.Trim().Length > 0;
                if (flat != _searchFlat) { _searchFlat = flat; RebuildProjectFiles(); }
                ApplySearchFilter(SearchBox.Text.Trim());
            };
            SearchBox.Focus();
        }

        // ---- Коллекции плиток/чипов ----

        public ObservableCollection<OverlayTile> AppTiles { get; } = new();
        public ObservableCollection<OverlayTile> ProfileTiles { get; } = new();
        public ObservableCollection<OverlayTile> RecentTiles { get; } = new();
        public ObservableCollection<OverlayTile> ProjectFileTiles { get; } = new();
        public ObservableCollection<OverlayTile> RunningTiles { get; } = new();
        public ObservableCollection<OverlayChip> RootChips { get; } = new();

        private readonly ProcessTracker _tracker;
        private readonly System.Threading.CancellationTokenSource _windowLifetime = new();
        private bool _restartPending;

    }

    /// <summary>Элемент списка пикера: колорспейс (или запись сброса в конфиг).</summary>
    public class RolePickerItem
    {
        public string Name { get; init; } = "";
        public string Family { get; init; } = "";
        public bool IsDefault { get; init; }
    }

    /// <summary>Семейство колорспейсов в дереве шторки ролей (кастомный сворачиваемый узел).</summary>
    public class RoleFamilyGroup : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _isExpanded;

        public string Family { get; init; } = "";
        public List<RolePickerItem> Items { get; } = new();

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new(nameof(IsExpanded)));
                PropertyChanged?.Invoke(this, new(nameof(ItemsVisibility)));
                PropertyChanged?.Invoke(this, new(nameof(Header)));
            }
        }

        public System.Windows.Visibility ItemsVisibility =>
            _isExpanded ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        public string Header => $"{(_isExpanded ? "▾" : "▸")} {Family} ({Items.Count})";

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }
}

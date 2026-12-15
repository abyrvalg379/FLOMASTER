using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
        /// <summary>Плитка: полезная нагрузка (Preset/Profile/строка-файл) + данные отображения.</summary>
        public class OverlayTile : INotifyPropertyChanged
        {
            private Visibility _tileVisibility = Visibility.Visible;

            public event PropertyChangedEventHandler? PropertyChanged;

            public string Title { get; set; } = "";
            public string Subtitle { get; set; } = "";

            /// <summary>Тултип плитки (null = без тултипа): подсказки по семейству DCC, см. MainViewModel.GetHintForApp.</summary>
            public string? Hint { get; set; }
            public ImageSource? Icon { get; set; }
            public string Monogram { get; set; } = "";
            public string Badge { get; set; } = "";
            public string Dir { get; set; } = "";
            public object? Payload { get; set; }

            /// <summary>Полный путь файла — тултип строк Recent/Projects (путь из строки убран).</summary>
            public string FullPath { get; set; } = "";

            /// <summary>Время открытия для строки Recent («HH:mm» сегодня / «dd.MM.yy» старше).</summary>
            public string TimeLabel { get; set; } = "";

            /// <summary>Закреплён ли файл (строки Projects): булавка подсвечена акцентом.</summary>
            public bool IsPinned { get; set; }

            /// <summary>Мета строки Projects («12.4 MB · 03.12»); пусто — файла нет или мета выключена.</summary>
            public string Meta { get; set; } = "";

            /// <summary>Имя файла без хвоста версии (Run до _vNNN); при выкл подсветки — имя целиком.</summary>
            public string NameHead { get; set; } = "";

            /// <summary>Хвост _vNNN акцентом (Run); пусто — версии нет или подсветка выключена.</summary>
            public string NameVersion { get; set; } = "";

            /// <summary>Расширение файла (Run после хвоста версии).</summary>
            public string NameExt { get; set; } = "";

            /// <summary>Чип-группа запущенных инстансов («NukeX ×3»): клик раскрывает.</summary>
            public bool IsGroupHeader { get; set; }

            /// <summary>Чип «свернуть группу» при раскрытом состоянии.</summary>
            public bool IsCollapseChip { get; set; }

            /// <summary>Ключ группы версий (_vNNN-семейство); null — одиночный файл.</summary>
            public string? GroupKey { get; set; }

            /// <summary>Счётчик скрытых версий («(+11)»); пусто — не группа.</summary>
            public string GroupLabel { get; set; } = "";

            /// <summary>Строка-группа: основная (последняя/запиненная) версия.</summary>
            public bool IsGroupMain { get; set; }

            /// <summary>Строка-версия внутри раскрытой группы (лёгкий отступ).</summary>
            public bool IsGroupMember { get; set; }

            /// <summary>Группа раскрыта (chevron вниз). INPC — тоггл меняет иконку без ребилда.</summary>
            public bool IsGroupExpanded
            {
                get => _groupExpanded;
                set
                {
                    _groupExpanded = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsGroupExpanded)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GroupChevron)));
                }
            }
            private bool _groupExpanded;

            /// <summary>Глиф chevron группы: свёрнута — вниз (E70D), раскрыта — вверх (E70E).</summary>
            public string GroupChevron => IsGroupExpanded ? "" : "";

            /// <summary>Цветная точка проекта (по корню) — детерминированный hue из UiHelper.RootBrush.</summary>
            public Brush? ProjectDot { get; set; }

            /// <summary>Видимость плитки при поиске (INPC — без пересборки контейнеров, без дрожи).</summary>
            public Visibility TileVisibility
            {
                get => _tileVisibility;
                set { _tileVisibility = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TileVisibility))); }
            }
        }

        /// <summary>Чип выбора (конфиг/корень проектов).</summary>
        public class OverlayChip
        {
            public string Name { get; set; } = "";
            public string Path { get; set; } = "";
            public bool IsSelected { get; set; }

            /// <summary>На корне назначен OCIO-оверрайд — акцентная точка на чипе.</summary>
            public bool HasOcioOverride { get; set; }

            /// <summary>Тултип чипа (null = без тултипа). Заполняет построитель чипов.</summary>
            public string? Hint { get; set; }
        }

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
        public OverlayWindow(MainViewModel viewModel, Window? owner,
            System.Windows.Forms.Screen? preferredScreen = null, UiController? ui = null,
            bool startCompact = false)
        {
            InitializeComponent();
            _vm = viewModel;
            _ui = ui;
            _owner = owner;
            _preferredScreen = preferredScreen;
            _compact = startCompact;
            DataContext = this;

            BuildAppAndProfileTiles();
            UpdateConfigChip();
            UpdateResumeIcon();
            RebuildRootChips();
            RebuildProjectSortChips();
            RebuildProjectFiles();
            RebuildRecentTiles();
            UpdateSectionVisibility();
            RefreshRunningTiles();
            Closed += (_, _) => DisposeTrackedProcesses();

            // Дашборд — полноценный UI: мутации из дашборда же перерисовывают плитки
            _vm.Presets.CollectionChanged += (_, _) => RebuildAppTiles();
            _vm.OcioConfigs.CollectionChanged += (_, _) => UpdateConfigChip();
            _vm.ProjectRoots.CollectionChanged += (_, _) => { RebuildRootChips(); RebuildProjectFiles(); };
            _vm.PinnedProjectFiles.CollectionChanged += (_, _) => RebuildProjectFiles();

            // панель запущенных: процессы закрываются асинхронно — раз в 5с тихий рефреш
            var runningTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            runningTimer.Tick += (_, _) => RefreshRunningTiles();
            runningTimer.Start();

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
            _vm.Profiles.CollectionChanged += (_, _) => RebuildProfileTiles();
            _vm.RecentFiles.CollectionChanged += (_, _) => RebuildRecentTiles();

            // статус-бар: настройка/журнал/трей — хозяин окна решает, что открывать.
            // ГРАБЛЯ (третий раз): DataContext дашборда = сам OverlayWindow (прокси), НЕ VM —
            // без явного DataContext биндинги статус-бара мертвы (пустые чипы/статус).
            StatusBarCtl.DataContext = _vm;
            StatusBarCtl.SettingsRequested += (_, _) => OpenSettings();
            StatusBarCtl.LogRequested += (_, _) => LogBtn_Click(this, new RoutedEventArgs());
            StatusBarCtl.TrayMinimizeRequested += (_, _) => Hide(); // иконка в трее остаётся

            // Живые тексты (статус, апдейт, варнинги) — прокси-свойства с INPC
            _vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.StatusText)) Raise(nameof(StatusText));
                else if (e.PropertyName == nameof(MainViewModel.Hotkey) || e.PropertyName == nameof(MainViewModel.HotkeyRecording))
                    Raise(nameof(HotkeyButtonLabel)); // текст кнопки-рекордера следует за сочетанием/режимом
                else if (e.PropertyName == nameof(MainViewModel.UpdateInfoText)) Raise(nameof(UpdateInfoText));
                else if (e.PropertyName == nameof(MainViewModel.UpdateReady)) Raise(nameof(UpdateReady));
                else if (e.PropertyName == nameof(MainViewModel.UpdateActive)) Raise(nameof(UpdateActive));
                else if (e.PropertyName == nameof(MainViewModel.UpdateProgress)) Raise(nameof(UpdateProgress));
                else if (e.PropertyName == nameof(MainViewModel.UpdateProgressIndeterminate)) Raise(nameof(UpdateProgressIndeterminate));
                else if (e.PropertyName == nameof(MainViewModel.UpdateNotes)) Raise(nameof(UpdateNotes));
                else if (e.PropertyName == nameof(MainViewModel.HasUpdateNotes)) Raise(nameof(HasUpdateNotes));
                else if (e.PropertyName == nameof(MainViewModel.UpdateHtmlUrl)) Raise(nameof(UpdateHtmlUrl));
                else if (e.PropertyName == nameof(MainViewModel.SyncPendingVisible)) Raise(nameof(SyncPendingVisible));
                else if (e.PropertyName == nameof(MainViewModel.SyncPendingText)) Raise(nameof(SyncPendingText));
                else if (e.PropertyName == nameof(MainViewModel.UpdateNotesVisible))
                {
                    Raise(nameof(UpdateNotesVisible));
                    Raise(nameof(UpdatePanelVisible));
                    Raise(nameof(BannerNotesVisible));
                    if (_vm.UpdateNotesVisible)
                    {
                        // панель — член клуба шторок: взаимное исключение
                        LogDrawer.Visibility = Visibility.Collapsed;
                        RoleDrawer.Visibility = Visibility.Collapsed;
                    }
                }
                else if (e.PropertyName == nameof(MainViewModel.OcioWarningsText)) Raise(nameof(OcioWarningsText));
                else if (e.PropertyName == nameof(MainViewModel.NoOcioActive)) Raise(nameof(NoOcioActive));
                else if (e.PropertyName == nameof(MainViewModel.EnLayoutEnabled)) Raise(nameof(EnLayoutEnabled));
                else if (e.PropertyName == nameof(MainViewModel.SearchEnabled)) Raise(nameof(SearchEnabled));
                else if (e.PropertyName == nameof(MainViewModel.ResumeVisible)) Raise(nameof(ResumeVisible));
                else if (e.PropertyName == nameof(MainViewModel.ResumeLabel))
                {
                    Raise(nameof(ResumeLabel));
                    UpdateResumeIcon();
                }
                else if (e.PropertyName == nameof(MainViewModel.ProjectRootOcio)
                      || e.PropertyName == nameof(MainViewModel.ProjectRootEnv)) RebuildRootChips();
                else if (e.PropertyName == nameof(MainViewModel.SelectedOcio)) UpdateConfigChip(); // выбор мог смениться вне чипа (профиль, старт)
                else if (e.PropertyName is nameof(MainViewModel.ProjectFileDetailsEnabled)
                    or nameof(MainViewModel.HighlightFileVersionEnabled))
                {
                    // мета/подсветка — без пересоздания окна, строки перестраиваются на месте
                    RebuildProjectFiles();
                    RebuildRecentTiles();
                }
                else if (e.PropertyName == nameof(MainViewModel.AdaptiveLayoutEnabled)) ApplyDashboardLayout();
                else if (e.PropertyName == nameof(MainViewModel.CompactMarginVertical)
                    || e.PropertyName == nameof(MainViewModel.CompactMarginRight))
                {
                    // на лету: компакт отъезжает от края; новая геометрия — и в конфиг
                    if (_compact) { ApplyCompactBounds(Width); TrySaveCompactBounds(); }
                }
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
                Interval = TimeSpan.FromMilliseconds(250)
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

        /// <summary>Найденные процессы DCC: живут до следующего скана, закрываем хэндлы.</summary>
        private readonly List<Process> _trackedProcesses = new();

        // ---- Прокси к ViewModel (DataContext оверлея — сам оверлей) ----

        public ObservableCollection<OcioRoleRow> RoleRows => _vm.OcioRoleRows;
        public ICommand ResetRolesCommand => _vm.ResetRolesCommand;
        public ObservableCollection<string> Themes => _vm.Themes;

        public string SelectedTheme
        {
            get => _vm.SelectedTheme;
            set => _vm.SelectedTheme = value;
        }

        public bool TopMostEnabled
        {
            get => _vm.TopMostEnabled;
            set => _vm.TopMostEnabled = value;
        }

        public bool HotkeyEnabled
        {
            get => _vm.HotkeyEnabled;
            set => _vm.HotkeyEnabled = value;
        }

        public bool HotkeyOpensDashboard
        {
            get => _vm.HotkeyOpensDashboard;
            set => _vm.HotkeyOpensDashboard = value;
        }

        /// <summary>Текст кнопки-рекордера сочетания: текущее сочетание или «Press keys…».</summary>
        public string HotkeyButtonLabel => _vm.HotkeyButtonLabel;
        public ICommand ToggleHotkeyRecordCommand => _vm.ToggleHotkeyRecordCommand;

        /// <summary>Оверлей поверх всех окон (наследует настройку лаунчера).</summary>
        public bool OverlayTopmost
        {
            get => _vm.OverlayTopmost;
            set => _vm.OverlayTopmost = value;
        }

        // ---- Прокси: полный функционал лаунчера в дашборде (команды живут в VM) ----

        public string VersionLabel => _vm.VersionLabel;
        public string OcioWarningsText => _vm.OcioWarningsText;
        public bool NoOcioActive => _vm.NoOcioActive;
        public string StatusText => _vm.StatusText;
        public string UpdateInfoText => _vm.UpdateInfoText;
        public bool UpdateReady => _vm.UpdateReady;
        public bool UpdateActive => _vm.UpdateActive;
        public double UpdateProgress => _vm.UpdateProgress;
        public bool UpdateProgressIndeterminate => _vm.UpdateProgressIndeterminate;
        public string UpdateNotes => _vm.UpdateNotes;
        public bool HasUpdateNotes => _vm.HasUpdateNotes;
        public string? UpdateHtmlUrl => _vm.UpdateHtmlUrl;
        public bool UpdateNotesVisible => _vm.UpdateNotesVisible;
        public ICommand ToggleNotesCommand => _vm.ToggleNotesCommand;
        public ICommand OpenFullNotesCommand => _vm.OpenFullNotesCommand;

        // ---- Папка-синк: чип импорта в MAINTENANCE ----

        public bool SyncPendingVisible => _vm.SyncPendingVisible;
        public string SyncPendingText => _vm.SyncPendingText;
        public ICommand SyncImportCommand => _vm.SyncImportCommand;
        public ICommand SetSyncFolderCommand => _vm.SetSyncFolderCommand;

        // ---- Панель обновления: занимает свободную полосу слева от центрированного грида ----

        /// <summary>Ширина полосы слева от грида (MaxWidth=1780, по центру). 0 — окно уже 1852.</summary>
        private double _stripWidth;

        private void ComputeUpdatePanelLayout()
        {
            double inner = Math.Max(0, ActualWidth - 72); // Margin 36+36 контентного грида
            double gridLeft = (ActualWidth - Math.Min(1780, inner)) / 2;
            _stripWidth = Math.Max(0, gridLeft - 36 - 12); // левый отступ панели + зазор до грида
            UpdatePanel.Width = _stripWidth > 0 ? _stripWidth : double.NaN;
            Raise(nameof(UpdatePanelVisible));
            Raise(nameof(BannerNotesVisible));
        }

        /// <summary>Панель: заметки открыты, апдейт активен и полоса достаточна —
        /// иначе панель налезла бы на колонки (узкое окно = фолбэк в баннер).</summary>
        public bool UpdatePanelVisible => _vm.UpdateNotesVisible && _vm.UpdateActive && _stripWidth >= 260;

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
            if (_accApplying) return; // ребилды зовут его сами — без петли через UpdateSectionVisibility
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
                UpdateSectionVisibility(); // эталон по наличию данных (guard гасит рекурсию ребилдов)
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

        /// <summary>Фолбэк: на узком окне заметки раскрываются внутри баннера.</summary>
        public bool BannerNotesVisible => _vm.UpdateNotesVisible && !UpdatePanelVisible;

        public ObservableCollection<OcioConfig> OcioConfigs => _vm.OcioConfigs;

        public OcioConfig DefaultOcio
        {
            get => _vm.DefaultOcio;
            set => _vm.DefaultOcio = value;
        }

        public bool CheckUpdatesEnabled
        {
            get => _vm.CheckUpdatesEnabled;
            set => _vm.CheckUpdatesEnabled = value;
        }

        public bool AutoStartEnabled
        {
            get => _vm.AutoStartEnabled;
            set => _vm.AutoStartEnabled = value;
        }

        public bool AnimationEnabled
        {
            get => _vm.AnimationEnabled;
            set => _vm.AnimationEnabled = value;
        }

        /// <summary>Рулька: приложение стартует с дашборда (false — маленькое окно).</summary>
        public bool StartupDashboard
        {
            get => _vm.StartupDashboard;
            set => _vm.StartupDashboard = value;
        }

        /// <summary>Авто EN-раскладка для DCC: без прокси галка BEHAVIOUR мёртвая — клики не доходят до VM
        /// (та же ловушка DataContext-прокси, что с HotkeyOpensDashboard в 2.6.0).</summary>
        public bool EnLayoutEnabled
        {
            get => _vm.EnLayoutEnabled;
            set => _vm.EnLayoutEnabled = value;
        }

        /// <summary>Поиск вкл/выкл: прокси для биндинга SearchBox в дашборде (DataContext окна — прокси, не VM).</summary>
        public bool SearchEnabled
        {
            get => _vm.SearchEnabled;
            set => _vm.SearchEnabled = value;
        }

        public ICommand AddPresetCommand => _vm.AddPresetCommand;
        public ICommand AddOcioCommand => _vm.AddOcioCommand;
        public ICommand RemoveOcioCommand => _vm.RemoveOcioCommand;
        public ICommand RescanCommand => _vm.RescanCommand;
        public ICommand SaveProfileCommand => _vm.SaveProfileCommand;
        public ICommand DeleteProfileCommand => _vm.DeleteProfileCommand;
        public ICommand AddProjectRootCommand => _vm.AddProjectRootCommand;
        public ICommand RemoveProjectRootCommand => _vm.RemoveProjectRootCommand;
        public ICommand ClearRecentCommand => _vm.ClearRecentCommand;
        public ICommand AddScanPathCommand => _vm.AddScanPathCommand;
        public ICommand ExportSettingsCommand => _vm.ExportSettingsCommand;
        public ICommand ImportSettingsCommand => _vm.ImportSettingsCommand;
        public ICommand CreateShortcutCommand => _vm.CreateShortcutCommand;
        public ICommand CreateDesktopShortcutCommand => _vm.CreateDesktopShortcutCommand;
        public ICommand UpdateCommand => _vm.UpdateCommand;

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
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;
        private const int SW_RESTORE = 9;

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

        // ---- Построение плиток ----

        private void BuildAppAndProfileTiles()
        {
            RebuildAppTiles();
            RebuildProfileTiles();
        }

        private void RebuildAppTiles()
        {
            AppTiles.Clear();
            foreach (var preset in _vm.Presets)
            {
                // версия — в подзаголовок, только если её нет в заголовке (иначе дубль)
                var ver = Services.DccScanner.NameHasVersion(preset.Name)
                    ? null
                    : Services.DccScanner.GetAppVersionLabel(preset.Exe);
                // режим (NukeX: --nukex) — бейдж на плитке, не в подписи
                var badge = string.IsNullOrWhiteSpace(preset.Args) ? ""
                    : preset.Args.Trim() == "--nukex" ? "X MODE" : preset.Args.Trim().ToUpperInvariant();
                AppTiles.Add(new OverlayTile
                {
                    Title = preset.Name,
                    Badge = badge,
                    Subtitle = SafeFileName(preset.Exe) +
                               (ver == null ? "" : $" · {ver}"),
                    Icon = ExtractIcon(preset.Exe, preset.IconPath),
                    Hint = MainViewModel.GetHintForApp(preset.Name.ToLowerInvariant()),
                    Payload = preset
                });
            }
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        private void RebuildProfileTiles()
        {
            ProfileTiles.Clear();
            foreach (var profile in _vm.Profiles)
            {
                var letter = string.IsNullOrWhiteSpace(profile.Name)
                    ? "?"
                    : profile.Name.Trim().ToUpperInvariant()[0].ToString();
                ProfileTiles.Add(new OverlayTile
                {
                    Title = profile.Name,
                    Subtitle = $"{profile.PresetName} · {profile.OcioName}",
                    Monogram = letter,
                    Hint = ProfileHint(profile),
                    Payload = profile
                });
            }
            ProfilesList.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ProfilesEmpty.Visibility = _vm.Profiles.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            ProfilesSection.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        /// <summary>Иконка пресета: родная .ico (IconPath, напр. NukeXApp.ico) либо иконка exe
        /// (System.Drawing 32x32 -> ImageSource). Не удалось — null, плитка без иконки.</summary>
        private static ImageSource? ExtractIcon(string? exePath, string? iconPath = null)
        {
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                try
                {
                    using var ico = new System.Drawing.Icon(iconPath, 32, 32);
                    var fromIco = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        ico.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    fromIco.Freeze();
                    return fromIco;
                }
                catch { /* битая .ico — падаем на иконку exe */ }
            }

            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (icon == null) return null;
                var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            catch { return null; }
        }

        // ---- Чипы конфигов ----

        /// <summary>Чип COLOR CONFIG: имя текущего конфига; клик открывает тёмное меню выбора
        /// (No OCIO + все конфиги, встроенные помечены). Заменяет нагромождение чипов.</summary>
        private void UpdateConfigChip()
        {
            OcioConfigChipName.Text = _vm.CurrentOcioName;
            var cfg = _vm.SelectedOcio;
            OcioConfigChip.ToolTip = cfg == null ? null
                : cfg.IsNoOcio ? "No OCIO — application default color management"
                : cfg.BuiltIn ? "Built-in — ships with FLOMASTER"
                : cfg.Path;
        }

        private void OcioConfigChip_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, PlacementTarget = OcioConfigChip };
            var noOcio = new MenuItem { Header = Services.ConfigManager.NoOcioName, IsChecked = _vm.SelectedOcio?.IsNoOcio == true };
            noOcio.Click += (_, _) => _vm.SelectedOcio = OcioConfigs.FirstOrDefault(c => c.IsNoOcio);
            menu.Items.Add(noOcio);
            foreach (var cfg in _vm.OcioConfigs.Where(c => !c.IsNoOcio))
            {
                var header = cfg.BuiltIn ? $"{cfg.Name}   (built-in)" : cfg.Name;
                var item = new MenuItem { Header = header, IsChecked = ReferenceEquals(cfg, _vm.SelectedOcio) };
                item.Click += (_, _) => _vm.SelectedOcio = cfg;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        // ---- Проекты: корни + файлы ----

        private void RebuildRootChips()
        {
            RootChips.Clear();
            foreach (var root in _vm.ProjectRoots)
            {
                var overrideName = _vm.GetProjectRootOcio(root);
                var envText = _vm.GetProjectRootEnv(root);
                var hasEnv = !string.IsNullOrWhiteSpace(envText);
                var hint = new System.Text.StringBuilder();
                if (overrideName != null) hint.Append($"OCIO: {overrideName} (overridden)\n");
                if (hasEnv) hint.Append($"env: {LaunchService.ParseEnv(envText).Count} vars\n");
                hint.Append(root);
                RootChips.Add(new OverlayChip
                {
                    Name = RootDisplayName(root),
                    Path = root,
                    IsSelected = root == _vm.SelectedBrowserRoot,
                    HasOcioOverride = overrideName != null || hasEnv, // маркер-точка: OCIO-оверрайд ИЛИ env
                    Hint = hint.ToString()
                });
            }
            ProjectsSection.Visibility = RootChips.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RebuildProjectFiles()
        {
            ProjectFileTiles.Clear();
            var root = _vm.SelectedBrowserRoot;
            if (string.IsNullOrEmpty(root)) return;

            var files = UiHelper.PinnedFirst(_vm.GetProjectFiles(root), _vm.PinnedProjectFiles);
            // в поиске группы плоские (как раньше — каждая версия своей строкой)
            bool flat = SearchBox.Text.Trim().Length > 0;

            // группы версий: стем без _vNNN + расширение; только семейства из ≥2 файлов
            var byKey = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (!flat)
            {
                foreach (var f in files)
                {
                    var k = UiHelper.VersionGroupKey(Path.GetFileName(f));
                    if (k == null) continue;
                    if (!byKey.TryGetValue(k, out var list)) byKey[k] = list = new List<string>();
                    list.Add(f);
                }
            }

            // позиция группы = позиция её основной версии (запиненная — основная и едет
            // вверх PinnedFirst'ом; иначе — максимальный номер _vNNN, не дата)
            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                var key = flat ? null : UiHelper.VersionGroupKey(Path.GetFileName(f));
                if (key != null && byKey[key].Count >= 2)
                {
                    if (!emitted.Add(key)) continue; // члены размещаются под основной строкой
                    var members = byKey[key];
                    var main = members.FirstOrDefault(m => _vm.PinnedProjectFiles.Contains(m))
                        ?? members.OrderByDescending(m => UiHelper.VersionNumber(Path.GetFileName(m))).First();
                    var others = members.Where(m => !string.Equals(m, main, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(m => UiHelper.VersionNumber(Path.GetFileName(m)))
                        .ToList();
                    bool exp = _expandedVersions.Contains(key);
                    ProjectFileTiles.Add(BuildProjectTile(main, key, $"(+{others.Count})", isGroupMain: true, isMember: false, expanded: exp));
                    foreach (var o in others)
                        ProjectFileTiles.Add(BuildProjectTile(o, key, "", isGroupMain: false, isMember: true, expanded: exp));
                    continue;
                }
                ProjectFileTiles.Add(BuildProjectTile(f, null, "", isGroupMain: false, isMember: false, expanded: false));
            }
            ProjectFilesFrame.Visibility = ProjectFileTiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            ProjectsEmpty.Visibility = ProjectFileTiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        private OverlayTile BuildProjectTile(string f, string? groupKey, string groupLabel,
            bool isGroupMain, bool isMember, bool expanded)
        {
            var tile = new OverlayTile
            {
                Title = Path.GetFileName(f),
                FullPath = f,
                Hint = f, // полный путь — в тултипе, из строки убран
                Badge = Path.GetExtension(f).TrimStart('.').ToLowerInvariant(),
                IsPinned = _vm.PinnedProjectFiles.Contains(f),
                Payload = f,
                GroupKey = groupKey,
                GroupLabel = groupLabel,
                IsGroupMain = isGroupMain,
                IsGroupMember = isMember,
                IsGroupExpanded = expanded
            };
            FillNameParts(tile, f);
            tile.Meta = _vm.ProjectFileDetailsEnabled ? BuildFileMeta(f) : "";
            // член группы скрыт, пока группа свёрнута; поиск и так раскрывает (плоский режим)
            if (isMember && !expanded) tile.TileVisibility = Visibility.Collapsed;
            return tile;
        }

        /// <summary>Пин файла: e.Handled — клик не всплывает в кнопку-строку (иначе открытие файла);
        /// прямой вызов VM вместо Command — биндинг через DataContext-прокси не резолвился.</summary>
        private void TogglePin_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not FrameworkElement { DataContext: OverlayTile { Payload: string file } }) return;
            _vm.TogglePinProjectFile(file);
        }

        /// <summary>Клик по (+N)/chevron: раскрыть/свернуть группу версий инлайн (сессионно).</summary>
        private void VersionGroupToggle_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true; // не проваливается в кнопку-строку (открытие файла)
            if (sender is not FrameworkElement { DataContext: OverlayTile { GroupKey: not null } tile }) return;
            var key = tile.GroupKey!;
            if (!_expandedVersions.Add(key)) _expandedVersions.Remove(key);
            bool exp = _expandedVersions.Contains(key);
            foreach (var t in ProjectFileTiles.Where(t => t.GroupKey == key))
            {
                t.IsGroupExpanded = exp;
                if (t.IsGroupMember) t.TileVisibility = exp ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        /// <summary>Тултип плитки профиля: подсказка семейства + счётчик env («+3 env»).</summary>
        private static string ProfileHint(Profile profile)
        {
            var hint = MainViewModel.GetHintForApp(profile.PresetName.ToLowerInvariant()) ?? "";
            var envCount = LaunchService.ParseEnv(profile.Env ?? "").Count;
            var env = envCount > 0 ? $"+{envCount} env" : "";
            return hint == "" ? env : (env == "" ? hint : $"{hint}\n{env}");
        }

        /// <summary>Resume-чип: восстановить связку последнего запуска и стартовать.</summary>
        private void ResumeChip_Click(object sender, RoutedEventArgs e)
        {
            _vm.ResumeLastLaunch();
            Close();
        }

        /// <summary>Меню корня: подменю Color config строится по актуальным конфигам на открытии.</summary>
        private void RootChipMenu_Opened(object sender, RoutedEventArgs e)
        {
            if (sender is not ContextMenu menu || menu.DataContext is not OverlayChip chip) return;
            foreach (var item in menu.Items)
                if (item is MenuItem { Header: string h } mi && h.StartsWith("Color config"))
                { BuildOcioOverrideMenu(mi, chip); break; }
        }

        private void BuildOcioOverrideMenu(MenuItem mi, OverlayChip chip)
        {
            mi.Items.Clear();
            var current = _vm.GetProjectRootOcio(chip.Path);
            var none = new MenuItem { Header = "(no override)", IsCheckable = true, IsChecked = current == null };
            none.Click += (_, _) => { _vm.SetProjectRootOcio(chip.Path, null); RebuildRootChips(); };
            mi.Items.Add(none);
            foreach (var cfg in _vm.OcioConfigs)
            {
                var name = cfg.Name;
                var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = current == name };
                item.Click += (_, _) => { _vm.SetProjectRootOcio(chip.Path, name); RebuildRootChips(); };
                mi.Items.Add(item);
            }
        }

        /// <summary>Env-контекст корня (shot-контекст): диалог с таблицей KEY/VALUE.</summary>
        private void RootEnv_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not OverlayChip chip) return;
            var dlg = new Dialogs.ProjectEnvDialog(_vm, chip.Path) { Owner = this };
            dlg.ShowDialog(); // сохранение — внутри диалога через SetProjectRootEnv
            RebuildRootChips();
        }

        /// <summary>«Open» в контекст-меню строки файла — тот же путь, что клик по строке
        /// (DataContext MenuItem = OverlayTile, Tile_Click разбирает Payload).</summary>
        private void FileOpen_Menu(object sender, RoutedEventArgs e) => Tile_Click(sender, e);

        /// <summary>Части имени для рендера Runs: base + акцентный _vNNN + расширение.
        /// Подсветка выключена — имя целиком одним Run'ом, без хвоста.</summary>
        private void FillNameParts(OverlayTile tile, string path)
        {
            var name = Path.GetFileName(path);
            if (!_vm.HighlightFileVersionEnabled)
            {
                tile.NameHead = name;
                tile.NameVersion = "";
                tile.NameExt = "";
                return;
            }
            // подсветка версионного сегмента ГДЕ УГОДНО в имени (не только хвостом):
            // ovfx_w03_roto_v008_mkovalev.nk → «ovfx_w03_roto» + акцент «_v008» + «_mkovalev.nk»
            var runs = UiHelper.SplitVersionRuns(name);
            if (runs == null)
            {
                tile.NameHead = name;
                tile.NameVersion = "";
                tile.NameExt = "";
                return;
            }
            tile.NameHead = runs.Value.Head;
            tile.NameVersion = runs.Value.Version;
            tile.NameExt = runs.Value.Tail;
        }

        /// <summary>Мета строки Projects («12.4 MB · 03.12»); файла нет — пусто, без исключений.</summary>
        private static string BuildFileMeta(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                return !fi.Exists ? "" : $"{UiHelper.FormatSize(fi.Length)} · {UiHelper.FileDateLabel(fi.LastWriteTime)}";
            }
            catch { return ""; }
        }

        // ---- Сортировка проектов: A–Z / Date / Apps ----

        public ObservableCollection<OverlayChip> ProjectSortChips { get; } = new();

        private static readonly (string Key, string Label)[] ProjectSortModes =
        {
            ("name", "A\u2013Z"),
            ("date", "Date"),
            ("app", "Apps")
        };

        private void RebuildProjectSortChips()
        {
            ProjectSortChips.Clear();
            foreach (var (key, label) in ProjectSortModes)
                ProjectSortChips.Add(new OverlayChip
                {
                    Name = label,
                    Path = key,
                    IsSelected = _vm.ProjectSort == key,
                    Hint = key == "app" ? "Click again to cycle app groups" : "Sort projects"
                });
        }

        private void ProjectSortChip_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is string mode)
            {
                // повторный клик по активному Apps — цикл семейств, а не no-op
                if (mode == "app" && _vm.ProjectSort == "app") _vm.CycleAppSort();
                else _vm.ProjectSort = mode;
                RebuildProjectSortChips();
                RebuildProjectFiles();
            }
        }

        // ---- Recent ----

        private void RebuildRecentTiles()
        {
            RecentTiles.Clear();
            foreach (var entry in _vm.RecentFiles)
            {
                var file = entry.Path;
                var root = _vm.ProjectRoots.FirstOrDefault(r =>
                    file.StartsWith(r, StringComparison.OrdinalIgnoreCase));
                var tile = new OverlayTile
                {
                    Title = Path.GetFileName(file),
                    FullPath = file,
                    Hint = file, // полный путь — тултип (Dir-подпись убрана)
                    Badge = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(),
                    TimeLabel = UiHelper.TimeLabel(entry.LastOpened),
                    ProjectDot = root == null ? null : UiHelper.RootBrush(root),
                    Payload = file
                };
                FillNameParts(tile, file);
                RecentTiles.Add(tile);
            }
            RecentFrame.Visibility = RecentTiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            RecentSection.Visibility = RecentTiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            RecentEmpty.Visibility = RecentTiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ReapplySearchFilter(); // «перестроил → перепримени»: активный фильтр не теряем
            ApplyAccordion(); // видимость секций — за аккордеоном: ребилд не должен раскрывать свёрнутое
        }

        private void UpdateSectionVisibility()
        {
            RebuildRootChips();
            RebuildProjectFiles();
            RebuildRecentTiles();
            ProfilesList.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ProfilesEmpty.Visibility = _vm.Profiles.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            ProfilesSection.Visibility = _vm.Profiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- RUNNING: запущенные инстансы DCC ----

        private bool _runningExpanded; // группа инстансов раскрыта в отдельные чипы

        private void RefreshRunningTiles()
        {
            DisposeTrackedProcesses();
            RunningTiles.Clear();

            var tracked = new List<(Process Proc, Preset Preset, string Title)>();
            foreach (var proc in Process.GetProcesses())
            {
                var preset = MatchPreset(proc);
                if (preset == null) { proc.Dispose(); continue; }

                _trackedProcesses.Add(proc);
                string title = "";
                try { title = proc.MainWindowTitle ?? ""; } catch { }
                tracked.Add((proc, preset, title));
            }

            // группировка одинаковых инстансов: «NukeX ×7» вместо семи неразличимых пилюль
            foreach (var group in tracked.GroupBy(x => x.Preset.Exe + "\x1" + x.Preset.Name))
            {
                if (group.Count() > 1 && !_runningExpanded)
                {
                    var first = group.First();
                    RunningTiles.Add(new OverlayTile
                    {
                        Title = UiHelper.RunningGroupLabel(first.Preset.Name, group.Count()),
                        Subtitle = "click to show instances",
                        Icon = ExtractIcon(first.Preset.Exe),
                        IsGroupHeader = true,
                        Payload = group.Select(x => x.Proc).ToList()
                    });
                    continue;
                }

                foreach (var x in group)
                {
                    RunningTiles.Add(new OverlayTile
                    {
                        Title = x.Preset.Name,
                        Subtitle = string.IsNullOrEmpty(x.Title)
                            ? $"{x.Preset.Name} — pid {x.Proc.Id}"
                            : $"{x.Title} — pid {x.Proc.Id}",
                        Icon = ExtractIcon(x.Preset.Exe),
                        Payload = x.Proc
                    });
                }
            }

            if (_runningExpanded && tracked.Count > 0)
                RunningTiles.Add(new OverlayTile
                {
                    Title = "‹ collapse",
                    IsCollapseChip = true,
                    Subtitle = "back to grouped view"
                });

            RunningList.Visibility = RunningTiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateSearchRowLayout(); // ширина чипов изменилась — пересчитать перенос строки
        }

        private void DisposeTrackedProcesses()
        {
            foreach (var p in _trackedProcesses) { try { p.Dispose(); } catch { } }
            _trackedProcesses.Clear();
        }

        /// <summary>Процесс соответствует пресету, если путь exe совпадает с путём из пресета.</summary>
        private Preset? MatchPreset(Process proc)
        {
            string? path = null;
            try { path = proc.MainModule?.FileName; } catch { return null; }
            if (string.IsNullOrEmpty(path)) return null;

            foreach (var p in _vm.Presets)
            {
                if (string.IsNullOrWhiteSpace(p.Exe)) continue;
                string normalized;
                try { normalized = Path.GetFullPath(p.Exe); } catch { normalized = p.Exe; }
                if (string.Equals(normalized, path, StringComparison.OrdinalIgnoreCase)) return p;
            }
            return null;
        }

        private void FocusRunning(OverlayTile tile)
        {
            if (tile.Payload is not Process proc) return;
            if (proc.HasExited) { RefreshRunningTiles(); return; }
            try
            {
                // MainWindowHandle кэшируется в Process: если DCC ещё стартовала (сплэш без окна),
                // в кэше ноль — Refresh перечитывает, дальше fallback по EnumWindows
                proc.Refresh();
                var hwnd = proc.MainWindowHandle;
                if (hwnd == IntPtr.Zero) hwnd = FindProcessWindow(proc.Id);
                if (hwnd == IntPtr.Zero)
                {
                    _vm.StatusText = $"{proc.ProcessName} has no main window";
                    Logger.Log("Running", $"Focus failed: {proc.ProcessName} (pid {proc.Id}) has no main window", "warn");
                    return;
                }
                if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
                SetForegroundWindow(hwnd);
            }
            catch (Exception ex)
            {
                Logger.Log("Running", $"Focus failed: {ex.Message}", "warn");
                RefreshRunningTiles();
            }
        }

        /// <summary>Первое видимое top-level окно процесса (fallback, когда MainWindowHandle = 0).</summary>
        private static IntPtr FindProcessWindow(int pid)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var windowPid);
                if (windowPid == pid && IsWindowVisible(hwnd))
                {
                    found = hwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private void RunningChip_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayTile tile }) return;
            if (tile.IsCollapseChip) { _runningExpanded = false; RefreshRunningTiles(); return; }
            if (tile.IsGroupHeader) { _runningExpanded = true; RefreshRunningTiles(); return; }
            FocusRunning(tile);
        }

        /// <summary>Мягкое закрытие инстанса (CloseMainWindow): приложение получает шанс сохраниться.</summary>
        private void RunningClose_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: OverlayTile tile }) return;
            if (tile.IsGroupHeader && tile.Payload is List<Process> procs)
            {
                var alive = procs.Where(p => !p.HasExited).ToList();
                if (alive.Count == 0) { RefreshRunningTiles(); return; }
                if (MessageBox.Show($"Close {alive.Count} instances of {tile.Title.Split('×')[0].Trim()}?",
                        "FLOMASTER", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                foreach (var p in alive) try { p.CloseMainWindow(); } catch { }
            }
            else if (tile.Payload is Process single)
            {
                if (single.HasExited) { RefreshRunningTiles(); return; }
                try { single.CloseMainWindow(); } catch { }
            }
            // процессы закрываются асинхронно — панель обновится по таймеру/следующему рефрешу
        }

        private void RunningFocus_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: OverlayTile tile }) FocusRunning(tile);
        }

        private void RunningRestart_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: OverlayTile tile } ||
                tile.Payload is not Process proc) return;
            if (proc.HasExited) { RefreshRunningTiles(); return; }
            var preset = MatchPreset(proc);
            if (preset == null) return;

            // мягкое закрытие: приложение само спросит про несохранённую сцену; Kill не применяем
            bool closing;
            try
            {
                var hwnd = proc.MainWindowHandle;
                if (hwnd != IntPtr.Zero && IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
                closing = proc.CloseMainWindow();
            }
            catch { closing = false; }

            if (!closing || !proc.WaitForExit(10000))
            {
                _vm.StatusText = $"{preset.Name} is still open — restart aborted";
                Close();
                return;
            }
            _vm.SelectedPreset = preset;
            _vm.LaunchCommand.Execute(null);
            Close();
        }

        // ---- Утилиты ----

        private static string SafeFileName(string? path)
        {
            try { return Path.GetFileName(path) ?? ""; } catch { return path ?? ""; }
        }

        private static string SafeDir(string? path)
        {
            try { return Path.GetDirectoryName(path) ?? ""; } catch { return ""; }
        }

        private static string RootDisplayName(string root)
        {
            try
            {
                var name = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                return string.IsNullOrEmpty(name) ? root : name;
            }
            catch { return root; }
        }

        // ---- Поиск: фильтрует плитки всех колонок (через Visibility — без пересборки контейнеров) ----

        private void ApplySearchFilter(string query)
        {
            var q = query.ToLowerInvariant();

            ApplyTileFilter(AppTiles, q);
            ApplyTileFilter(ProfileTiles, q);
            ApplyTileFilter(ProjectFileTiles, q);
            ApplyTileFilter(RecentTiles, q);

            if (q == "")
            {
                // без запроса — эталонная видимость секций (по наличию данных) + аккордеон Narrow;
                // Restore — заголовки могли залипнуть Collapsed от фильтра (гонка «очистка → ресайз»)
                RestoreSectionHeaders();
                UpdateSectionVisibility();
                AppsSection.Visibility = Visibility.Visible;
                RolesSection.Visibility = Visibility.Visible;
                SearchHint.Visibility = Visibility.Visible;
                ApplyAccordion();
                return;
            }

            // с запросом — секции без совпадений схлопываются ЦЕЛИКОМ: заголовки вместе с
            // aux-строками (сорт-чипы, Clear, «+») и рамками; empty-state при поиске не показываем
            SearchHint.Visibility = Visibility.Collapsed;
            SetSectionVisible(AppsHeader, VisibleCount(AppTiles) > 0, AppsList);
            SetSectionVisible(ProfilesHeader, VisibleCount(ProfileTiles) > 0, ProfilesList);
            SetSectionVisible(ProjectsHeader, VisibleCount(ProjectFileTiles) > 0, RootsList, ProjectFilesFrame);
            SetSectionVisible(RecentHeader, VisibleCount(RecentTiles) > 0, RecentFrame);
            AppsEmpty.Visibility = Visibility.Collapsed;
            ProfilesEmpty.Visibility = Visibility.Collapsed;
            ProjectsEmpty.Visibility = Visibility.Collapsed;
            RecentEmpty.Visibility = Visibility.Collapsed;
            RolesHeader.Visibility = Visibility.Collapsed;
            RolesBody.Visibility = Visibility.Collapsed;
            ApplyAccordion(); // при поиске — плоский вид секций (без аккордеон-заголовков)
        }

        /// <summary>Секция без совпадений гасится вся: заголовок, рамки/списки и empty-подписи.</summary>
        private static void SetSectionVisible(UIElement header, bool visible, params UIElement[] content)
        {
            header.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            foreach (var el in content)
                el.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private static void ApplyTileFilter(ObservableCollection<OverlayTile> tiles, string q)
        {
            foreach (var t in tiles)
                t.TileVisibility = q == "" ||
                    t.Title.ToLowerInvariant().Contains(q) ||
                    t.Subtitle.ToLowerInvariant().Contains(q)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        /// <summary>Видимые плитки — по TileVisibility (фильтр живёт в плитках, не в CollectionView).</summary>
        private static int VisibleCount(ObservableCollection<OverlayTile> collection) =>
            collection.Count(t => t.TileVisibility == Visibility.Visible);

        /// <summary>«Перестроил → перепримени»: ребилды строк дёргают его, чтобы активный
        /// поисковый фильтр не терялся. Guard — против петли с UpdateSectionVisibility.</summary>
        private bool _searchReapplyLock;

        private void ReapplySearchFilter()
        {
            if (_searchReapplyLock) return;
            if (SearchBox.Text.Trim().Length == 0) return; // без фильтра переприменять нечего
            _searchReapplyLock = true;
            try { ApplySearchFilter(SearchBox.Text.Trim()); }
            finally { _searchReapplyLock = false; }
        }

        private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            // placeholder гаснет сразу, фильтр — с дебаунсом (таймер перезапускается на каждое нажатие)
            SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            _searchDebounce.Stop();
            _searchDebounce.Start();
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;

            var q = SearchBox.Text.Trim().ToLowerInvariant();
            _vm.PushSearchHistory(SearchBox.Text); // Enter — зафиксировать запрос в истории

            // первый видимый кандидат: приложение -> профиль -> файл проекта -> recent
            foreach (var collection in new[] { AppTiles, ProfileTiles, ProjectFileTiles, RecentTiles })
            {
                var view = CollectionViewSource.GetDefaultView(collection);
                var first = view?.Cast<OverlayTile>().FirstOrDefault(t => t.TileVisibility == Visibility.Visible);
                if (first == null) continue;

                switch (first.Payload)
                {
                    case Preset preset:
                        _vm.SelectedPreset = preset;
                        _vm.LaunchCommand.Execute(null);
                        break;
                    case Profile profile:
                        _vm.ApplyProfile(profile);
                        _vm.LaunchCommand.Execute(null);
                        break;
                    case string file:
                        _vm.OpenProjectFile(file);
                        break;
                }
                Close();
                return;
            }
            e.Handled = true;
        }

        // ---- Клик по плитке/строке/роли/чипу ----

        private void Tile_Click(object sender, RoutedEventArgs e)
        {
            if (_tileDragMoved) { _tileDragMoved = false; return; } // отпускание после перетаскивания — не запуск
            if (sender is not FrameworkElement { DataContext: OverlayTile tile }) return;

            switch (tile.Payload)
            {
                case Preset preset:
                    _vm.SelectedPreset = preset;
                    _vm.LaunchCommand.Execute(null);
                    break;
                case Profile profile:
                    _vm.ApplyProfile(profile);
                    _vm.LaunchCommand.Execute(null);
                    break;
                case string file:
                    _vm.OpenProjectFile(file);
                    break;
            }
            Close();
        }

        /// <summary>Клавиатурный лаунч: цифра 1–9 запускает N-ю видимую плитку приложений.</summary>
        private void LaunchVisibleTile(int index)
        {
            var visible = AppTiles.Where(t => t.TileVisibility == Visibility.Visible).ToList();
            if (index < 0 || index >= visible.Count) return;
            if (visible[index].Payload is Preset preset)
            {
                _vm.SelectedPreset = preset;
                _vm.LaunchCommand.Execute(null);
                Close();
            }
        }

        // ---- Появление шторок: выезд + fade, уход мгновенный. ----
        // Уважает «Launcher animation» (BEHAVIOUR): галка выключена — появляются как раньше.

        /// <summary>Показать шторку с анимацией: сдвиг из (fromX, fromY) в ноль + fade 150мс, ease-out 200мс.
        /// alreadyVisible — для элементов с биндингом видимости (явный Set убил бы биндинг).</summary>
        private void AnimateDrawerIn(FrameworkElement el, double fromX, double fromY, bool alreadyVisible = false)
        {
            if (!alreadyVisible) el.Visibility = Visibility.Visible;
            if (!_vm.AnimationEnabled) return;

            var ease = new System.Windows.Media.Animation.CubicEase
                { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            var tt = new System.Windows.Media.TranslateTransform(fromX, fromY);
            el.RenderTransform = tt;
            var slideX = new System.Windows.Media.Animation.DoubleAnimation(fromX, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
            var slideY = new System.Windows.Media.Animation.DoubleAnimation(fromY, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150));
            tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, slideX);
            tt.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slideY);
            el.BeginAnimation(OpacityProperty, fade);
            // самый долгий таймлайн гасит HoldEnd-хвосты: базовые Opacity=1, transform=null
            slideX.Completed += (_, _) =>
            {
                el.BeginAnimation(OpacityProperty, null);
                el.RenderTransform = null;
            };
        }

        private void UpdatePanelClose_Click(object sender, RoutedEventArgs e) => _vm.CloseUpdateNotes();

        private void RoleRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OcioRoleRow row }) return;
            if (_vm.SelectedOcio == null || _vm.SelectedOcio.IsNoOcio) return; // пикать нечего — конфига нет

            // повторный клик по той же роли схлопывает шторку
            if (_expandedRole == row && RoleDrawer.Visibility == Visibility.Visible)
            {
                CollapseRoleDrawer();
                return;
            }

            LogDrawer.Visibility = Visibility.Collapsed; // шторки взаимно исключают друг друга
            BrowserDrawer.Visibility = Visibility.Collapsed;
            _vm.CloseUpdateNotes();
            _expandedRole = row;
            RoleDrawerTitle.Text = $"ROLE: {row.RoleName}";
            RoleDrawerSearch.Text = "";
            _roleColorspaces = _vm.GetColorspaces()
                .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            RebuildRoleDrawerList("");
            AnimateDrawerIn(RoleDrawer, 480, 0); // выезд справа
            RoleDrawerSearch.Focus();
        }

        private OcioRoleRow? _expandedRole;
        private List<KeyValuePair<string, string>> _roleColorspaces = new();

        /// <summary>Раскрытые семейства живут между перестройками списка.</summary>
        private readonly HashSet<string> _expandedFamilies = new();

        private void RebuildRoleDrawerList(string filter)
        {
            var f = filter.Trim().ToLowerInvariant();
            RoleDrawerList.Items.Clear();
            RoleDrawerList.Items.Add(new RolePickerItem { Name = "(config default)", IsDefault = true });

            if (f != "")
            {
                // поиск: плоский список совпадений
                foreach (var kv in _roleColorspaces)
                {
                    if (!kv.Key.ToLowerInvariant().Contains(f)) continue;
                    RoleDrawerList.Items.Add(new RolePickerItem { Name = kv.Key, Family = kv.Value });
                }
                return;
            }

            // без поиска: дерево по family
            foreach (var g in _roleColorspaces
                .GroupBy(kv => string.IsNullOrEmpty(kv.Value) ? "(other)" : kv.Value)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var node = new RoleFamilyGroup { Family = g.Key, IsExpanded = _expandedFamilies.Contains(g.Key) };
                foreach (var kv in g.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
                    node.Items.Add(new RolePickerItem { Name = kv.Key });
                RoleDrawerList.Items.Add(node);
            }
        }

        private void RoleFamilyHeader_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: RoleFamilyGroup group }) return;
            group.IsExpanded = !group.IsExpanded;
            if (group.IsExpanded) _expandedFamilies.Add(group.Family);
            else _expandedFamilies.Remove(group.Family);
        }

        private void RoleDrawerSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            RebuildRoleDrawerList(RoleDrawerSearch.Text);
        }

        private void RolePickItem_Click(object sender, RoutedEventArgs e)
        {
            if (_expandedRole == null) return;
            if (sender is FrameworkElement { Tag: RolePickerItem item })
                _vm.ApplyRolePick(_expandedRole, item.IsDefault ? null : item.Name);
            CollapseRoleDrawer();
        }

        private void RoleDrawerClose_Click(object sender, RoutedEventArgs e) => CollapseRoleDrawer();

        private void CollapseRoleDrawer()
        {
            _expandedRole = null;
            RoleDrawer.Visibility = Visibility.Collapsed;
        }

        // ---- Шторка-браузер: поиск проектных папок, которых нет в PROJECTS ----

        private List<FolderEntry> _browserEntries = new();  // текущий уровень без фильтров
        private string? _browserDir;                        // null = стартовый экран дисков
        private bool _browserOnlyProjects;
        private int _browserScanGeneration;                 // гонки: быстрый уход с уровня отменяет его скан

        /// <summary>«+» в PROJECTS: открывает шторку-браузер (повторный клик — закрывает).</summary>
        private void AddRootButton_Click(object sender, RoutedEventArgs e)
        {
            if (BrowserDrawer.Visibility == Visibility.Visible) CollapseBrowserDrawer();
            else ShowBrowserDrawer();
        }

        private void ShowBrowserDrawer()
        {
            LogDrawer.Visibility = Visibility.Collapsed; // шторки взаимно исключают друг друга
            RoleDrawer.Visibility = Visibility.Collapsed;
            _vm.CloseUpdateNotes();
            NavigateBrowser(null);
            AnimateDrawerIn(BrowserDrawer, 560, 0); // выезд справа
        }

        private void CollapseBrowserDrawer()
        {
            BrowserDrawer.Visibility = Visibility.Collapsed;
            _browserDir = null;
        }

        /// <summary>Показ уровня: null = диски. Скан в фоне — большой каталог не морозит шторку.</summary>
        private void NavigateBrowser(string? dir)
        {
            _browserDir = dir;
            BrowserPathBox.Text = dir ?? "(drives)";
            BrowserSearch.Text = "";
            BrowserAddCurrent.IsEnabled = dir != null;
            BrowserAddCurrent.Content = dir == null
                ? "Open a folder first"
                : $"Add folder: {Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar))}";
            RebuildBrowserList(loading: true);

            var generation = ++_browserScanGeneration;
            var target = dir;
            System.Threading.Tasks.Task.Run(() =>
                    target == null ? ProjectFolderScanner.ListDrives() : ProjectFolderScanner.Scan(target))
                .ContinueWith(t =>
                {
                    if (_browserScanGeneration != generation) return; // юзер уже ушёл с уровня
                    _browserEntries = t.Result;
                    RebuildBrowserList(loading: false);
                }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void RebuildBrowserList(bool loading)
        {
            BrowserList.Items.Clear();
            if (loading)
            {
                BrowserList.Items.Add(new FolderEntry { Name = "Loading…" });
                return;
            }
            var filter = BrowserSearch.Text.Trim().ToLowerInvariant();
            IEnumerable<FolderEntry> rows = _browserEntries;
            if (filter != "") rows = rows.Where(e => e.Name.ToLowerInvariant().Contains(filter));
            if (_browserOnlyProjects) rows = rows.Where(e => e.IsProject || e.IsDrive);
            foreach (var entry in rows) BrowserList.Items.Add(entry);
            if (BrowserList.Items.Count == 0)
                BrowserList.Items.Add(new FolderEntry
                {
                    Name = _browserDir == null ? "No drives" : filter != "" ? "No matches" : "No subfolders"
                });
        }

        private void BrowserEntry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: FolderEntry entry } || entry.Path == "") return;
            if (entry.IsFile)
            {
                // строка-файл: открыть в DCC по расширению (роутинг .blend/.spp/.ma/.hip/.nk)
                CollapseBrowserDrawer();
                _vm.OpenProjectFile(entry.Path);
                return;
            }
            NavigateBrowser(entry.Path);
        }

        private void BrowserEntryAdd_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true; // клик не проваливается в кнопку-строку
            if (sender is not FrameworkElement { Tag: FolderEntry entry } || entry.IsDrive) return;
            // у файла «+» добавляет его родительскую папку — там живёт проект
            var folder = entry.IsFile ? Path.GetDirectoryName(entry.Path) : entry.Path;
            if (string.IsNullOrEmpty(folder) || !_vm.AddProjectRootFromBrowser(folder)) return;
            RebuildRootChips();
            RebuildProjectFiles();
            CollapseBrowserDrawer();
        }

        private void BrowserAddCurrent_Click(object sender, RoutedEventArgs e)
        {
            if (_browserDir == null || !_vm.AddProjectRootFromBrowser(_browserDir)) return;
            RebuildRootChips();
            RebuildProjectFiles();
            CollapseBrowserDrawer();
        }

        private void BrowserDrawerClose_Click(object sender, RoutedEventArgs e) => CollapseBrowserDrawer();

        private void BrowserUp_Click(object sender, RoutedEventArgs e) => BrowserUp();

        /// <summary>Уровень вверх; с корня диска — на стартовый экран дисков.</summary>
        private void BrowserUp()
        {
            if (_browserDir == null) return;
            NavigateBrowser(Path.GetDirectoryName(_browserDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        }

        private void BrowserPath_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var text = BrowserPathBox.Text.Trim();
            if (text != "" && Directory.Exists(text)) NavigateBrowser(text);
            else _vm.StatusText = "Folder not found";
        }

        private void BrowserSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
            RebuildBrowserList(loading: false);

        private void BrowserOnlyProjects_Click(object sender, RoutedEventArgs e)
        {
            _browserOnlyProjects = !_browserOnlyProjects;
            BrowserOnlyProjects.Background = _browserOnlyProjects
                ? (System.Windows.Media.Brush)FindResource("AccentBrush")
                : (System.Windows.Media.Brush)FindResource("PanelBrush");
            BrowserOnlyProjects.Foreground = _browserOnlyProjects
                ? (System.Windows.Media.Brush)FindResource("AccentTextBrush")
                : (System.Windows.Media.Brush)FindResource("TextBrush");
            RebuildBrowserList(loading: false);
        }

        private void RootChip_Click(object sender, RoutedEventArgs e)
        {
            if (_rootDragMoved) { _rootDragMoved = false; return; } // отпускание после перетаскивания — не выбор
            if (sender is not FrameworkElement { DataContext: OverlayChip chip }) return;
            var match = _vm.ProjectRoots.FirstOrDefault(r => r == chip.Path);
            if (match != null) _vm.SelectedBrowserRoot = match;
            RebuildRootChips();
            RebuildProjectFiles();
        }

        // ---- Перетаскивание чипов корней: ghost едет за курсором, чипы плавно расступаются
        //      (AnimatedWrapPanel), порядок персистится в конфиг и едет в синк ----

        private OverlayChip? _rootDragChip;
        private Point _rootDragStart;
        private bool _rootDragging;
        private bool _rootDragMoved;
        private RootChipGhost? _rootGhost;
        private int _rootLastInsert = -1;

        /// <summary>Старт потенциального драга: клик запоминается, решение о драге — по порогу в OnPreviewMouseMove.</summary>
        private void RootChip_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayChip chip }) return;
            _rootDragChip = chip;
            _rootDragStart = e.GetPosition(null);
        }

        /// <summary>Окно — туннельная точка драга: переживает пересоздание чипов при живой перестановке.</summary>
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            if (_rootDragChip != null && !_rootDragging && e.LeftButton == MouseButtonState.Pressed)
            {
                var pos = e.GetPosition(null);
                if (Math.Abs(pos.X - _rootDragStart.X) >= SystemParameters.MinimumHorizontalDragDistance
                    || Math.Abs(pos.Y - _rootDragStart.Y) >= SystemParameters.MinimumVerticalDragDistance)
                    BeginRootDrag(e);
            }
            if (_rootDragging && _rootDragChip != null)
                UpdateRootDrag(e);
            if (_tileDragTile != null && !_tileDragging && e.LeftButton == MouseButtonState.Pressed)
            {
                var pos = e.GetPosition(null);
                if (Math.Abs(pos.X - _tileDragStart.X) >= SystemParameters.MinimumHorizontalDragDistance
                    || Math.Abs(pos.Y - _tileDragStart.Y) >= SystemParameters.MinimumVerticalDragDistance)
                    BeginTileDrag(e);
            }
            if (_tileDragging && _tileDragTile != null)
                UpdateTileDrag(e);
            base.OnPreviewMouseMove(e);
        }

        private void BeginRootDrag(MouseEventArgs e)
        {
            _rootDragging = true;
            _rootDragMoved = true;
            _rootLastInsert = -1;
            Mouse.Capture(this); // Up вне окна тоже дойдёт
            var chipBtn = RootChipButton(_rootDragChip!.Path);
            if (chipBtn != null)
            {
                // полупрозрачная копия чипа едет за курсором — «взял карточку»
                var layer = AdornerLayer.GetAdornerLayer(RootsList);
                if (layer != null)
                {
                    _rootGhost = new RootChipGhost(RootsList, chipBtn);
                    layer.Add(_rootGhost);
                }
                chipBtn.Opacity = 0.3; // место, откуда взяли, притухает
            }
            UpdateRootDrag(e);
        }

        private void UpdateRootDrag(MouseEventArgs e)
        {
            var pos = e.GetPosition(RootsList);
            if (_rootGhost != null)
            {
                _rootGhost.Position = new Point(pos.X - _rootGhost.Size.Width / 2, pos.Y - _rootGhost.Size.Height / 2);
                _rootGhost.InvalidateVisual();
            }

            var over = RootChipAt(pos);
            if (over == null || over.Path == _rootDragChip!.Path) return;

            // курсор в левой/правой половине чипа-цели задаёт позицию вставки
            var target = RootChipRect(over.Path);
            var to = RootChipIndex(over.Path);
            if (target.HasValue && pos.X > target.Value.X + target.Value.Width / 2) to++;
            var from = RootChipIndex(_rootDragChip.Path);
            if (to > from) to--; // Move-семантика: вставка до смещения
            if (to == from || to == _rootLastInsert) return; // анти-джиттер: не дёргаем лишний раз
            _rootLastInsert = to;
            RootChips.Move(from, to); // AnimatedWrapPanel плавно разведёт чипы
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_rootDragging)
            {
                Mouse.Capture(null);
                EndRootDrag();
                // полный новый порядок одним вызовом: конфиг + VM-коллекция (подписка сама перестроит чипы)
                _vm.ReorderProjectRoots(RootChips.Select(c => c.Path));
            }
            if (_tileDragging)
            {
                Mouse.Capture(null);
                EndTileDrag();
                // порядок плиток = порядок пресетов: конфиг + VM-коллекция (подписка пересоберёт плитки)
                _vm.ReorderPresets(AppTiles.Select(t => (Preset)t.Payload!).ToList());
            }
            _rootDragChip = null;
            _tileDragTile = null;
            base.OnPreviewMouseLeftButtonUp(e);
        }

        private void EndRootDrag()
        {
            _rootDragging = false;
            _rootLastInsert = -1;
            if (_rootGhost != null)
            {
                var layer = AdornerLayer.GetAdornerLayer(RootsList);
                layer?.Remove(_rootGhost);
                _rootGhost = null;
            }
            var chipBtn = _rootDragChip != null ? RootChipButton(_rootDragChip.Path) : null;
            if (chipBtn != null) chipBtn.Opacity = 1;
        }

        private int RootChipIndex(string path)
        {
            for (var i = 0; i < RootChips.Count; i++)
                if (RootChips[i].Path == path) return i;
            return -1;
        }

        /// <summary>Чип под точкой (координаты RootsList): hit-тест вверх по визуальному дереву до DataContext-чипа.</summary>
        private OverlayChip? RootChipAt(Point pos)
        {
            if (RootsList.InputHitTest(pos) is not DependencyObject hit) return null;
            while (hit != null)
            {
                if (hit is FrameworkElement { DataContext: OverlayChip chip }) return chip;
                hit = VisualTreeHelper.GetParent(hit);
            }
            return null;
        }

        /// <summary>Кнопка чипа по Path (контейнер ItemsControl → первый Button шаблона).</summary>
        private Button? RootChipButton(string path)
        {
            var item = RootChips.FirstOrDefault(c => c.Path == path);
            if (item == null) return null;
            if (RootsList.ItemContainerGenerator.ContainerFromItem(item) is not DependencyObject container) return null;
            return FindButton(container);
        }

        private static Button? FindButton(DependencyObject v)
        {
            if (v is Button b) return b;
            var count = VisualTreeHelper.GetChildrenCount(v);
            for (var i = 0; i < count; i++)
            {
                var found = FindButton(VisualTreeHelper.GetChild(v, i));
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Слот чипа в координатах RootsList (перенос позиции контейнера из его системы).</summary>
        private Rect? RootChipRect(string path)
        {
            var btn = RootChipButton(path);
            if (btn == null) return null;
            var origin = btn.TranslatePoint(new Point(0, 0), RootsList);
            return new Rect(origin, btn.RenderSize);
        }

        /// <summary>Полупрозрачная копия перетаскиваемого чипа, следующая за курсором.</summary>
        private sealed class RootChipGhost : Adorner
        {
            private readonly VisualBrush _brush;
            public readonly Size Size;
            public Point Position;

            public RootChipGhost(UIElement adorned, UIElement chip) : base(adorned)
            {
                _brush = new VisualBrush(chip) { Opacity = 0.65 };
                Size = chip.RenderSize;
                IsHitTestVisible = false;
            }

            protected override void OnRender(DrawingContext dc) =>
                dc.DrawRectangle(_brush, null, new Rect(Position, Size));
        }

        // ---- Перетаскивание плиток приложений: тот же паттерн, что у чипов корней ----

        private OverlayTile? _tileDragTile;
        private Point _tileDragStart;
        private bool _tileDragging;
        private bool _tileDragMoved;
        private RootChipGhost? _tileGhost;
        private int _tileLastInsert = -1;

        /// <summary>Старт потенциального драга плитки. При активном поисковом фильтре драг запрещён:
        /// виден лишь поднабор — перетаскивание перемешало бы полный порядок.</summary>
        private void AppTile_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (SearchBox.Text.Trim().Length > 0) return;
            if (AccordionMode) return; // compact: сетка 2 в ряд + аккордеон — перестановка плиток мешает
            if (sender is not FrameworkElement { DataContext: OverlayTile tile }) return;
            _tileDragMoved = false; // прошлый драг мог не встретить Click — не глотаем будущий клик
            _rootDragChip = null;   // один драг за раз
            _tileDragTile = tile;
            _tileDragStart = e.GetPosition(null);
        }

        private void BeginTileDrag(MouseEventArgs e)
        {
            _tileDragging = true;
            _tileDragMoved = true;
            _tileLastInsert = -1;
            Mouse.Capture(this); // Up вне окна тоже дойдёт
            var tileBtn = TileButton(_tileDragTile!);
            if (tileBtn != null)
            {
                // полупрозрачная копия плитки едет за курсором — «взял карточку»
                var layer = AdornerLayer.GetAdornerLayer(AppsList);
                if (layer != null)
                {
                    _tileGhost = new RootChipGhost(AppsList, tileBtn);
                    layer.Add(_tileGhost);
                }
                tileBtn.Opacity = 0.3;
            }
            UpdateTileDrag(e);
        }

        private void UpdateTileDrag(MouseEventArgs e)
        {
            var pos = e.GetPosition(AppsList);
            if (_tileGhost != null)
            {
                _tileGhost.Position = new Point(pos.X - _tileGhost.Size.Width / 2, pos.Y - _tileGhost.Size.Height / 2);
                _tileGhost.InvalidateVisual();
            }

            var over = TileAt(pos);
            if (over == null || ReferenceEquals(over, _tileDragTile)) return;

            // курсор в левой/правой половине плитки-цели задаёт позицию вставки
            var target = TileRect(over);
            var to = TileIndex(over);
            if (target.HasValue && pos.X > target.Value.X + target.Value.Width / 2) to++;
            var from = TileIndex(_tileDragTile);
            if (to > from) to--; // Move-семантика: вставка до смещения
            if (to == from || to == _tileLastInsert) return; // анти-джиттер
            _tileLastInsert = to;
            AppTiles.Move(from, to); // AnimatedWrapPanel плавно разведёт плитки
        }

        private void EndTileDrag()
        {
            _tileDragging = false;
            _tileLastInsert = -1;
            if (_tileGhost != null)
            {
                var layer = AdornerLayer.GetAdornerLayer(AppsList);
                layer?.Remove(_tileGhost);
                _tileGhost = null;
            }
            var tileBtn = _tileDragTile != null ? TileButton(_tileDragTile) : null;
            if (tileBtn != null) tileBtn.Opacity = 1;
        }

        private int TileIndex(OverlayTile tile)
        {
            for (var i = 0; i < AppTiles.Count; i++)
                if (ReferenceEquals(AppTiles[i], tile)) return i;
            return -1;
        }

        /// <summary>Плитка под точкой (координаты AppsList): hit-тест вверх по визуальному дереву до DataContext-плитки.</summary>
        private OverlayTile? TileAt(Point pos)
        {
            if (AppsList.InputHitTest(pos) is not DependencyObject hit) return null;
            while (hit != null)
            {
                if (hit is FrameworkElement { DataContext: OverlayTile tile }) return tile;
                hit = VisualTreeHelper.GetParent(hit);
            }
            return null;
        }

        /// <summary>Кнопка плитки (контейнер ItemsControl → первый Button шаблона).</summary>
        private Button? TileButton(OverlayTile tile)
        {
            if (AppsList.ItemContainerGenerator.ContainerFromItem(tile) is not DependencyObject container) return null;
            return FindButton(container);
        }

        /// <summary>Слот плитки в координатах AppsList (TranslatePoint учитывает прокрутку ScrollViewer).</summary>
        private Rect? TileRect(OverlayTile tile)
        {
            var btn = TileButton(tile);
            if (btn == null) return null;
            var origin = btn.TranslatePoint(new Point(0, 0), AppsList);
            return new Rect(origin, btn.RenderSize);
        }

        // ---- Полный функционал: drop, контекст-меню, лог ----

        /// <summary>Drag&drop как в маленьком окне: exe → новый пресет, проект-файл → открыть.</summary>
        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            foreach (var file in files)
            {
                if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    _vm.AddPresetFromExe(file);
                else if (_vm.IsProjectFile(file))
                    _vm.OpenProjectFile(file);
            }
        }

        private void ProfileDelete_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: Profile profile })
                _vm.DeleteProfileCommand.Execute(profile);
        }

        private void RootRemove_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: string root })
                _vm.RemoveProjectRootCommand.Execute(root);
        }

        /// <summary>Reveal in Explorer: файл — с выделением (/select), папка-корень — просто открыть.</summary>
        private void RevealInExplorer_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: string path }) return;
            if (!System.IO.File.Exists(path) && !System.IO.Directory.Exists(path)) return;
            var args = System.IO.Directory.Exists(path) ? $"\"{path}\"" : $"/select,\"{path}\"";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }

        /// <summary>Пустой Recent: CTA «Open file…» — диалог открытия проекта выбранным приложением.</summary>
        private void OpenRecentFileViaDialog_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open project file",
                Filter = "Project files|" + string.Join(";", UiHelper.ProjectFileExtensions.Select(x => "*" + x)) +
                         "|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            _vm.OpenProjectFile(dlg.FileName);
            Close();
        }

        /// <summary>Copy CLI command: готовая строка для скриптов по синтаксису CliRunner.</summary>
        private void ProfileCopyCli_Menu(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: Profile profile }) return;
            var exe = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FLOMASTER.exe");
            Clipboard.SetText($"\"{exe}\" --launch \"{profile.Name}\"");
            _vm.StatusText = "CLI command copied";
        }

        /// <summary>Бросок файла на конкретную плитку: запуск именно этого приложения с файлом
        /// (мимо роутинга по расширению), рабочая папка = папка файла. Window_Drop остаётся фоллбэком.</summary>
        private void AppTile_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
            if (sender is not FrameworkElement { DataContext: OverlayTile tile } || tile.Payload is not Preset preset) return;
            e.Handled = true;
            _vm.OpenProjectFileWith(preset, files[0]);
        }

        /// <summary>Hover-кнопка «аргументы»: диалог ввода, результат — в ArgsText (эфемерный, как обычное поле).</summary>
        private void TileArgs_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayTile tile } || tile.Payload is not Preset preset) return;
            _vm.SelectedPreset = preset;
            var input = UiHelper.ShowInputDialog("Arguments", $"Arguments for {preset.Name}:", _vm.ArgsText ?? "");
            if (input == null) return;
            _vm.ArgsText = input.Trim();
            e.Handled = true;
        }

        /// <summary>Hover-кнопка «удалить» — тот же подтверждаемый DeletePresetCommand.</summary>
        private void TileDelete_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayTile tile } || tile.Payload is not Preset preset) return;
            _vm.DeletePresetCommand.Execute(preset);
        }

        /// <summary>Чип Log: тогглит шторку лога поверх низа колонок.</summary>
        private void LogBtn_Click(object sender, RoutedEventArgs e)
        {
            if (LogDrawer.Visibility == Visibility.Visible)
            {
                LogDrawer.Visibility = Visibility.Collapsed;
                return;
            }
            RoleDrawer.Visibility = Visibility.Collapsed; // шторки взаимно исключают друг друга
            BrowserDrawer.Visibility = Visibility.Collapsed;
            _vm.CloseUpdateNotes();
            var entries = Logger.GetLastEntries(200);
            LogText.Text = entries.Count == 0 ? "No log entries yet." : string.Join(Environment.NewLine, entries);
            AnimateDrawerIn(LogDrawer, 0, 240); // подъём снизу
            LogText.ScrollToEnd();
        }

        private void LogDrawerClose_Click(object sender, RoutedEventArgs e) =>
            LogDrawer.Visibility = Visibility.Collapsed;

        /// <summary>Диалог настроек (⚙ в статус-баре, Ctrl+,).</summary>
        private void OpenSettings()
        {
            var dlg = new FLOMASTER.Dialogs.SettingsDialog(_vm) { Owner = this };
            dlg.ShowDialog();
        }

        /// <summary>Пустой PROFILES: CTA — мастер создания профиля (имя → приложение → OCIO).</summary>
        private void CreateProfileCta_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new FLOMASTER.Dialogs.CreateProfileDialog(_vm) { Owner = this };
            dlg.ShowDialog();
            // профили применяются в VM сразу; список пересоберётся через Profiles.CollectionChanged
        }

        /// <summary>Пустой PROJECTS: CTA — та же шторка-браузер, что у «+».</summary>
        private void AddProjectFolderCta_Click(object sender, RoutedEventArgs e) => AddRootButton_Click(sender, e);

        // ---- Клавиатурная навигация: стрелки по видимым плиткам ----

        private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
        {
            if (parent == null) return null;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T match) return match;
                var deeper = FindVisualChild<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private Button? TileButtonFor(ItemsControl control, OverlayTile tile)
        {
            if (control?.ItemContainerGenerator.ContainerFromItem(tile) is System.Windows.Controls.ContentPresenter cp)
                return FindVisualChild<Button>(cp);
            return null;
        }

        /// <summary>Видимые плитки-кнопки в порядке чтения: running → apps → profiles → files → recent.</summary>
        private List<Button> NavButtons()
        {
            var result = new List<Button>();
            var pairs = new (ObservableCollection<OverlayTile> Items, ItemsControl? Host)[]
            {
                (RunningTiles, RunningList),
                (AppTiles, AppsList),
                (ProfileTiles, ProfilesList),
                (ProjectFileTiles, ProjectFilesList),
                (RecentTiles, RecentList)
            };
            foreach (var (items, host) in pairs)
            {
                if (host == null || host.Visibility != Visibility.Visible) continue;
                foreach (var tile in items)
                {
                    if (tile.TileVisibility != Visibility.Visible) continue;
                    if (TileButtonFor(host, tile) is { } b && b.Visibility == Visibility.Visible)
                        result.Add(b);
                }
            }
            return result;
        }

        private void MoveNavFocus(bool down)
        {
            var buttons = NavButtons();
            if (buttons.Count == 0) return;

            var current = Keyboard.FocusedElement as Button;
            int idx = current != null ? buttons.IndexOf(current) : -1;
            if (idx < 0)
            {
                if (down) { buttons[0].Focus(); buttons[0].BringIntoView(); }
                else SearchBox.Focus();
                return;
            }

            int next = idx + (down ? 1 : -1);
            if (next < 0) { SearchBox.Focus(); return; }
            if (next >= buttons.Count) return;
            buttons[next].Focus();
            buttons[next].BringIntoView();
        }

        // ---- Кнопки окна ----

        /// <summary>ПКМ на плитке: меню квик-команд запуска + сохранение профиля. Собирается на открытие.</summary>
        private void AppTileMenu_Opened(object sender, RoutedEventArgs e)
        {
            if (sender is not ContextMenu menu) return;
            if (menu.PlacementTarget is not FrameworkElement { DataContext: OverlayTile tile } ||
                tile.Payload is not Preset preset) return;

            menu.Items.Clear();

            foreach (var (cmd, desc) in _vm.GetCommandsForApp(preset.Name.ToLower()))
            {
                var item = new System.Windows.Controls.MenuItem { Header = $"Launch: {desc}" };
                item.Click += (_, _) =>
                {
                    _vm.LaunchPresetWithCommand(preset, cmd);
                    Close();
                };
                menu.Items.Add(item);
            }
            if (menu.Items.Count > 0)
                menu.Items.Add(new System.Windows.Controls.Separator());

            var save = new System.Windows.Controls.MenuItem { Header = "Save as profile" };
            save.Click += (_, _) =>
            {
                _vm.SelectedPreset = preset;
                _vm.SaveProfileCommand.Execute(null);
            };
            menu.Items.Add(save);

            menu.Items.Add(new System.Windows.Controls.Separator());
            var args = new System.Windows.Controls.MenuItem { Header = "Arguments…" };
            args.Click += (_, _) =>
            {
                _vm.SelectedPreset = preset;
                var input = UiHelper.ShowInputDialog("Arguments", $"Arguments for {preset.Name}:", _vm.ArgsText ?? "");
                if (input != null) _vm.ArgsText = input.Trim();
            };
            menu.Items.Add(args);
            var folder = new System.Windows.Controls.MenuItem { Header = "Open folder" };
            folder.Click += (_, _) =>
            {
                var dir = System.IO.Path.GetDirectoryName(preset.Exe) ?? "";
                if (System.IO.Directory.Exists(dir))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            };
            menu.Items.Add(folder);
            var del = new System.Windows.Controls.MenuItem { Header = "Delete preset" };
            del.Click += (_, _) => _vm.DeletePresetCommand.Execute(preset);
            menu.Items.Add(del);
        }

        private void CaptionMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void SwitchLauncher_Click(object sender, RoutedEventArgs e) => _ui?.SwitchLauncher();

        private void CaptionMaximize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void CaptionClose_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // запись хоткея съедает всё, включая Esc — до дропдаунов и слоёв закрытия
            if (UiHelper.HandleHotkeyRecordingPreview(_vm, e)) return;
            if (e.Key == Key.OemComma && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                OpenSettings(); // Ctrl+, — настройки из дашборда
                e.Handled = true;
                return;
            }
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0
                && _vm.SearchEnabled && BrowserDrawer.Visibility != Visibility.Visible)
            {
                SearchBox.Focus(); // Ctrl+K — фокус в поиск
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                // открытый дропдаун контекст-меню гасит Esc сам — окно не закрываем
                if (ContextMenu != null && ContextMenu.IsOpen) return;
                // слои: браузер → шторка лога → пикер ролей → окно
                if (BrowserDrawer.Visibility == Visibility.Visible)
                {
                    CollapseBrowserDrawer();
                    e.Handled = true;
                    return;
                }
                if (LogDrawer.Visibility == Visibility.Visible)
                {
                    LogDrawer.Visibility = Visibility.Collapsed;
                    e.Handled = true;
                    return;
                }
                if (RoleDrawer.Visibility == Visibility.Visible)
                {
                    CollapseRoleDrawer();
                    e.Handled = true;
                    return;
                }
                if (UpdatePanelVisible)
                {
                    _vm.CloseUpdateNotes();
                    e.Handled = true;
                    return;
                }
                Close();
                return;
            }
            if (e.Key == Key.Down) { MoveNavFocus(down: true); e.Handled = true; }
            else if (e.Key == Key.Up) { MoveNavFocus(down: false); e.Handled = true; }
            else if (e.Key is Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.D5
                     or Key.D6 or Key.D7 or Key.D8 or Key.D9
                     or Key.NumPad1 or Key.NumPad2 or Key.NumPad3 or Key.NumPad4 or Key.NumPad5
                     or Key.NumPad6 or Key.NumPad7 or Key.NumPad8 or Key.NumPad9)
            {
                // клавиатурный лаунч: цифра = N-я видимая плитка приложений; набор текста — гвард
                if (!SearchBox.IsKeyboardFocusWithin && !BrowserSearch.IsKeyboardFocusWithin
                    && !BrowserPathBox.IsKeyboardFocusWithin)
                {
                    var digit = e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9
                        ? (int)e.Key - (int)Key.NumPad1
                        : (int)e.Key - (int)Key.D1;
                    LaunchVisibleTile(digit);
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Back && BrowserDrawer.Visibility == Visibility.Visible
                     && !BrowserPathBox.IsKeyboardFocusWithin && !BrowserSearch.IsKeyboardFocusWithin)
            {
                BrowserUp(); // Backspace = уровень вверх, пока фокус не в полях ввода
                e.Handled = true;
            }
        }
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

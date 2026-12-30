using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Controls
{
    /// <summary>
    /// Статус-бар: точка состояния + тема/OCIO кликами по чипу + индикатор обновления + синк.
    /// Хозяин окна подписывается на SettingsRequested/LogRequested/TrayMinimizeRequested —
    /// UserControl ничего не знает об окнах.
    /// Масштаб (StatusBarScale) применяется LayoutTransform'ом к содержимому с автоподгоном:
    /// если масштабированный бар шире окна — шкалим ровно до вписывания, правые чипы не режутся.
    /// </summary>
    public partial class StatusBar : UserControl
    {
        public event EventHandler? SettingsRequested;
        public event EventHandler? LogRequested;

        /// <summary>Горизонтальные поля содержимого бара (20 по умолчанию): в компакт-режиме
        /// окно подгоняет их под общую кромку колонок — правый край ровный по всей длине.</summary>
        public double HorizontalInset
        {
            get => BarHost.Padding.Left;
            set
            {
                if (BarHost.Padding.Left == value && BarHost.Padding.Right == value) return;
                BarHost.Padding = new Thickness(value, BarHost.Padding.Top, value, BarHost.Padding.Bottom);
                QueueScale();
            }
        }
        public event EventHandler? TrayMinimizeRequested;

        private MainViewModel? _hookedVm;

        private MainViewModel? Vm => DataContext as MainViewModel;

        public StatusBar()
        {
            InitializeComponent();
            DataContextChanged += (_, _) => HookVm();
            Loaded += (_, _) => ApplyScale();
            SizeChanged += (_, _) => ApplyScale();
        }

        private void HookVm()
        {
            if (_hookedVm != null) _hookedVm.PropertyChanged -= Vm_PropertyChanged;
            _hookedVm = Vm;
            if (_hookedVm != null) _hookedVm.PropertyChanged += Vm_PropertyChanged;
            ApplyScale();
        }

        private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MainViewModel.StatusBarScale) or nameof(MainViewModel.StatusText)
                or nameof(MainViewModel.SelectedTheme) or nameof(MainViewModel.CurrentOcioName)
                or nameof(MainViewModel.UpdateActive) or nameof(MainViewModel.SyncPendingVisible))
                QueueScale();
        }

        private bool _scaleQueued;
        private void QueueScale()
        {
            if (_scaleQueued) return;
            _scaleQueued = true;
            Dispatcher.InvokeAsync(() =>
            {
                _scaleQueued = false;
                if (IsLoaded) ApplyScale();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>Эффективный масштаб = min(настройка, вместить в ширину бара).</summary>
        private void ApplyScale()
        {
            var vm = Vm;
            var s = vm?.StatusBarScale is double d && d > 0 ? d : 1.0;
            var avail = BarHost.ActualWidth - BarHost.Padding.Left - BarHost.Padding.Right -
                        BarHost.BorderThickness.Left - BarHost.BorderThickness.Right;
            if (avail <= 0) return;
            BarContent.LayoutTransform = Transform.Identity;
            BarContent.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var natural = BarContent.DesiredSize.Width;
            if (natural <= 0) return;
            // Запас для округления границ при дробном масштабе WPF.
            var eff = Math.Min(s, Math.Max(1, avail - 4) / natural);
            BarContent.LayoutTransform = eff > 0.001 ? new ScaleTransform(eff, eff) : null;
        }

        private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);

        private void Log_Click(object sender, RoutedEventArgs e) => LogRequested?.Invoke(this, EventArgs.Empty);

        private void Tray_Click(object sender, RoutedEventArgs e) => TrayMinimizeRequested?.Invoke(this, EventArgs.Empty);

        private void Theme_Click(object sender, RoutedEventArgs e)
        {
            var vm = Vm;
            if (vm == null || sender is not Button target) return;
            var menu = DarkMenu(target);
            foreach (var theme in vm.Themes)
            {
                var item = new MenuItem { Header = theme, IsChecked = theme == vm.SelectedTheme };
                item.Click += (_, _) => vm.SelectedTheme = theme;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private void Ocio_Click(object sender, RoutedEventArgs e)
        {
            var vm = Vm;
            if (vm == null || sender is not Button target) return;
            var menu = DarkMenu(target);
            foreach (var cfg in vm.OcioConfigs)
            {
                var item = new MenuItem { Header = cfg.Name, IsChecked = ReferenceEquals(cfg, vm.SelectedOcio) };
                item.Click += (_, _) => vm.SelectedOcio = cfg;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        /// <summary>Тёмное меню в стилях темы (дефолтный белый ContextMenu не читается).</summary>
        private ContextMenu DarkMenu(FrameworkElement target)
        {
            var menu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = target };
            menu.Style = (Style)FindResource("SbMenu");
            menu.ItemContainerStyle = (Style)FindResource("SbMenuItem");
            return menu;
        }

        private void Update_Click(object sender, RoutedEventArgs e)
        {
            var vm = Vm;
            if (vm == null) return;
            // готово к установке — ставим; иначе просто раскрываем заметки релиза
            if (vm.UpdateReady) vm.UpdateCommand.Execute(null);
            else vm.ToggleNotesCommand.Execute(null);
        }
    }
}

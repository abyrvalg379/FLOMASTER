using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FLOMASTER.Models;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Controls
{
    /// <summary>
    /// Статус-бар: точка состояния + тема/OCIO кликами по чипу + индикатор обновления + синк.
    /// Хозяин окна подписывается на SettingsRequested/LogRequested/TrayMinimizeRequested —
    /// UserControl ничего не знает об окнах.
    /// </summary>
    public partial class StatusBar : UserControl
    {
        public event EventHandler? SettingsRequested;
        public event EventHandler? LogRequested;
        public event EventHandler? TrayMinimizeRequested;

        private MainViewModel? Vm => DataContext as MainViewModel;

        public StatusBar()
        {
            InitializeComponent();
        }

        private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);

        private void Log_Click(object sender, RoutedEventArgs e) => LogRequested?.Invoke(this, EventArgs.Empty);

        private void Tray_Click(object sender, RoutedEventArgs e) => TrayMinimizeRequested?.Invoke(this, EventArgs.Empty);

        private void Theme_Click(object sender, RoutedEventArgs e)
        {
            var vm = Vm;
            if (vm == null || sender is not Button target) return;
            var menu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = target };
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
            var menu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = target };
            foreach (var cfg in vm.OcioConfigs)
            {
                var item = new MenuItem { Header = cfg.Name, IsChecked = ReferenceEquals(cfg, vm.SelectedOcio) };
                item.Click += (_, _) => vm.SelectedOcio = cfg;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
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

using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Dialogs
{
    /// <summary>
    /// Диалог настроек с левой навигацией: все настройки лаунчера в одном месте.
    /// Значения применяются сразу (свойства VM пишут конфиг в сеттерах), Esc/✕ закрывает.
    /// </summary>
    public partial class SettingsDialog : Window
    {
        private readonly MainViewModel _vm;
        private static readonly string[] NavItems =
            { "General", "Behaviour", "Appearance", "Apps & scanning", "Profiles & color", "Maintenance" };
        private static readonly string[] LevelNames = { "Debug", "Info", "Warning", "Error" };
        private static readonly string[] LevelValues = { "debug", "info", "warn", "error" };

        public SettingsDialog(MainViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
            NavList.ItemsSource = NavItems;
            NavList.SelectedIndex = 0;
            ScaleCombo.ItemsSource = new double[] { 1.0, 1.25, 1.5 };
            BarScaleCombo.ItemsSource = new double[] { 1.0, 1.3, 1.6 };
            // уровень лога: значение конфига → подпись в комбо
            var idx = Array.IndexOf(LevelValues, (_vm.LogLevel ?? "info").ToLowerInvariant());
            LevelCombo.SelectedIndex = idx < 0 ? 1 : idx;
        }

        private UIElement Section(int index) => (UIElement)FindName($"Section{index}");

        private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            for (var i = 0; i < NavItems.Length; i++)
            {
                var panel = Section(i);
                if (panel != null) panel.Visibility = i == NavList.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void ScaleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // биндинг SelectedItem={Binding UiScale} сам пишет VM; гвард на момент инициализации не нужен —
            // выбранное значение совпадает с конфигом
        }

        /// <summary>Кастомная тема: визуальный редактор с палитрой и превью — без правки JSON руками.</summary>
        private void EditCustomTheme_Click(object sender, RoutedEventArgs e)
        {
            new ThemeEditorDialog(_vm) { Owner = this }.ShowDialog();
        }

        private void ReloadTheme_Click(object sender, RoutedEventArgs e)
        {
            ThemeManager.LoadCustomTheme();
            _vm.ReloadCustomThemeList();
        }

        private void LevelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var idx = LevelCombo.SelectedIndex;
            if (idx < 0 || idx >= LevelValues.Length) return;
            _vm.LogLevel = LevelValues[idx];
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            // запись хоткея съедает всё — прежде Esc-закрытия
            if (UiHelper.HandleHotkeyRecordingPreview(_vm, e)) return;
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }
    }
}

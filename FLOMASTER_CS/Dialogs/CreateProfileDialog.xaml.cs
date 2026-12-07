using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FLOMASTER.Models;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Dialogs
{
    /// <summary>
    /// Мастер создания профиля (CTA пустой секции PROFILES): имя → приложение → OCIO → аргументы.
    /// Логика сохранения общая с «Save current as profile» — MainViewModel.CreateProfile.
    /// </summary>
    public partial class CreateProfileDialog : Window
    {
        private readonly MainViewModel _vm;

        public CreateProfileDialog(MainViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
            PresetCombo.ItemsSource = vm.Presets;
            PresetCombo.SelectedItem = vm.SelectedPreset ?? vm.Presets.FirstOrDefault();
            OcioCombo.ItemsSource = vm.OcioConfigs;
            OcioCombo.SelectedItem = vm.SelectedOcio ?? vm.OcioConfigs.FirstOrDefault();
            Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void Create_Click(object sender, RoutedEventArgs e)
        {
            var name = NameBox.Text.Trim();
            if (name.Length == 0)
            {
                _vm.StatusText = "Profile name is empty";
                NameBox.Focus();
                return;
            }
            if (PresetCombo.SelectedItem is not Preset preset)
            {
                _vm.StatusText = "Select an application";
                return;
            }
            var ocio = OcioCombo.SelectedItem as OcioConfig;
            // env — таблица KEY/VALUE; строка формата Profile.Env собирается из строк (пустые имена мимо)
            if (_vm.CreateProfile(name, preset, ocio, ArgsBox.Text.Trim(), EnvTable.EnvText))
                Close();
            // не создался (юзер отказался от перезаписи) — диалог остаётся открытым
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && NameBox.IsKeyboardFocusWithin)
            {
                Create_Click(this, e);
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }
    }
}

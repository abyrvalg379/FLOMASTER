using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using Wf = System.Windows.Forms;

namespace FLOMASTER.Dialogs
{
    /// <summary>
    /// Редактор кастомной темы (custom_theme.json): палитра ColorDialog, hex-поля со сватчами,
    /// живое превью, база basedOn. Правка JSON руками не нужна: Save пишет файл,
    /// перечитывает слот и применяет тему.
    /// </summary>
    public partial class ThemeEditorDialog : Window
    {
        private readonly MainViewModel _vm;
        private (TextBox Hex, Border Swatch)[] _rows = Array.Empty<(TextBox, Border)>();

        private static string CustomThemePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FLOMASTER", "custom_theme.json");

        public ThemeEditorDialog(MainViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            BasedOnCombo.ItemsSource = ThemeManager.ThemeOrder.Select(k => ThemeManager.Themes[k].Name).ToList();
            _rows = new[]
            {
                (HexBg, SwatchBg), (HexPanel, SwatchPanel), (HexAccent, SwatchAccent),
                (HexText, SwatchText), (HexDim, SwatchDim), (HexBorder, SwatchBorder),
                (HexAccentText, SwatchAccentText)
            };
            LoadExistingOrBase();
        }

        /// <summary>Ключ базовой темы по выбранному имени в комбобоксе (дефолт blender).</summary>
        private string BasedOnKey =>
            ThemeManager.ThemeOrder.FirstOrDefault(k => ThemeManager.Themes[k].Name == (BasedOnCombo.SelectedItem as string))
            ?? "blender";

        private void LoadExistingOrBase()
        {
            ThemeColors? t = null;
            try
            {
                if (File.Exists(CustomThemePath))
                    t = System.Text.Json.JsonSerializer.Deserialize<ThemeColors>(
                        File.ReadAllText(CustomThemePath),
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch { /* битый файл — стартуем от базы, Save перезапишет */ }

            var baseKey = ThemeManager.ThemeOrder.FirstOrDefault(k => ThemeManager.Themes[k].Name == _vm.SelectedTheme) ?? "blender";
            if (t == null)
            {
                // файла нет — правим копию текущей темы, сразу видно, что именно менять
                var b = ThemeManager.Themes[baseKey];
                t = new ThemeColors
                {
                    Name = "Custom", BasedOn = baseKey,
                    Bg = b.Bg, Panel = b.Panel, Accent = b.Accent, Text = b.Text,
                    Dim = b.Dim, Border = b.Border, AccentText = b.AccentText
                };
            }

            NameBox.Text = string.IsNullOrWhiteSpace(t.Name) ? "Custom" : t.Name;
            BasedOnCombo.SelectedItem = ThemeManager.Themes.TryGetValue(
                string.IsNullOrWhiteSpace(t.BasedOn) ? baseKey : t.BasedOn.Trim().ToLowerInvariant(), out var bb)
                ? bb.Name : ThemeManager.Themes["blender"].Name;
            HexBg.Text = t.Bg;
            HexPanel.Text = t.Panel;
            HexAccent.Text = t.Accent;
            HexText.Text = t.Text;
            HexDim.Text = t.Dim;
            HexBorder.Text = t.Border;
            HexAccentText.Text = t.AccentText;
            ApplyPreview();
        }

        private static Color? TryColor(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return null;
            try { return (Color)ColorConverter.ConvertFromString(hex.Trim()); }
            catch { return null; }
        }

        private static SolidColorBrush? TryBrush(string? hex)
        {
            var c = TryColor(hex);
            return c == null ? null : new SolidColorBrush(c.Value);
        }

        /// <summary>Сватчи + превью следуют за hex-полями (битый hex — сватч не трогаем).</summary>
        private void ApplyPreview()
        {
            foreach (var (hex, swatch) in _rows)
            {
                var b = TryBrush(hex.Text);
                if (b != null) swatch.Background = b;
            }
            var bg = TryBrush(HexBg.Text); if (bg != null) PreviewBg.Background = bg;
            var border = TryBrush(HexBorder.Text); if (border != null) PreviewBg.BorderBrush = border;
            var panel = TryBrush(HexPanel.Text); if (panel != null) PreviewPanel.Background = panel;
            var accent = TryBrush(HexAccent.Text); if (accent != null) PreviewAccent.Fill = accent;
            var text = TryBrush(HexText.Text); if (text != null) PreviewText.Foreground = text;
            var dim = TryBrush(HexDim.Text); if (dim != null) PreviewDim.Foreground = dim;
        }

        private void Hex_TextChanged(object sender, TextChangedEventArgs e) => ApplyPreview();

        /// <summary>Палитра Windows на поле (ColorDialog — уже используется проектом).</summary>
        private void Pick(TextBox hex)
        {
            try
            {
                var dlg = new Wf.ColorDialog { FullOpen = true };
                var cur = TryColor(hex.Text);
                if (cur != null)
                    dlg.Color = System.Drawing.Color.FromArgb(255, cur.Value.R, cur.Value.G, cur.Value.B);
                if (dlg.ShowDialog() == Wf.DialogResult.OK)
                    hex.Text = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Color picker error: {ex.Message}", "FLOMASTER", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void PickBg_Click(object sender, RoutedEventArgs e) => Pick(HexBg);
        private void PickPanel_Click(object sender, RoutedEventArgs e) => Pick(HexPanel);
        private void PickAccent_Click(object sender, RoutedEventArgs e) => Pick(HexAccent);
        private void PickText_Click(object sender, RoutedEventArgs e) => Pick(HexText);
        private void PickDim_Click(object sender, RoutedEventArgs e) => Pick(HexDim);
        private void PickBorder_Click(object sender, RoutedEventArgs e) => Pick(HexBorder);
        private void PickAccentText_Click(object sender, RoutedEventArgs e) => Pick(HexAccentText);

        /// <summary>Заполнить все поля цветами выбранной базовой темы (точка старта для правки).</summary>
        private void FillFromTheme_Click(object sender, RoutedEventArgs e)
        {
            var b = ThemeManager.Themes[BasedOnKey];
            HexBg.Text = b.Bg; HexPanel.Text = b.Panel; HexAccent.Text = b.Accent;
            HexText.Text = b.Text; HexDim.Text = b.Dim; HexBorder.Text = b.Border;
            HexAccentText.Text = b.AccentText;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            foreach (var (hex, _) in _rows)
            {
                if (TryColor(hex.Text) == null)
                {
                    MessageBox.Show($"Not a valid color: \"{hex.Text}\" (use #RRGGBB)", "FLOMASTER",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    hex.Focus();
                    return;
                }
            }

            var theme = new ThemeColors
            {
                Name = string.IsNullOrWhiteSpace(NameBox.Text) ? "Custom" : NameBox.Text.Trim(),
                BasedOn = BasedOnKey,
                Bg = HexBg.Text.Trim(), Panel = HexPanel.Text.Trim(), Accent = HexAccent.Text.Trim(),
                Text = HexText.Text.Trim(), Dim = HexDim.Text.Trim(), Border = HexBorder.Text.Trim(),
                AccentText = HexAccentText.Text.Trim()
            };

            try
            {
                var dir = Path.GetDirectoryName(CustomThemePath)!;
                Directory.CreateDirectory(dir);
                File.WriteAllText(CustomThemePath, System.Text.Json.JsonSerializer.Serialize(theme,
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Save failed: {ex.Message}", "FLOMASTER", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ThemeManager.LoadCustomTheme();
            _vm.ReloadCustomThemeList();
            _vm.SelectedTheme = theme.Name; // применяем сразу — видно без перезапуска
            _vm.StatusText = $"Custom theme saved: {theme.Name}";
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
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

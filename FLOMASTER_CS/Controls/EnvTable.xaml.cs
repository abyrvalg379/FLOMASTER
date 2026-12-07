using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using FLOMASTER.Services;

namespace FLOMASTER.Controls
{
    /// <summary>Строка env-таблицы: имя + значение (INPC — обновление из импорта видно в TextBox).</summary>
    public class EnvRow : INotifyPropertyChanged
    {
        private string _key = "";
        private string _value = "";

        public string Key
        {
            get => _key;
            set { _key = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key))); }
        }

        public string Value
        {
            get => _value;
            set { _value = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Таблица переменных окружения (профиль, env-контекст корня проекта): строки KEY/VALUE,
    /// «+ Add», импорт .env. Единственный вход/выход — EnvText (строка формата Profile.Env,
    /// «KEY=VALUE» на строку; парсинг — LaunchService.ParseEnv). Семантика «&» в значении
    /// (append к текущему значению) — см. LaunchService.ExpandEnvValue.
    /// </summary>
    public partial class EnvTable : UserControl
    {
        private readonly ObservableCollection<EnvRow> _rows = new();

        public EnvTable()
        {
            InitializeComponent();
            Rows.ItemsSource = _rows;
        }

        public static readonly DependencyProperty EnvTextProperty = DependencyProperty.Register(
            nameof(EnvText), typeof(string), typeof(EnvTable),
            new PropertyMetadata("", (d, e) => ((EnvTable)d).LoadRows((string)e.NewValue)));

        /// <summary>Геттер отдаёт собранный текст из строк (источник правды — таблица).</summary>
        public string EnvText
        {
            get => BuildEnvText();
            set => SetValue(EnvTextProperty, value);
        }

        private void LoadRows(string text)
        {
            _rows.Clear();
            foreach (var (key, value) in LaunchService.ParseEnv(text))
                _rows.Add(new EnvRow { Key = key, Value = value });
        }

        /// <summary>Сборка строки хранения из строк таблицы: пустые имена мимо, пробелы по краям срезаются.</summary>
        public string BuildEnvText()
        {
            var sb = new StringBuilder();
            foreach (var row in _rows)
            {
                var key = row.Key?.Trim() ?? "";
                if (key.Length == 0) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(key).Append('=').Append((row.Value ?? "").Trim());
            }
            return sb.ToString();
        }

        private void Add_Click(object sender, RoutedEventArgs e) => _rows.Add(new EnvRow());

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is EnvRow row)
                _rows.Remove(row);
        }

        /// <summary>Импорт .env: KEY=VALUE на строку, «export » и кавычки значения срезаются,
        /// комментарии (#) и пустые строки пропускаются; существующие ключи перезаписываются.</summary>
        private void Import_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Env files (*.env;*.txt)|*.env;*.txt|All files (*.*)|*.*",
                Title = "Import environment variables"
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                foreach (var raw in File.ReadAllLines(dlg.FileName))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    if (line.StartsWith("export ", StringComparison.Ordinal)) line = line[7..].Trim();
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line[..eq].Trim();
                    var value = line[(eq + 1)..].Trim();
                    if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
                        value = value[1..^1];
                    var existing = _rows.FirstOrDefault(r => r.Key?.Trim() == key);
                    if (existing != null) existing.Value = value;
                    else _rows.Add(new EnvRow { Key = key, Value = value });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Import failed: {ex.Message}", "FLOMASTER",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}

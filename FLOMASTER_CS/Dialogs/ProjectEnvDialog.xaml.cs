using System.Windows;
using System.Windows.Input;
using FLOMASTER.ViewModels;

namespace FLOMASTER.Dialogs
{
    /// <summary>
    /// Env-контекст корня проекта (shot-контекст): таблица KEY/VALUE, применяется
    /// к файловым запускам внутри корня. Хранение — Config.ProjectRootEnv (пустая
    /// таблица — снятие контекста).
    /// </summary>
    public partial class ProjectEnvDialog : Window
    {
        private readonly MainViewModel _vm;
        private readonly string _root;

        public ProjectEnvDialog(MainViewModel vm, string root)
        {
            InitializeComponent();
            _vm = vm;
            _root = root;
            RootLabel.Text = root;
            EnvTable.EnvText = vm.GetProjectRootEnv(root);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            _vm.SetProjectRootEnv(_root, EnvTable.EnvText);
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

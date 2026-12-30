using System;
using System.Runtime.InteropServices;
using System.Windows;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;

namespace FLOMASTER
{
    public partial class App : Application
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private const int ATTACH_PARENT_PROCESS = -1;

        private TrayService? _tray;
        private HotkeyService? _hotkey;
        private EnLayoutService? _enLayout;
        private ProcessTracker? _tracker;
        private PowerBoostService? _powerBoost;
        private UiController? _ui;

        /// <summary>Истинный выход (Quit в трее): окна при Closing не прячутся, а закрываются.</summary>
        public static bool IsExiting { get; private set; }

        public void RequestExit()
        {
            IsExiting = true;
            Shutdown();
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // CLI-режим: --launch "Профиль" [--project файл] / --list-profiles.
            // Без окна, трея и проверки обновлений; код возврата — для батников и ферм.
            if (e.Args.Length > 0)
            {
                AttachToParentConsole();
                var code = Services.CliRunner.Run(e.Args);
                Shutdown(code);
                return;
            }

            // Ручной DI без контейнеров; composition root теперь App — окна может не быть
            // (старт с дашборда по рульке StartupDashboard).
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // самолечение elevated-запуска (после автообновления старой версией или
            // ручного «запуск от админа»): перезапуск себя без повышения, чтобы DCC-дети
            // не наследовали admin-токен. Цикла нет: перезапущенный инстанс не elevated.
            if (ElevationGuard.EnsureNotElevated())
            {
                Shutdown(0);
                return;
            }

            // варианты OCIO — эфемерные артефакты запусков, старше 30 дней уже никому не нужны.
            // Здесь, не в VM: MainViewModel конструируют тесты — они не должны трогать реальный %APPDATA%
            OcioService.PruneVariants(TimeSpan.FromDays(30));
            // кастомный слот темы (custom_theme.json) — до VM: список тем строится в конструкторе
            ThemeManager.LoadCustomTheme();

            var ocio = new OcioService();
            MainViewModel viewModel;
            try { viewModel = new MainViewModel(new ConfigManager(), ocio, new LaunchService(ocio) { Decide = OcioCompatibility.Prompt }); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                Logger.Log("Startup", ex.Message, "error");
                MessageBox.Show($"Cannot open FLOMASTER settings. Check file access and retry.\n{ex.Message}",
                    "FLOMASTER", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }
            // verb проводника «Открыть в FLOMASTER» — восстановить/прибрать по конфигу
            ExplorerIntegrationService.Apply(viewModel.ExplorerIntegration, Environment.ProcessPath ?? "");
            // jumplist таскбара: проекты + профили на ярлыке (кеш ОС, обновляется по мере жизни)
            viewModel.RefreshJumpList();

            ThemeApplier.Apply(viewModel.SelectedTheme);
            viewModel.PropertyChanged += (s, args) =>
            {
                if (args.PropertyName == nameof(MainViewModel.SelectedTheme))
                    ThemeApplier.Apply(viewModel.SelectedTheme);
            };

            _tracker = new ProcessTracker(() => viewModel.Presets);
            _ui = new UiController(viewModel, _tracker);
            _tray = new TrayService(viewModel, () => _ui.ShowUi(), () => _ui.SwitchLauncher());
            _hotkey = new HotkeyService(viewModel, _ui.ToggleDashboard, _ui.ToggleWindow);
            // сторож раскладки живёт независимо от лаунчера — Dispose только отписывает VM
            _enLayout = new EnLayoutService(viewModel);
            _powerBoost = new PowerBoostService(viewModel, _tracker);

            _ui.ShowStartupUi();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            IsExiting = true;
            _hotkey?.Dispose();
            _tray?.Dispose();
            _enLayout?.Dispose();
            _powerBoost?.Dispose();
            _tracker?.Dispose();
            base.OnExit(e);
        }

        /// <summary>Вывод в консоль родительского процесса (winexe не имеет своей консоли).</summary>
        private void AttachToParentConsole()
        {
            try
            {
                if (!AttachConsole(ATTACH_PARENT_PROCESS)) return;
                Console.SetOut(new System.IO.StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
                Console.SetError(new System.IO.StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
            }
            catch { /* вывод не критичен — остаётся код возврата */ }
        }
    }
}

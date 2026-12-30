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
    public partial class OverlayWindow
    {
        private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.SelectedBrowserRoot)) { RebuildRootChips(); RebuildProjectFiles(); }
            else if (e.PropertyName == nameof(MainViewModel.StatusText)) Raise(nameof(StatusText));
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
            else if (e.PropertyName == nameof(MainViewModel.SelectedLaunchInfo)) QueueRefresh(RebuildAppTiles);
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
        }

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
        public ICommand CleanRecentCommand => _vm.CleanRecentCommand;
        public ICommand ClearRecentCommand => _vm.ClearRecentCommand;
        public ICommand AddScanPathCommand => _vm.AddScanPathCommand;
        public ICommand ExportSettingsCommand => _vm.ExportSettingsCommand;
        public ICommand ImportSettingsCommand => _vm.ImportSettingsCommand;
        public ICommand CreateShortcutCommand => _vm.CreateShortcutCommand;
        public ICommand CreateDesktopShortcutCommand => _vm.CreateDesktopShortcutCommand;
        public ICommand UpdateCommand => _vm.UpdateCommand;
    }
}

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Threading.Tasks;
using FLOMASTER.Models;
using FLOMASTER.Services;

namespace FLOMASTER.ViewModels
{
    public partial class MainViewModel
    {
        // ——— Обновления ———

        private string _updateInfoText = "";
        private bool _updateReady;
        private bool _checkingUpdates;
        private string? _updateTag;
        private string? _updateUrl;
        private string? _updatePath;
        private string? _updateDigest;
        private string? _updateHtmlUrl;
        private string _updateNotes = "";
        private bool _updateActive;
        private double _updateProgress;
        private bool _updateProgressIndeterminate;
        private bool _updateNotesVisible;

        /// <summary>Проверять обновления при старте (отключается в Settings).</summary>
        public bool CheckUpdatesEnabled
        {
            get => _config.CheckUpdates;
            set
            {
                _config.CheckUpdates = value;
                _store.Save(_config);
                OnPropertyChanged();
                Logger.Log("Update", $"Auto-check {(value ? "enabled" : "disabled")}", "info");
                if (value) StartUpdateCheck();
            }
        }

        /// <summary>Версия, которую пропустили («Пропустить версию» в настройках обновлений).</summary>
        public string SkipVersion
        {
            get => _config.SkipVersion;
            set { _config.SkipVersion = value?.Trim() ?? ""; _store.Save(_config); OnPropertyChanged(); }
        }

        /// <summary>Строка статуса обновления для Settings (пустая = не показывать).</summary>
        public string UpdateInfoText
        {
            get => _updateInfoText;
            set => SetProperty(ref _updateInfoText, value);
        }

        /// <summary>Обновление скачано и готово к установке.</summary>
        public bool UpdateReady
        {
            get => _updateReady;
            set => SetProperty(ref _updateReady, value);
        }

        /// <summary>Обновление обнаружено (баннер виден с момента обнаружения, не только на «ready»).</summary>
        public bool UpdateActive
        {
            get => _updateActive;
            private set => SetProperty(ref _updateActive, value);
        }

        /// <summary>Прогресс скачивания 0..1 (total неизвестен — бар в indeterminate).</summary>
        public double UpdateProgress
        {
            get => _updateProgress;
            private set => SetProperty(ref _updateProgress, value);
        }

        public bool UpdateProgressIndeterminate
        {
            get => _updateProgressIndeterminate;
            private set => SetProperty(ref _updateProgressIndeterminate, value);
        }

        /// <summary>Заметки релиза (body из GitHub API, почищенные от markdown-разметки).</summary>
        public string UpdateNotes
        {
            get => _updateNotes;
            private set { SetProperty(ref _updateNotes, value); OnPropertyChanged(nameof(HasUpdateNotes)); }
        }

        public bool HasUpdateNotes => !string.IsNullOrEmpty(UpdateNotes);

        /// <summary>Страница релиза на GitHub (линк «Full notes»), null — не прятать кнопку нельзя.</summary>
        public string? UpdateHtmlUrl
        {
            get => _updateHtmlUrl;
            private set => SetProperty(ref _updateHtmlUrl, value);
        }

        /// <summary>Раскрытые заметки «What's new» (панель в дашборде / инлайн в малом окне).</summary>
        public bool UpdateNotesVisible
        {
            get => _updateNotesVisible;
            private set => SetProperty(ref _updateNotesVisible, value);
        }

        /// <summary>Закрыть заметки извне (Esc, открытие другой шторки — взаимное исключение).</summary>
        public void CloseUpdateNotes() => UpdateNotesVisible = false;

        private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };

        private void StartUpdateCheck()
        {
            if (!_config.CheckUpdates) return; // автопроверка уважает галку; «Проверить сейчас» — нет
            RunUpdateCheckCore(initialDelay: true);
        }

        private async void RunUpdateCheckCore(bool initialDelay)
        {
            if (_checkingUpdates || _updateActive) return;
            _checkingUpdates = true;
            try
            {
                if (initialDelay) await Task.Delay(3000); // даём окну спокойно стартовать
                var (tag, url, isZip, notes, htmlUrl) = await UpdateService.CheckAsync();
                if (tag == null || url == null)
                {
                    Logger.Log("Update", "Up to date", "info");
                    if (!initialDelay) StatusText = "Up to date";
                    return;
                }
                if (UpdateService.IsSkipped(tag, _config.SkipVersion))
                {
                    Logger.Log("Update", $"Update {tag} skipped (user setting)", "info");
                    if (!initialDelay) StatusText = $"Update {tag} skipped";
                    return;
                }

                if (!isZip)
                {
                    StatusText = "Update requires a full ZIP with dashboard and OCIO.";
                    Logger.Log("Update", StatusText, "warn");
                    return;
                }
                _updateTag = tag;
                _updateUrl = url;
                _updatePath = Path.Combine(Path.GetTempPath(), $"FLOMASTER_{Guid.NewGuid():N}.zip");
                UpdateHtmlUrl = htmlUrl;
                UpdateNotes = UpdateService.CleanupNotes(notes);
                UpdateProgress = 0;
                UpdateProgressIndeterminate = false;
                UpdateActive = true; // баннер сразу: видно, что качается, и есть что почитать
                UpdateInfoText = $"Update {tag}: downloading...";
                Logger.Log("Update", $"Downloading {tag}...", "info"); // прогресс и в лог: раньше скачивание молчало

                await UpdateService.DownloadAsync(url, _updatePath,
                    (done, total) =>
                    {
                        UpdateProgressIndeterminate = total <= 0;
                        if (total > 0)
                        {
                            UpdateProgress = Math.Min(1.0, (double)done / total);
                            UpdateInfoText = $"Update {tag}: {done * 100 / total}%";
                        }
                        else
                        {
                            UpdateInfoText = $"Update {tag}: downloading... {done / 1048576} MB";
                        }
                    });

                _updateDigest = await Task.Run(() => UpdateService.ValidateBundle(_updatePath));
                UpdateProgress = 1.0;
                UpdateProgressIndeterminate = false;
                UpdateInfoText = $"Update {tag} ready — restart to install";
                UpdateReady = true;
                StatusText = $"Update {tag} ready";
                Logger.Log("Update", $"Update {tag} downloaded, ready to install", "info");
            }
            catch (Exception ex)
            {
                UpdateReady = false;
                UpdateActive = false;
                UpdateInfoText = $"Update failed: {ex.Message}";
                if (!initialDelay) StatusText = UpdateInfoText;
                Logger.Log("Update", $"Check failed: {ex.Message}", "warn");
            }
            finally
            {
                _checkingUpdates = false;
            }
        }

        private void OpenFullNotes()
        {
            if (string.IsNullOrEmpty(_updateHtmlUrl)) return;
            try
            {
                Process.Start(new ProcessStartInfo(_updateHtmlUrl) { UseShellExecute = true });
                Logger.Log("Update", $"Opened release page: {_updateHtmlUrl}", "info");
            }
            catch (Exception ex)
            {
                StatusText = $"Cannot open browser: {ex.Message}";
                Logger.Log("Update", $"Open release page failed: {ex.Message}", "warn");
            }
        }

        private void ApplyUpdate()
        {
            if (!UpdateReady || _updatePath == null || _updateDigest == null || !File.Exists(_updatePath)) return;
            var exe = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(exe)) { StatusText = "Update failed: exe path"; return; }
            Logger.Log("Update", $"Applying {_updateTag}, exit for elevated installer", "info");
            try
            {
                UpdateService.StartVerifiedUpdate(_updatePath, exe, _updateDigest);
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                StatusText = $"Update not applied: {ex.Message}";
                Logger.Log("Update", StatusText, "warn");
            }
        }
    }
}

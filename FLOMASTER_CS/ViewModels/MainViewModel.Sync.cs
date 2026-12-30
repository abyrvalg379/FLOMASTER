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
        // ============ ПЕРЕНОС НАСТРОЕК МЕЖДУ МАШИНАМИ (v1: файл; профили/корни/тема; пути остаются машинными) ============

        private void ExportSettings()
        {
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export settings",
                    Filter = "FLOMASTER setup (*.flomaster)|*.flomaster|JSON (*.json)|*.json",
                    FileName = $"flomaster_setup_{DateTime.Now:yyyyMMdd}.flomaster"
                };
                if (dialog.ShowDialog() != true) return;

                File.WriteAllText(dialog.FileName, SyncService.BuildPayload(BuildSyncExport()));
                StatusText = $"Settings exported: {Path.GetFileName(dialog.FileName)}";
                Logger.Log("Sync", $"Exported {_config.Profiles.Count} profiles, {_config.ProjectRoots.Count} roots -> {dialog.FileName}", "info");
            }
            catch (Exception ex)
            {
                StatusText = $"Export error: {ex.Message}";
                Logger.Log("Sync", $"Export failed: {ex.Message}", "error");
            }
        }

        private void ImportSettings()
        {
            try
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Import settings",
                    Filter = "FLOMASTER setup (*.flomaster)|*.flomaster|JSON (*.json)|*.json"
                };
                if (dialog.ShowDialog() != true) return;

                var export = SyncService.Parse(File.ReadAllText(dialog.FileName));
                if (export == null) { StatusText = "Import: file is not a FLOMASTER setup"; return; }

                var (added, updated, rootsAdded) = ApplySyncedSettings(export);
                StatusText = $"Imported: {added} new, {updated} updated profiles, {rootsAdded} roots";
                Logger.Log("Sync", $"Imported: +{added}/~{updated} profiles, +{rootsAdded} roots, theme {export.Theme}", "info");
                ScheduleSyncPush(); // состояние изменилось — пусть уедет и в папку-синк
            }
            catch (Exception ex)
            {
                StatusText = $"Import error: {ex.Message}";
                Logger.Log("Sync", $"Import failed: {ex.Message}", "error");
            }
        }

        // ============ ПАПКА-СИНК v2: свой файл пишем сам, чужие предлагаем к импорту ============

        private readonly System.Threading.SemaphoreSlim _syncGate = new(1, 1);
        private int _syncGeneration;
        private bool _syncDirty;
        private bool _syncWarned; // спам-гвард: одна WARN на полосу недоступности папки
        private readonly List<SyncCandidate> _syncPending = new();
        private bool _syncPendingVisible;
        private string _syncPendingText = "";
        private readonly System.Windows.Threading.DispatcherTimer _syncPushTimer = new() { Interval = TimeSpan.FromSeconds(3) };

        /// <summary>Есть необработанные чужие файлы синка — чип импорта в MAINTENANCE.</summary>
        public bool SyncPendingVisible { get => _syncPendingVisible; private set => SetProperty(ref _syncPendingVisible, value); }
        public string SyncPendingText { get => _syncPendingText; private set => SetProperty(ref _syncPendingText, value); }

        /// <summary>Экспортируемый слепок — общий источник для ручного Export и пуша в папку-синк.</summary>
        private SettingsExport BuildSyncExport() => new()
        {
            App = "FLOMASTER",
            MachineName = Environment.MachineName,
            ExportedAt = DateTime.Now.ToString("s"),
            Theme = SelectedTheme,
            AnimationEnabled = AnimationEnabled,
            TopMostEnabled = TopMostEnabled,
            CheckUpdates = CheckUpdatesEnabled,
            HotkeyEnabled = HotkeyEnabled,
            Hotkey = Hotkey,
            EnLayoutEnabled = EnLayoutEnabled,
            NukeOcioInject = NukeOcioInject,
            OcioCompatEnabled = OcioCompatEnabled,
            PainterOcioOfferEnabled = PainterOcioOfferEnabled,
            NumLockEnabled = NumLockEnabled,
            EnLayoutAllApps = EnLayoutAllApps,
            Profiles = SettingsTransfer.ExportProfiles(_config.Profiles),

            ProjectRoots = _config.ProjectRoots.ToList()
        };

        /// <summary>Мержит SettingsExport в текущее состояние: профили merge по имени, корни union, тема/галки.
        /// Общий путь ручного Import и импорта из папки-синка.</summary>
        private (int added, int updated, int rootsAdded) ApplySyncedSettings(SettingsExport export)
        {
            var (added, overwritten, rootsAdded) = SettingsTransfer.MergeProfilesAndRoots(_config, export);

            _store.Save(_config);
            RefreshProfiles();
            RefreshProjectRoots();

            if (!string.IsNullOrEmpty(export.Theme) && Themes.Contains(export.Theme))
                SelectedTheme = export.Theme;
            AnimationEnabled = export.AnimationEnabled;
            TopMostEnabled = export.TopMostEnabled;
            CheckUpdatesEnabled = export.CheckUpdates;
            HotkeyEnabled = export.HotkeyEnabled;
            // пустое = экспорт до этой версии поля не нёс — не трогаем текущее сочетание
            if (!string.IsNullOrEmpty(export.Hotkey)) Hotkey = export.Hotkey;
            // nullable: экспорты до v2.6.2 поля не несут — null не трогает включённый сторож
            if (export.EnLayoutEnabled.HasValue) EnLayoutEnabled = export.EnLayoutEnabled.Value;
            if (export.NukeOcioInject.HasValue) NukeOcioInject = export.NukeOcioInject.Value;
            if (export.OcioCompatEnabled.HasValue) OcioCompatEnabled = export.OcioCompatEnabled.Value;
            if (export.PainterOcioOfferEnabled.HasValue) PainterOcioOfferEnabled = export.PainterOcioOfferEnabled.Value;
            if (export.NumLockEnabled.HasValue) NumLockEnabled = export.NumLockEnabled.Value;
            if (export.EnLayoutAllApps.HasValue) EnLayoutAllApps = export.EnLayoutAllApps.Value;
            _store.Save(_config);
            return (added, overwritten, rootsAdded);
        }

        /// <summary>Папка задана → отложенный пуш (3 с после последнего изменения, без дёрганья облака).</summary>
        private void ScheduleSyncPush()
        {
            if (string.IsNullOrEmpty(_config.SyncFolder)) return;
            _syncDirty = true;
            _syncPushTimer.Stop();
            _syncPushTimer.Start();
        }

        public async Task CheckSyncAsync()
        {
            var folder = _config.SyncFolder;
            if (string.IsNullOrEmpty(folder)) return;
            var generation = ++_syncGeneration;
            await _syncGate.WaitAsync();
            try
            {
                if (generation != _syncGeneration || folder != _config.SyncFolder) return;
                var payload = SyncService.BuildPayload(BuildSyncExport());
                var seen = new Dictionary<string, string>(_config.SyncSeen);
                _syncDirty = false;
                var candidates = await Task.Run(() =>
                {
                    SyncService.Push(folder, payload);
                    return SyncService.Scan(folder, SyncService.OwnFileName(), seen);
                });
                if (generation != _syncGeneration || folder != _config.SyncFolder) return;
                _syncWarned = false;
                SetSyncPending(candidates);
            }
            catch (Exception ex)
            {
                if (generation != _syncGeneration || folder != _config.SyncFolder) return;
                _syncDirty = true;
                if (!_syncWarned)
                {
                    _syncWarned = true;
                    Logger.Log("Sync", $"Check failed: {ex.Message}", "warn");
                    StatusText = "Sync: folder unavailable";
                }
            }
            finally { _syncGate.Release(); }
        }

        private void SetSyncPending(List<SyncCandidate> candidates)
        {
            _syncPending.Clear();
            _syncPending.AddRange(candidates);
            SyncPendingVisible = _syncPending.Count > 0;
            if (_syncPending.Count == 0) { SyncPendingText = ""; return; }

            var sources = _syncPending.Select(c => c.Label).Distinct().ToList();
            SyncPendingText = sources.Count == 1
                ? $"Sync: {_syncPending.Count} file(s) from {sources[0]}"
                : $"Sync: {_syncPending.Count} file(s), {sources.Count} machines";
            Logger.Log("Sync", $"Pending sync imports: {string.Join(", ", _syncPending.Select(c => c.FileName))}", "info");
        }

        /// <summary>Импортирует всё накопленное из папки-синка (клик по чипу в MAINTENANCE).</summary>
        private void ImportSyncedSettings()
        {
            if (_syncPending.Count == 0) return;
            var labels = string.Join(", ", _syncPending.Select(c => c.Label).Distinct());
            try
            {
                int added = 0, updated = 0, roots = 0;
                var batch = _syncPending.Select(c => (candidate: c, export: SyncService.ReadCandidate(c))).ToList();
                foreach (var (candidate, export) in batch)
                {
                    var r = ApplySyncedSettings(export);
                    added += r.added; updated += r.updated; roots += r.rootsAdded;
                    _config.SyncSeen[candidate.FileName] = candidate.Hash;
                }
                _store.Save(_config);
                _syncPending.Clear();
                SyncPendingVisible = false;
                SyncPendingText = "";
                StatusText = $"Sync imported: +{added}/~{updated} profiles, +{roots} roots ({labels})";
                Logger.Log("Sync", $"Sync import done ({labels}): +{added}/~{updated} profiles, +{roots} roots", "info");
                _ = CheckSyncAsync();
            }
            catch (Exception ex)
            {
                StatusText = $"Sync import error: {ex.Message}";
                Logger.Log("Sync", $"Sync import failed: {ex.Message}", "error");
                _ = CheckSyncAsync();
            }
        }

        private void SetSyncFolder()
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Select a folder synchronized between your machines (Dropbox, OneDrive, NAS). Profiles, project roots and theme travel through it automatically."
            };
            if (dialog.ShowDialog() != true) return;
            if (!string.Equals(_config.SyncFolder, dialog.FolderName, StringComparison.OrdinalIgnoreCase))
            {
                _config.SyncSeen.Clear();
                SetSyncPending(new());
            }
            _config.SyncFolder = dialog.FolderName;
            _store.Save(_config);
            StatusText = $"Sync folder set: {Path.GetFileName(dialog.FolderName)}";
            Logger.Log("Sync", $"Sync folder set: {dialog.FolderName}", "info");
            _ = CheckSyncAsync(); // fire-and-forget: не ждём чек синка в UI-потоке
        }
    }
}

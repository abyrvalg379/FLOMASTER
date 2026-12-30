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
        /// <summary>Мапа OCIO-оверрайдов корней (путь → имя конфига) — для UI/ребилда маркеров.</summary>
        public Dictionary<string, string> ProjectRootOcio => _config.ProjectRootOcio;

        /// <summary>Назначенный корню OCIO-конфиг (null — нет оверрайда).</summary>
        public string? GetProjectRootOcio(string root)
        {
            _config.ProjectRootOcio ??= new(); // гард: конфиг без поля/с null (свежая установка)
            return root != null && _config.ProjectRootOcio.TryGetValue(root, out var v) && !string.IsNullOrEmpty(v)
                ? v : null;
        }

        /// <summary>Назначить/снять OCIO-оверрайд корня (null/пусто — снять).</summary>
        public void SetProjectRootOcio(string root, string? ocioName)
        {
            if (string.IsNullOrEmpty(root)) return;
            _config.ProjectRootOcio ??= new(); // гард: конфиг без поля/с null (свежая установка)
            if (string.IsNullOrEmpty(ocioName)) _config.ProjectRootOcio.Remove(root);
            else _config.ProjectRootOcio[root] = ocioName;
            _store.Save(_config);
            OnPropertyChanged(nameof(ProjectRootOcio)); // маркер на чипе корня перестраивается
        }

        /// <summary>OCIO-оверрайд корня при открытии файла: самый глубокий корень с назначением,
        /// переключение ДО запуска. Возвращает фрагмент статуса либо null (нет/битый/уже тот).</summary>
        private string? ApplyProjectRootOcio(FileLaunchContext context)
        {
            var name = context.OcioName;
            if (string.IsNullOrEmpty(name)) return null;
            var root = context.OcioRoot;
            var cfg = OcioConfigs.FirstOrDefault(o => o.Name == name);
            if (cfg == null)
            {
                throw new InvalidOperationException($"OCIO '{name}' not found for project '{root}'. Check the root settings.");
            }
            if (SelectedOcio?.Name == cfg.Name) return null;
            SelectedOcio = cfg;
            var project = Path.GetFileName(UiHelper.NormalizePath(root));
            var msg = $"OCIO switched to {cfg.Name} for project {project}";
            Logger.Log("OCIO", msg, "info");
            return msg;
        }

        /// <summary>Мапа env-блоков корней (shot-контекст) — для UI/ребилда маркеров.</summary>
        public Dictionary<string, string> ProjectRootEnv => _config.ProjectRootEnv;

        /// <summary>Env-блок корня ("" — не настроен).</summary>
        public string GetProjectRootEnv(string root)
        {
            _config.ProjectRootEnv ??= new(); // гард: конфиг без поля/с null (свежая установка)
            return root != null && _config.ProjectRootEnv.TryGetValue(root, out var v) ? v ?? "" : "";
        }

        /// <summary>Назначить/снять env-блок корня (null/пусто — снять).</summary>
        public void SetProjectRootEnv(string root, string? env)
        {
            if (string.IsNullOrEmpty(root)) return;
            _config.ProjectRootEnv ??= new(); // гард: конфиг без поля/с null (свежая установка)
            if (string.IsNullOrWhiteSpace(env)) _config.ProjectRootEnv.Remove(root);
            else _config.ProjectRootEnv[root] = env;
            _store.Save(_config);
            OnPropertyChanged(nameof(ProjectRootEnv)); // маркер на чипе корня перестраивается
        }

        public bool IsProjectFile(string file) =>
            UiHelper.ProjectFileExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());

        /// <summary>
        /// Подбирает пресет под расширение файла (прощёлка .spp не уедет в блендер).
        /// Ищем маркер семейства в имени пресета и пути exe. Нет кандидата — null.
        /// </summary>
        public static Preset FindPresetForExtension(IEnumerable<Preset> presets, string file) =>
            ProjectCatalog.FindPresetForExtension(presets, file);

        /// <summary>Пин файла проекта: тумблер + персист + синк коллекции (вызывается из дашборда
        /// напрямую — команда через DataContext-прокси окна не резолвилась, клик уходил в строку).</summary>
        public void TogglePinProjectFile(string file)
        {
            if (file == null) return;
            var pinned = _config.PinnedProjectFiles.Contains(file);
            if (pinned) _config.PinnedProjectFiles.Remove(file);
            else _config.PinnedProjectFiles.Insert(0, file);
            _store.Save(_config);
            SyncPinnedProjectFiles();
            RefreshJumpList();
            StatusText = pinned ? "Unpinned" : $"Pinned: {Path.GetFileName(file)}";
        }

        // ============ КОРНИ ПРОЕКТОВ для панели Projects (read-only, файловые операции вне скоупа) ============

        // Файлы выбранного корня (плоский рекурсивный список, RelPath = путь от корня для метки)
        public ObservableCollection<BrowserFile> BrowserFiles { get; } = new();

        /// <summary>Выбранный в панели Projects корень.</summary>
        public string SelectedBrowserRoot
        {
            get => _selectedBrowserRoot;
            set { if (SetProperty(ref _selectedBrowserRoot, value)) RebuildBrowserFiles(); }
        }

        /// <summary>Поиск по имени внутри выбранного корня (пусто = все файлы).</summary>
        public string BrowserSearchText
        {
            get => _browserSearchText;
            set { if (SetProperty(ref _browserSearchText, value)) RebuildBrowserFiles(); }
        }

        private void RefreshProjectRoots()
        {
            _catalog.Invalidate();
            ProjectRoots.Clear();
            foreach (var r in _config.ProjectRoots) ProjectRoots.Add(r);
            // держим выбор корня валидным; смена триггерит RebuildBrowserFiles
            if (SelectedBrowserRoot == null || !ProjectRoots.Contains(SelectedBrowserRoot))
                SelectedBrowserRoot = ProjectRoots.FirstOrDefault();
            else RebuildBrowserFiles();
        }

        private readonly ProjectCatalog _catalog = new();
        private int _browserGeneration;

        public Task<ProjectFileInfo[]> GetProjectFilesAsync(string root, string filter = "") =>
            _catalog.GetProjectFilesAsync(root, filter, _config.ProjectsSort, _appSortOffset);

        /// <summary>Сортировка списка проектов: name — по имени файла (не по полному пути:
        /// путь ставил порядок папок выше имён — «идут чёрт знает как»), date — свежие сверху,
        /// app — группы по семейству DCC (blender/maya/houdini/nuke/painter, прочее в конец).
        /// appOffset — циклическая ротация семейств вправо (повторный клик по Apps):
        /// offset 1 ставит painter наверх, 2 — nuke, и т.д.; «прочее» в цикле не участвует.</summary>
        public static void SortProjectFiles(List<string> files, string mode, int appOffset = 0, Func<string, DateTime>? modified = null) =>
            ProjectCatalog.SortProjectFiles(files, mode, appOffset, modified);

        /// <summary>Смещение цикла APP-сортировки. Сессионное (в конфиг не пишется):
        /// фича про «поставить нужное наверх в моменте», рестарт возвращает канон.</summary>
        private int _appSortOffset;

        /// <summary>Повторный клик по активному Apps: цикл семейств вправо —
        /// painter → nuke → houdini → maya → blender; нужная группа наверху в момент.</summary>
        public void CycleAppSort()
        {
            _appSortOffset = (_appSortOffset + 1) % 5;
            RebuildBrowserFiles();
            Logger.Log("Projects", $"App sort cycle: {_appSortOffset}/5", "info");
        }

        /// <summary>Режим сортировки проектов в дашборде; персистится в конфиге.</summary>
        public string ProjectSort
        {
            get => _config.ProjectsSort;
            set
            {
                var v = value == "date" || value == "app" ? value : "name";
                if (v == _config.ProjectsSort) return;
                _config.ProjectsSort = v;
                if (v == "app") _appSortOffset = 0; // каждое включение Apps — с канонического порядка
                _store.Save(_config);
                OnPropertyChanged();
                RebuildBrowserFiles();
                Logger.Log("Projects", $"Sort: {v}", "info");
            }
        }

        private async void RebuildBrowserFiles()
        {
            var generation = ++_browserGeneration;
            BrowserFiles.Clear();
            var root = SelectedBrowserRoot;
            if (string.IsNullOrEmpty(root)) return;
            try
            {
                var filter = _browserSearchText?.Trim() ?? "";
                if (filter.Length > 0) await Task.Delay(180);
                if (generation != _browserGeneration) return;
                var files = await GetProjectFilesAsync(root, filter);
                if (generation != _browserGeneration) return;
                foreach (var f in files.DistinctBy(x => x.Path, StringComparer.OrdinalIgnoreCase))
                    BrowserFiles.Add(new BrowserFile { FullPath = f.Path, RelPath = Path.GetRelativePath(root, f.Path) });
            }
            catch (Exception ex) { Logger.Log("Projects", ex.Message, "warn"); }
        }

        private void AddProjectRoot()
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Select a folder containing projects" };
            if (dialog.ShowDialog() != true) return;
            TryAddProjectRoot(dialog.FolderName);
        }

        /// <summary>Кнопка «+» строки в браузере дашборда: добавить папку, не заходя в неё.</summary>
        public bool AddProjectRootFromBrowser(string path)
        {
            var added = TryAddProjectRoot(path);
            // новый корень сразу выбирается: Projects покажет его файлы без лишнего клика
            if (added && ProjectRoots.Contains(path)) SelectedBrowserRoot = path;
            return added;
        }

        /// <summary>Ядро добавления корня: дедуп, сохранение, статус. false = уже был в списке.</summary>
        private bool TryAddProjectRoot(string path)
        {
            path = (path ?? "").Trim();
            if (path == "" || !Directory.Exists(path)) { StatusText = "Folder not found"; return false; }
            if (_config.ProjectRoots.Contains(path)) { StatusText = "Project folder already added"; return false; }
            _config.ProjectRoots.Add(path);
            _store.Save(_config);
            RefreshProjectRoots();
            StatusText = $"Project folder added: {Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar))}";
            Logger.Log("Browser", $"Project root added: {path}", "info");
            return true;
        }

        /// <summary>Реордер корней драг-н-дропом чипов в дашборде: принимает полный новый
        /// порядок, персистит в конфиг и доводит ObservableCollection до него Move-ами
        /// (CollectionChanged сам пушит в папку-синк и перестраивает чипы окна).</summary>
        public void ReorderProjectRoots(IEnumerable<string> order)
        {
            var list = order.ToList();
            if (list.Count != _config.ProjectRoots.Count || list.Any(p => !_config.ProjectRoots.Contains(p))) return;
            if (list.SequenceEqual(_config.ProjectRoots)) return; // ничего не поменяли
            _config.ProjectRoots = list;
            _store.Save(_config);
            for (var i = 0; i < list.Count; i++)
            {
                var idx = ProjectRoots.IndexOf(list[i]);
                if (idx >= 0 && idx != i) ProjectRoots.Move(idx, i);
            }
            Logger.Log("Browser", "Project roots reordered", "info");
        }

        private void RemoveProjectRoot(string? path)
        {
            if (path == null || !_config.ProjectRoots.Contains(path)) return;
            var result = MessageBox.Show($"Remove project folder \"{path}\"?", "FLOMASTER",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
            _config.ProjectRoots.Remove(path);
            _store.Save(_config);
            RefreshProjectRoots();
            StatusText = "Project folder removed";
        }

        private void SyncPinnedProjectFiles()
        {
            PinnedProjectFiles.Clear();
            foreach (var f in _config.PinnedProjectFiles) PinnedProjectFiles.Add(f);
        }
    }
}

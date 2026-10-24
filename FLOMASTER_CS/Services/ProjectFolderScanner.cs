using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FLOMASTER.Services
{
    /// <summary>Строка браузера дашборда: папка, файл проекта DCC или логический диск.</summary>
    public class FolderEntry
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        /// <summary>Папка: в ней (до 3 уровней вниз) есть файл проекта DCC; файл: сам является им.</summary>
        public bool IsProject { get; set; }
        /// <summary>Расширение-находка без точки («blend», «hip») для бейджа строки; null у прочих.</summary>
        public string? ProjectKind { get; set; }
        /// <summary>Строка-файл: клик открывает его в DCC, «+» добавляет родительскую папку в корни.</summary>
        public bool IsFile { get; set; }
        /// <summary>Логический диск (стартовый экран браузера): клик входит, «+» недоступен.</summary>
        public bool IsDrive { get; set; }

        /// <summary>Текст мини-бейджа в строке: расширение проекта, «drive» или null.</summary>
        public string? Badge => IsProject ? ProjectKind : (IsDrive ? "drive" : null);
    }

    /// <summary>
    /// Обход для шторки-браузера в дашборде. Подпапки первого уровня помечаются «проектные»
    /// поиском файла DCC до 3 уровней вниз (blender-проекты держат .blend в scenes/ и т.п.);
    /// сами файлы проектов первого уровня показываются строками-файлами (клик — открыть в DCC).
    /// Недоступные каталоги и reparse points пропускаются молча — браузер не падает.
    /// </summary>
    public static class ProjectFolderScanner
    {
        private const int MaxDepth = 3;      // уровни вниз от подпапки при поиске файла проекта
        private const int MaxEntries = 2000; // защита от гигантских деревьев (после — считаем «не проект»)

        /// <summary>Подпапки (по имени), затем файлы проектов (по имени) первого уровня dir.
        /// dir недоступен/не существует → пусто.</summary>
        public static List<FolderEntry> Scan(string dir)
        {
            var result = new List<FolderEntry>();
            IEnumerable<string> subDirs;
            try { subDirs = Directory.EnumerateDirectories(dir); }
            catch (Exception) { return result; }

            foreach (var full in subDirs)
            {
                FileAttributes attrs;
                try { attrs = File.GetAttributes(full); }
                catch (Exception) { continue; }
                if (attrs.HasFlag(FileAttributes.ReparsePoint)) continue; // junction/symlink: циклы и дубли

                var entry = new FolderEntry
                {
                    Name = Path.GetFileName(full),
                    Path = full,
                    ProjectKind = FindProjectKind(full, 0, out _)
                };
                entry.IsProject = entry.ProjectKind != null;
                result.Add(entry);
            }
            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            foreach (var file in ProjectFiles(dir))
                result.Add(new FolderEntry
                {
                    Name = Path.GetFileName(file),
                    Path = file,
                    IsFile = true,
                    IsProject = true,
                    ProjectKind = Path.GetExtension(file).TrimStart('.').ToLowerInvariant()
                });
            return result;
        }

        /// <summary>Логические диски как строки стартового экрана (C: — метка · N GB free).</summary>
        public static List<FolderEntry> ListDrives()
        {
            return DriveInfo.GetDrives()
                .Where(d => d.IsReady)
                .Select(d => new FolderEntry
                {
                    Name = $"{d.RootDirectory.FullName} — {DriveLabel(d)}",
                    Path = d.RootDirectory.FullName,
                    IsDrive = true
                })
                .ToList();
        }

        /// <summary>Файлы проектов DCC в самом dir (первый уровень, по имени).</summary>
        private static List<string> ProjectFiles(string dir)
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir); }
            catch (Exception) { return new List<string>(); }
            return files
                .Where(f => UiHelper.ProjectFileExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string DriveLabel(DriveInfo d)
        {
            try
            {
                var label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.DriveType.ToString() : d.VolumeLabel;
                return d.IsReady && d.TotalSize > 0
                    ? $"{label} · {d.TotalFreeSpace / (1L << 30)} GB free"
                    : label;
            }
            catch (Exception) { return d.DriveType.ToString(); }
        }

        /// <summary>Первое найденное расширение проекта внутри папки (глубина ≤3, лимит записей).
        /// out budget — сколько записей просмотрено: родитель может вычесть из общего лимита.</summary>
        private static string? FindProjectKind(string dir, int depth, out int visited)
        {
            visited = 0;
            if (depth >= MaxDepth) return null;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir); }
            catch (Exception) { return null; }

            foreach (var file in files)
            {
                if (++visited > MaxEntries) return null;
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (UiHelper.ProjectFileExtensions.Contains(ext))
                    return ext.TrimStart('.');
            }

            string? found = null;
            IEnumerable<string> subDirs;
            try { subDirs = Directory.EnumerateDirectories(dir); }
            catch (Exception) { return null; }
            foreach (var sub in subDirs)
            {
                if (++visited > MaxEntries) return null;
                FileAttributes attrs;
                try { attrs = File.GetAttributes(sub); }
                catch (Exception) { continue; }
                if (attrs.HasFlag(FileAttributes.ReparsePoint)) continue;

                found = FindProjectKind(sub, depth + 1, out var childVisited);
                visited += childVisited;
                if (found != null) return found;
            }
            return null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace FLOMASTER.Services
{
    public sealed record ProjectFileInfo(string Path, long Size, DateTime ModifiedUtc);

    /// <summary>Общий снимок для WPF и HTML. Параллельные запросы одного корня разделяют один обход.</summary>
    public sealed class ProjectFileIndex
    {
        private readonly Dictionary<(string Root, string Filter), (long Time, Task<ProjectFileInfo[]> Scan)> _cache = new();
        private readonly SemaphoreSlim _slots = new(2);
        private readonly Func<string, string, ProjectFileInfo[]> _read;

        public ProjectFileIndex(Func<string, string, ProjectFileInfo[]>? read = null) => _read = read ?? Read;

        public void Invalidate()
        {
            lock (_cache) _cache.Clear();
        }

        public Task<ProjectFileInfo[]> GetAsync(string root, string filter = "")
        {
            if (string.IsNullOrEmpty(root)) return Task.FromResult(Array.Empty<ProjectFileInfo>());
            var key = (root, filter);
            lock (_cache)
            {
                if (_cache.TryGetValue(key, out var hit) && !hit.Scan.IsFaulted &&
                    (!hit.Scan.IsCompleted || Environment.TickCount64 - hit.Time < 20000)) return hit.Scan;
                if (_cache.Count >= 32)
                {
                    var oldest = _cache.OrderBy(p => p.Value.Time).FirstOrDefault(p => p.Value.Scan.IsCompleted);
                    if (oldest.Value.Scan == null) return ReadAsync(root, filter);
                    _cache.Remove(oldest.Key);
                }
                var task = ReadAsync(root, filter);
                _cache[key] = (Environment.TickCount64, task);
                return task;
            }
        }

        private async Task<ProjectFileInfo[]> ReadAsync(string root, string filter)
        {
            await _slots.WaitAsync().ConfigureAwait(false);
            try { return await Task.Run(() => _read(root, filter)).ConfigureAwait(false); }
            finally { _slots.Release(); }
        }

        private static ProjectFileInfo[] Read(string root, string filter)
        {
            var files = new List<ProjectFileInfo>();
            void Walk(DirectoryInfo dir, int depth)
            {
                try
                {
                    foreach (var file in dir.EnumerateFiles())
                    {
                        if (!UiHelper.ProjectFileExtensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase) ||
                            !file.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                        try { files.Add(new(file.FullName, file.Length, file.LastWriteTimeUtc)); }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                        if (files.Count == 300) return;
                    }
                    if (depth >= 6) return;
                    foreach (var child in dir.EnumerateDirectories())
                    {
                        if ((child.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0)
                            continue;
                        Walk(child, depth + 1);
                        if (files.Count == 300) return;
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            try { Walk(new DirectoryInfo(root), 0); }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { }
            return files.ToArray();
        }
    }
}

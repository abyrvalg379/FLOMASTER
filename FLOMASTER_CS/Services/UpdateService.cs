using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace FLOMASTER.Services
{
    /// <summary>Проверка и установка обновлений с GitHub Releases (только встроенные средства).</summary>
    public static class UpdateService
    {
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
        private const string ReleasesApi = "https://api.github.com/repos/abyrvalg379/FLOMASTER/releases/latest";

        public static Version CurrentVersion =>
            Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);

        /// <summary>
        /// Чистое сравнение: тег релиза (v2.4.1 / 2.4.1) новее локальной версии?
        /// Сравнение по Major.Minor.Build (ревизия сборки не участвует).
        /// Неразборчивый тег — обновления нет.
        /// </summary>
        private static Version Normalize3(Version v)
        {
            // "2.5" и "2" парсятся с Build/Minor = -1 — добиваем нулями до трёх компонентов
            if (v.Build < 0) return new Version(v.Major, Math.Max(v.Minor, 0), 0);
            return new Version(Math.Max(v.Major, 0), v.Minor, v.Build);
        }

        public static bool IsUpdateAvailable(string tag, Version current)
        {
            var clean = (tag ?? "").TrimStart('v');
            if (!Version.TryParse(clean, out var parsed)) return false;

            // обе стороны режутся до Major.Minor.Build — ревизия сборки не участвует
            var remote = Normalize3(parsed);
            var local = Normalize3(current);
            return remote > local;
        }

        /// <summary>Юзер решил пропустить эту версию («Пропустить версию» в настройках):
        /// теги сравниваются без учёта регистра и ведущего «v»/«V». Пустой skip — ничего не пропущено.</summary>
        public static bool IsSkipped(string tag, string skipVersion)
        {
            var skip = (skipVersion ?? "").Trim();
            if (skip.Length == 0) return false;
            return string.Equals((tag ?? "").Trim().TrimStart('v', 'V'), skip.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Тег, URL, заметки релиза и страница релиза из вложений последнего релиза, если он новее текущего.
        /// Качаем версионированный ZIP (exe + ocio): точечная замена одного exe оставляла
        /// машины без папки ocio — SP запускался без env var молча (реальный кейс, 01.10).
        /// Fallback на exe-вложение, если ZIP в релизе нет.
        /// Заметки (body) и html_url едут в том же ответе API — отдельных запросов нет.
        /// </summary>
        public static async Task<(string? tag, string? url, bool isZip, string? notes, string? htmlUrl)> CheckAsync()
        {
            Http.DefaultRequestHeaders.UserAgent.ParseAdd("FLOMASTER");
            var json = await Http.GetStringAsync(ReleasesApi).ConfigureAwait(false);

            var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([^\"]+)\"").Groups[1].Value;
            if (!IsUpdateAvailable(tag, CurrentVersion)) return (null, null, false, null, null);

            var (url, isZip) = SelectUpdateAsset(json);
            if (url == null) return (null, null, false, null, null);

            var (rawNotes, htmlUrl) = ExtractReleaseInfo(json);
            return ("v" + tag, url, isZip, rawNotes, htmlUrl);
        }

        /// <summary>
        /// body (markdown-заметки релиза) и html_url страницы релиза из ответа GitHub API.
        /// Парс через System.Text.Json: body содержит экранированные \n/кавычки, regex хрупок.
        /// Нечитаемый ответ — (null, null): баннер останется без What's new, не критично.
        /// </summary>
        public static (string? notes, string? htmlUrl) ExtractReleaseInfo(string releaseJson)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(releaseJson);
                var root = doc.RootElement;
                var notes = root.TryGetProperty("body", out var b) && b.ValueKind == System.Text.Json.JsonValueKind.String
                    ? b.GetString()
                    : null;
                var html = root.TryGetProperty("html_url", out var h) && h.ValueKind == System.Text.Json.JsonValueKind.String
                    ? h.GetString()
                    : null;
                return (notes, html);
            }
            catch
            {
                return (null, null);
            }
        }

        /// <summary>
        /// Markdown заметок к виду для баннера: снять ##-заголовки и **жирный**, схлопнуть
        /// пустые строки, обрезать по капу (полный текст — по ссылке «Full notes on GitHub»).
        /// </summary>
        public static string CleanupNotes(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";

            var lines = raw.Replace("\r\n", "\n").Split('\n').Select(l =>
            {
                var t = l.TrimStart();
                if (t.StartsWith("#")) t = t.TrimStart('#').Trim();
                return t.Replace("**", "").Replace("`", "");
            });
            var text = Regex.Replace(string.Join("\n", lines), "\n{3,}", "\n\n").Trim();

            const int cap = 4000;
            return text.Length <= cap ? text : text[..cap].TrimEnd() + "\n…";
        }

        /// <summary>
        /// Выбор вложения обновления: версионированный ZIP (FLOMASTER_v*.zip) важнее exe.
        /// Автобандл FLOMASTER_Windows.zip и source-архивы (…/archive/refs/tags/*.zip) не берём.
        /// </summary>
        public static (string? url, bool isZip) SelectUpdateAsset(string releaseJson)
        {
            var zip = Regex.Match(releaseJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]*/FLOMASTER_v[^\"]*\\.zip)\"");
            if (zip.Success) return (zip.Groups[1].Value, true);

            var exe = Regex.Match(releaseJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]*/FLOMASTER\\.exe)\"").Groups[1].Value;
            return exe == "" ? ((string?)null, false) : (exe, false);
        }

        public static async Task DownloadAsync(string url, string destPath, Action<long, long>? progress = null)
        {
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? -1;
            await using var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
            await using var dst = File.Create(destPath);
            var buf = new byte[1 << 16];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buf, 0, n).ConfigureAwait(false);
                done += n;
                progress?.Invoke(done, total);
            }
        }

        /// <summary>Убирает бэкап прошлой установки (best effort: Program Files без админа — просто лежит).</summary>
        public static void CleanupOldInstall()
        {
            try
            {
                var exe = Process.GetCurrentProcess().MainModule?.FileName;
                if (exe != null && File.Exists(exe + ".old")) File.Delete(exe + ".old");
            }
            catch { /* не критично */ }
        }

        // Проверяем тот же файл, для которого затем сверяется хеш в процессе обновления.
        internal static string ValidateBundle(string path)
        {
            if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A full FLOMASTER ZIP is required.");
            using var file = File.OpenRead(path);
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file));
            file.Position = 0;
            using var zip = new System.IO.Compression.ZipArchive(file);
            var files = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var requiredLuts = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in zip.Entries)
            {
                var name = item.FullName.Replace('\\', '/');
                if (name.StartsWith('/') || name.Contains(':') ||
                    name.Split('/').Any(s => s == ".." || s == "." || (s.Length > 0 && s.TrimEnd(' ', '.') != s)))
                    throw new InvalidDataException("Invalid package path: " + name);
                if (name.EndsWith('/')) continue;
                if (item.Length == 0) continue;
                if (!files.Add(name)) throw new InvalidDataException("Duplicate package file: " + name);
                if (name.Equals("ocio/config.ocio", StringComparison.OrdinalIgnoreCase))
                {
                    using var config = new StreamReader(item.Open());
                    while (config.ReadLine() is { } line)
                    {
                        var lut = Regex.Match(line, @"!<FileTransform>\s*\{\s*src:\s*([^,}]+)");
                        if (lut.Success) requiredLuts.Add("ocio/luts/" + lut.Groups[1].Value.Trim().Trim('"'));
                    }
                }
                if (name.Equals("FLOMASTER.exe", StringComparison.OrdinalIgnoreCase))
                {
                    using var exe = item.Open();
                    if (exe.ReadByte() != 'M' || exe.ReadByte() != 'Z')
                        throw new InvalidDataException("Invalid application image.");
                }
            }
            foreach (var required in new[] {
                "FLOMASTER.exe", "ocio/config.ocio", "ocio/configs/ACES 1.3.ocio",
                "ocio/configs/ACES 2.0 Studio.ocio"
            })
                if (!files.Contains(required)) throw new InvalidDataException("Missing package file: " + required);
            if (requiredLuts.Count == 0 || !requiredLuts.IsSubsetOf(files))
                throw new InvalidDataException("Missing OCIO LUTs.");
            return digest;
        }

        public static void ApplyDownloadedUpdate(string downloadedPath, string exePath) =>
            StartVerifiedUpdate(downloadedPath, exePath, ValidateBundle(downloadedPath));

        internal static void StartVerifiedUpdate(string downloadedPath, string exePath, string digest)
        {
            using var resource = typeof(UpdateService).Assembly.GetManifestResourceStream("FlomasterUpdate.ps1")
                ?? throw new IOException("Missing update component.");
            using var reader = new StreamReader(resource);
            var script = reader.ReadToEnd() + "\n" +
                "$ErrorActionPreference='Stop'\ntry {\n" +
                $"Invoke-FlomasterBundleUpdate -Archive {Ps(downloadedPath)} -Executable {Ps(exePath)} " +
                $"-Digest '{digest}' -LauncherId {Environment.ProcessId}\n" +
                "} catch { Add-Type -AssemblyName System.Windows.Forms; " +
                "[void][Windows.Forms.MessageBox]::Show($_.Exception.Message, 'FLOMASTER update'); exit 1 }\n" +
                $"& \"$env:WINDIR\\explorer.exe\" {Ps(exePath)}\n";
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            using var helper = Process.Start(new ProcessStartInfo(shell,
                "-NoProfile -NonInteractive -EncodedCommand " + encoded)
            {
                WorkingDirectory = Environment.SystemDirectory,
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            }) ?? throw new InvalidOperationException("Failed to start update helper.");
        }

        /// <summary>PS-одинарные кавычки: пути с пробелами/кириллицей/апострофами не рвут скрипт.</summary>
        private static string Ps(string s) => "'" + (s ?? "").Replace("'", "''") + "'";
    }
}

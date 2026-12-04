using System;
using System.Collections.Generic;
using System.IO;

namespace FLOMASTER.Services
{
    public static class Logger
    {
        private static readonly string LogDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FLOMASTER");
        private static readonly string LogPath = Path.Combine(LogDir, "flomaster.log");

        /// <summary>Минимальный уровень системного лога: debug &lt; info &lt; warn &lt; error. LAUNCH не фильтруется.</summary>
        public static string MinLevel { get; set; } = "info";

        public static string LogFilePath => LogPath;

        private static int Rank(string level) => (level ?? "info").ToLowerInvariant() switch
        {
            "debug" => 0,
            "warn" => 2,
            "error" => 3,
            _ => 1
        };

        // Legacy method (backward compatibility)
        public static void Log(string appName, string exePath, string ocioName, string args)
        {
            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var user = Environment.UserName;
            var argsStr = string.IsNullOrEmpty(args) ? "-" : Sanitize(args);
            var line = $"{timestamp}|{user}|LAUNCH|{Sanitize(appName)}|{ocioName}|{argsStr}|{Sanitize(exePath)}";
            AppendLine(line);
        }

        // System log with level
        public static void Log(string source, string message, string level = "info")
        {
            if (Rank(level) < Rank(MinLevel)) return;
            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var line = $"{timestamp}|{level.ToUpper()}|{Sanitize(source)}|{Sanitize(message)}";
            AppendLine(line);
        }

        public static List<string> GetLastEntries(int count = 30)
        {
            try
            {
                if (File.Exists(LogPath))
                {
                    var lines = File.ReadAllLines(LogPath);
                    return lines.Length > count ? new List<string>(lines[^count..]) : new List<string>(lines);
                }
            }
            catch { }
            return new();
        }

        private static void AppendLine(string line)
        {
            try
            {
                if (!Directory.Exists(LogDir))
                    Directory.CreateDirectory(LogDir);
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
            catch { }
        }

        private static string Sanitize(string input)
        {
            if (string.IsNullOrEmpty(input)) return "-";
            return input.Replace("|", "/").Replace("\r", "").Replace("\n", " ");
        }
    }
}

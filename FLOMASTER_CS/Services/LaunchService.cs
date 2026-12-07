using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using FLOMASTER.Models;

namespace FLOMASTER.Services
{
    public interface ILaunchService
    {
        /// <summary>
        /// Запускает exe с аргументами и OCIO (вариант конфига собирается при переопределениях ролей).
        /// env — «KEY=VALUE» построчно, мержится поверх системного окружения (пусто = не трогать).
        /// nukeInject — per-launch инжект OCIO в Nuke (scope B) вместо env-лока; false = старое поведение.
        /// workingDir — рабочая папка процесса (null — папка exe; файловые запуски ставят папку файла).
        /// Возвращает null при успехе, иначе сообщение об ошибке ("App not found" — особый случай).
        /// </summary>
        string? Launch(string exePath, string presetName, OcioConfig ocio, Dictionary<string, string> roleOverrides, string args, string env = "", bool nukeInject = true, string? workingDir = null);
    }

    public class LaunchService : ILaunchService
    {
        private readonly IOcioService _ocio;

        public LaunchService(IOcioService ocio)
        {
            _ocio = ocio;
        }

        public string? Launch(string exePath, string presetName, OcioConfig ocio, Dictionary<string, string> roleOverrides, string args, string env = "", bool nukeInject = true, string? workingDir = null)
        {
            if (!File.Exists(exePath)) return "App not found";
            try
            {
                var psi = new ProcessStartInfo { FileName = exePath, UseShellExecute = false };
                if (!string.IsNullOrWhiteSpace(args)) psi.Arguments = args;
                // не наследуем CWD FLOMASTER (после автообновления из elevated-PS это System32);
                // файловые запуски передают папку файла
                var dir = workingDir ?? Path.GetDirectoryName(exePath);
                if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;

                // переопределения ролей -> вариант конфига в %APPDATA% (канон не трогается)
                string? variantPath = null;
                if (ocio != null && roleOverrides is { Count: > 0 })
                    variantPath = _ocio.BuildVariant(ocio.Path, roleOverrides, presetName);
                _ocio.ApplyOcio(psi, ocio, exePath, variantPath, nukeInject);

                // env профиля поверх системного окружения ДОЧЕРНЕГО процесса (UseShellExecute=false
                // делает словарь писабельным; собственное окружение FLOMASTER не трогаем)
                ApplyEnv(psi, env);

                Process.Start(psi);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>Append-семантика Houdini: «&» в значении = текущее значение переменной
        /// (пустое — схлопывается); несколько «&» заменяются все; без «&» — полная замена.</summary>
        public static string ExpandEnvValue(string value, string? current)
        {
            value ??= "";
            return value.Contains('&') ? value.Replace("&", current ?? "") : value;
        }

        /// <summary>Применение env к ProcessStartInfo ДО запуска (юнит-тестируемо, без процесса):
        /// строки envText поверх унаследованного окружения psi, с &-семантикой.
        /// projectRoot/filePath — контекст для токенов %PROJECT_ROOT%/%FILE%/%FILE_DIR%.</summary>
        public static void ApplyEnv(ProcessStartInfo psi, string envText, string? projectRoot = null, string? filePath = null)
        {
            foreach (var (key, value) in ParseEnv(envText))
            {
                string? current = psi.EnvironmentVariables.ContainsKey(key) ? psi.EnvironmentVariables[key] : null;
                psi.EnvironmentVariables[key] = ExpandEnvValue(ExpandProjectTokens(value, projectRoot, filePath), current);
            }
        }

        /// <summary>Токены shot-контекста: %PROJECT_ROOT% — корень проекта, %FILE% — файл запуска,
        /// %FILE_DIR% — его папка. Без контекста токены раскрываются в пустую строку.</summary>
        public static string ExpandProjectTokens(string text, string? projectRoot, string? filePath)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            var t = text
                .Replace("%PROJECT_ROOT%", projectRoot ?? "")
                .Replace("%FILE_DIR%", string.IsNullOrEmpty(filePath) ? "" : Path.GetDirectoryName(filePath) ?? "")
                .Replace("%FILE%", filePath ?? "");
            return t;
        }

        /// <summary>Разбор «KEY=VALUE» построчно: пустые и битые (без '=') строки пропускаются,
        /// пробелы по краям срезаются, значение может содержать '='.</summary>
        public static List<(string Key, string Value)> ParseEnv(string envText)
        {
            var result = new List<(string Key, string Value)>();
            foreach (var raw in (envText ?? "").Split('\n', '\r'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                result.Add((line[..eq].Trim(), line[(eq + 1)..].Trim()));
            }
            return result;
        }
    }
}

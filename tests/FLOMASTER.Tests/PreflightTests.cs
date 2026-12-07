#nullable enable
using System;
using System.IO;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Preflight файлового запуска: предупреждения об окружении до старта DCC.</summary>
    public class PreflightTests : IDisposable
    {
        private readonly string _dir;

        public PreflightTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "flm_preflight_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void AllGood_EmptyWarning()
        {
            var file = Path.Combine(_dir, "shot.blend");
            File.WriteAllText(file, "x");
            var ocio = Path.Combine(_dir, "config.ocio");
            File.WriteAllText(ocio, "x");

            var warn = UiHelper.PreflightCheck(file, _dir, ocio);

            Assert.Equal("", warn);
        }

        [Fact]
        public void MissingRoot_Warns()
        {
            var file = Path.Combine(_dir, "shot.blend");
            File.WriteAllText(file, "x");

            var warn = UiHelper.PreflightCheck(file, Path.Combine(_dir, "no_such_root"), null);

            Assert.Contains("project root", warn);
        }

        [Fact]
        public void MissingOcioFile_Warns()
        {
            var file = Path.Combine(_dir, "shot.blend");
            File.WriteAllText(file, "x");

            var warn = UiHelper.PreflightCheck(file, _dir, Path.Combine(_dir, "gone.ocio"));

            Assert.Contains("OCIO config", warn);
        }

        [Fact]
        public void NoOcioAndNoRoot_Silent()
        {
            var file = Path.Combine(_dir, "shot.blend");
            File.WriteAllText(file, "x");

            var warn = UiHelper.PreflightCheck(file, null, null);

            Assert.Equal("", warn);
        }
    }
}

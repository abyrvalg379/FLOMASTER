using System;
using System.IO;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Чистка вариантов OCIO: старые эфемерные артефакты запусков уходят, свежие остаются.</summary>
    public class VariantPruneTests : IDisposable
    {
        private readonly string _dir;

        public VariantPruneTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "flm_variants_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void PruneVariants_RemovesOld_KeepsFresh()
        {
            var old = Path.Combine(_dir, "preset-aaaaaaaa.ocio");
            var fresh = Path.Combine(_dir, "preset-bbbbbbbb.ocio");
            File.WriteAllText(old, "roles:\n  scene_linear: raw\n");
            File.WriteAllText(fresh, "roles:\n  scene_linear: raw\n");
            File.SetLastWriteTime(old, DateTime.Now.AddDays(-45));
            File.SetLastWriteTime(fresh, DateTime.Now.AddDays(-2));

            OcioService.PruneVariants(TimeSpan.FromDays(30), _dir);

            Assert.False(File.Exists(old));
            Assert.True(File.Exists(fresh));
        }

        [Fact]
        public void PruneVariants_MissingDir_DoesNotThrow()
        {
            OcioService.PruneVariants(TimeSpan.FromDays(30), Path.Combine(_dir, "nope"));
        }
    }
}

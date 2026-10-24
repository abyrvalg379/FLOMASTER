using System.IO;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Сканер папок шторки-браузера: метка «проектная» по файлу DCC в корне подпапки.</summary>
    public class ProjectFolderScannerTests
    {
        private static string TempRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), "flomaster_scan_" + Path.GetRandomFileName());
            Directory.CreateDirectory(root);
            return root;
        }

        [Fact]
        public void Scan_MarksProjectFoldersAndSortsByName()
        {
            var root = TempRoot();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "b_maya_project"));
                File.WriteAllText(Path.Combine(root, "b_maya_project", "shot010.ma"), "");
                Directory.CreateDirectory(Path.Combine(root, "a_blend_project"));
                File.WriteAllText(Path.Combine(root, "a_blend_project", "model_v3.blend"), "");
                Directory.CreateDirectory(Path.Combine(root, "c_empty"));
                Directory.CreateDirectory(Path.Combine(root, "d_text_only"));
                File.WriteAllText(Path.Combine(root, "d_text_only", "notes.txt"), "");
                // файл в корне сканируемого каталога — показывается строкой-файлом (клик = открыть в DCC)
                File.WriteAllText(Path.Combine(root, "loose.blend"), "");

                var entries = ProjectFolderScanner.Scan(root);

                Assert.Equal(5, entries.Count);
                Assert.Equal("a_blend_project", entries[0].Name); // сортировка по имени, не по алфавиту находок
                Assert.True(entries[0].IsProject);
                Assert.Equal("blend", entries[0].ProjectKind);
                Assert.True(entries[1].IsProject);
                Assert.Equal("ma", entries[1].ProjectKind);
                Assert.False(entries[2].IsProject);
                Assert.Null(entries[2].ProjectKind);
                Assert.False(entries[3].IsProject);
                // последняя строка — файл проекта первого уровня
                Assert.Equal("loose.blend", entries[4].Name);
                Assert.True(entries[4].IsFile);
                Assert.True(entries[4].IsProject);
                Assert.Equal("blend", entries[4].ProjectKind);
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void Scan_DeepProjectFilesMarkFolder()
        {
            var root = TempRoot();
            try
            {
                // blender-паттерн: .blend лежит в подпапке scenes/ внутри папки проекта
                var scenes = Path.Combine(root, "shot_010", "scenes");
                Directory.CreateDirectory(scenes);
                File.WriteAllText(Path.Combine(scenes, "anim.blend"), "");

                var entries = ProjectFolderScanner.Scan(root);
                Assert.Single(entries);
                Assert.True(entries[0].IsProject);
                Assert.Equal("blend", entries[0].ProjectKind);
                Assert.False(entries[0].IsFile);
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void Scan_InaccessibleDir_ReturnsEmpty()
        {
            Assert.Empty(ProjectFolderScanner.Scan(Path.Combine(Path.GetTempPath(), "flomaster_no_such_" + Path.GetRandomFileName())));
        }

        [Fact]
        public void Badge_MirrorsProjectKind()
        {
            var project = new FolderEntry { IsProject = true, ProjectKind = "hip" };
            var plain = new FolderEntry();
            var drive = new FolderEntry { IsDrive = true };
            Assert.Equal("hip", project.Badge);
            Assert.Null(plain.Badge);
            Assert.Equal("drive", drive.Badge);
        }

        [Fact]
        public void ListDrives_ReturnsReadyDrivesWithRootPaths()
        {
            var drives = ProjectFolderScanner.ListDrives();
            Assert.NotEmpty(drives);
            Assert.Contains(drives, d => d.IsDrive);
            Assert.All(drives, d => Assert.True(d.Path.EndsWith(Path.DirectorySeparatorChar) || d.Path.EndsWith(Path.AltDirectorySeparatorChar)));
            Assert.All(drives, d => Assert.False(d.IsProject));
        }
    }
}

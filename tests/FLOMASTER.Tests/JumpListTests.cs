using System.Collections.Generic;
using System.Linq;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>Jumplist: сборка пунктов (чистая часть сервиса; сам COM-мутаж не юнитится).</summary>
    public class JumpListTests
    {
        [Theory]
        [InlineData("Projects", "Test Scene.hip", "--open \"D:\\QA dir\\Test Scene.hip\"")]
        [InlineData("Profiles", "Render farm", "--launch \"Render farm\"")]
        public void ShellTask_PreservesTitleCategoryAndCommand(string category, string title, string args)
        {
            const string exe = @"C:\Program Files\FLOMASTER\FLOMASTER.exe";
            var task = JumpListService.CreateTask(exe, category, (title, args));
            Assert.Equal(title, task.Title);
            Assert.Equal(category, task.CustomCategory);
            Assert.Equal(exe, task.ApplicationPath);
            Assert.Equal(exe, task.IconResourcePath);
            Assert.Equal(args, task.Arguments);
        }
        [Fact]
        public void BuildItems_PinnedFirst_RecentDeduped_ProfilesLast()
        {
            var pinned = new List<(string, string)> { ("pinned.blend", @"E:\proj\pinned.blend") };
            var recent = new List<(string, string)>
            {
                ("pinned.blend", @"E:\proj\pinned.blend"), // дубль пина — выкидывается
                ("shot.blend", @"E:\proj\shot.blend"),
            };
            var profiles = new List<string> { "Render farm" };

            var items = JumpListService.BuildItems(pinned, recent, profiles);

            Assert.Equal(3, items.Count);
            Assert.Equal("--open \"E:\\proj\\pinned.blend\"", items[0].Arguments);
            Assert.Equal("--open \"E:\\proj\\shot.blend\"", items[1].Arguments);
            Assert.Equal("--launch \"Render farm\"", items[2].Arguments);
        }

        [Fact]
        public void BuildItems_CapsAt8()
        {
            var pinned = Enumerable.Range(0, 10).Select(i => ($"p{i}.blend", $"E:\\p{i}.blend")).ToList();

            var items = JumpListService.BuildItems(pinned, new List<(string, string)>(), Enumerable.Empty<string>());

            Assert.Equal(8, items.Count);
        }

        [Fact]
        public void BuildItems_Empty_Empty()
        {
            Assert.Empty(JumpListService.BuildItems(
                Enumerable.Empty<(string, string)>(), Enumerable.Empty<(string, string)>(), Enumerable.Empty<string>()));
        }
    }
}

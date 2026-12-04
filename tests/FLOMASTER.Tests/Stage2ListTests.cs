using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FLOMASTER.Models;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    public class Stage2ListTests
    {
        private static List<RecentEntry> Deserialize(string json)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new RecentEntryListConverter());
            return JsonSerializer.Deserialize<List<RecentEntry>>(json, options)!;
        }

        [Fact]
        public void RecentConverter_MigratesLegacyStrings()
        {
            var list = Deserialize(@"[""C:\\proj\\scene.blend"",""D:\\shot\\v001.nk""]");
            Assert.Equal(2, list.Count);
            Assert.Equal(@"C:\proj\scene.blend", list[0].Path);
            Assert.Equal(DateTime.MinValue, list[0].LastOpened); // времени не было — миграция заполняет минимумом
        }

        [Fact]
        public void RecentConverter_ReadsNewFormat()
        {
            var list = Deserialize(@"[{""path"":""C:\\a.ma"",""lastOpened"":""2026-12-04T10:30:00Z""}]");
            Assert.Single(list);
            Assert.Equal(@"C:\a.ma", list[0].Path);
            Assert.NotEqual(DateTime.MinValue, list[0].LastOpened);
        }

        [Fact]
        public void RecentConverter_MixedAndBrokenItems_AreTolerated()
        {
            var list = Deserialize(@"[""C:\\ok.blend"",{""path"":""D:\\obj.nk""},{},123,""D:\\two.hip""]");
            Assert.Equal(3, list.Count);
            Assert.Equal(@"C:\ok.blend", list[0].Path);
            Assert.Equal(@"D:\obj.nk", list[1].Path);
            Assert.Equal(@"D:\two.hip", list[2].Path);
        }

        [Fact]
        public void PinnedFirst_PutsPinsOnTop_KeepsRestOrder()
        {
            var files = new[] { "a.blend", "b.nk", "c.ma", "d.hip" };
            var pins = new[] { "c.ma", "a.blend" };
            var result = UiHelper.PinnedFirst(files, pins);
            // порядок пинов — по pin-списку, хвост — исходный
            Assert.Equal(new[] { "c.ma", "a.blend", "b.nk", "d.hip" }, result);
        }

        [Fact]
        public void PinnedFirst_IgnoresPinsWithoutFiles()
        {
            var files = new[] { "a.blend", "b.nk" };
            var result = UiHelper.PinnedFirst(files, new[] { "gone.nk", "b.nk" });
            Assert.Equal(new[] { "b.nk", "a.blend" }, result);
        }
    }
}

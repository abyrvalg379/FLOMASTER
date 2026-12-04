using System.Collections.Generic;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    public class Stage4PolishTests
    {
        [Fact]
        public void PushSearchHistory_DedupsCaseInsensitive_CapsAt10()
        {
            var history = new List<string>();
            for (var i = 0; i < 12; i++) UiHelper.PushSearchHistory(history, $"query{i}");
            Assert.Equal(10, history.Count);
            Assert.Equal("query11", history[0]); // свежий сверху

            UiHelper.PushSearchHistory(history, "QUERY5"); // дедуп без учёта регистра, всплытие
            Assert.Equal("QUERY5", history[0]);
            Assert.Equal(10, history.Count);
            Assert.DoesNotContain("query5", history);
        }

        [Fact]
        public void PushSearchHistory_EmptyOrWhitespaceIgnored()
        {
            var history = new List<string> { "keep" };
            UiHelper.PushSearchHistory(history, "   ");
            UiHelper.PushSearchHistory(history, "");
            Assert.Single(history);
            Assert.Equal("keep", history[0]);
        }

        [Fact]
        public void RunningGroupLabel_FormatsCount()
        {
            Assert.Equal("NukeX 17.1v2 ×7", UiHelper.RunningGroupLabel("NukeX 17.1v2", 7));
        }
    }
}

using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    /// <summary>PowerBoost: таблица переходов схемы питания (чистая логика сервиса).</summary>
    public class PowerBoostTests
    {
        [Theory]
        // включено + DCC запущены + не бустили → boost
        [InlineData(true, true, false, "boost")]
        // включено + DCC запущены + уже бустили → ничего
        [InlineData(true, true, true, "none")]
        // включено + DCC закрыты + бустили → восстановить
        [InlineData(true, false, true, "restore")]
        // включено + DCC закрыты + не бустили → ничего
        [InlineData(true, false, false, "none")]
        // выключено + бустили → восстановить (галка = откат)
        [InlineData(false, true, true, "restore")]
        [InlineData(false, false, true, "restore")]
        // выключено + не бустили → ничего
        [InlineData(false, true, false, "none")]
        [InlineData(false, false, false, "none")]
        public void NextAction_Table(bool enabled, bool anyDcc, bool boosted, string expected)
        {
            Assert.Equal(expected, PowerBoostService.NextAction(enabled, anyDcc, boosted));
        }
    }
}

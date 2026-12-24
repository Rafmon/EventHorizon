using EventHorizon.src.Events;
using Xunit;

namespace EventHorizon.Tests
{
    public class RandomTimeOffsetGeneratorTests
    {
        private static readonly double HighestDraw = Math.BitDecrement(1.0);

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 0)]
        [InlineData(0, 30)]
        [InlineData(2, 15)]
        [InlineData(23, 59)]
        public void DrawCoversZeroToOffsetInclusive(int hours, int minutes)
        {
            var offset = new TimeOnly(hours, minutes);

            Assert.Equal(0, RandomTimeOffsetGenerator.GetOffsetMinutes(offset, 0));
            Assert.Equal(hours * 60 + minutes, RandomTimeOffsetGenerator.GetOffsetMinutes(offset, HighestDraw));
        }

        [Fact]
        public void TimeOnlyMovesLaterAndVaries()
        {
            var start = new TimeOnly(18, 0);
            var times = Enumerable.Range(0, 2000)
                .Select(_ => RandomTimeOffsetGenerator.GetTimeOffset(start, new TimeOnly(1, 0)))
                .ToList();

            Assert.All(times, t => Assert.InRange(t, start, new TimeOnly(19, 0)));
            Assert.True(times.Distinct().Count() > 30);
        }
    }
}

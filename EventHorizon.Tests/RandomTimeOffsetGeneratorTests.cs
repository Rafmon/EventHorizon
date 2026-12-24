using EventHorizon.src.Events;
using Xunit;

namespace EventHorizon.Tests
{
    public class RandomTimeOffsetGeneratorTests
    {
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
            Assert.Equal(hours * 60 + minutes, RandomTimeOffsetGenerator.GetOffsetMinutes(offset, Math.BitDecrement(1.0)));
        }
    }
}

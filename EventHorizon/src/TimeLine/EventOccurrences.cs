using EventHorizon.src.Events;

namespace EventHorizon.src.TimeLine
{
    /// <summary>
    /// The random draws of one event for the current timeline cycle and the ones before it that can still
    /// reach into it. An event that started before midnight keeps its draw until it has ended.
    /// Only the draws are kept, not the resulting times, so an edited event applies at once without a new draw.
    /// </summary>
    public class EventOccurrences
    {
        private const int MinutesPerDay = 24 * 60;

        private readonly Random _random;
        // index = age in days. With the maximum offsets an event can end almost three days after its start day began
        private readonly (double Start, double End)[] _draws = new (double, double)[3];

        public EventOccurrences(Random random)
        {
            _random = random;
            for (var i = 0; i < _draws.Length; i++)
            {
                _draws[i] = Draw();
            }
        }

        /// <summary>
        /// Moves on to the next day.
        /// </summary>
        public void NextCycle()
        {
            Array.Copy(_draws, 0, _draws, 1, _draws.Length - 1);
            _draws[0] = Draw();
        }

        /// <summary>
        /// The periods in which the event is active, as timeline positions of the current cycle. The end is exclusive.
        /// Periods may start before or end after the cycle, empty ones are left out.
        /// </summary>
        public IEnumerable<(int Start, int End)> GetPeriods(Event e, int duration)
        {
            for (var day = 0; day < _draws.Length; day++)
            {
                var start = ToMinutes(e.EventStart);
                var end = ToMinutes(e.EventEnd);
                // decided on the configured times: a random start behind the end must not turn into an overnight event
                if (end < start) end += MinutesPerDay;

                if (e.IsEventStartRandom) start += RandomTimeOffsetGenerator.GetOffsetMinutes(e.EventStartOffset, _draws[day].Start);
                if (e.IsEventEndRandom) end += RandomTimeOffsetGenerator.GetOffsetMinutes(e.EventEndOffset, _draws[day].End);

                var startPosition = ToPosition(start - day * MinutesPerDay, duration);
                var endPosition = ToPosition(end - day * MinutesPerDay, duration);
                if (startPosition < endPosition) yield return (startPosition, endPosition);
            }
        }

        private (double, double) Draw() => (_random.NextDouble(), _random.NextDouble());

        private static int ToMinutes(TimeOnly time) => time.Hour * 60 + time.Minute;

        private static int ToPosition(int minutes, int duration) =>
            (int)Math.Floor((double)((long)minutes * duration) / MinutesPerDay);
    }
}

namespace EventHorizon.src.Events
{
    public class RandomTimeOffsetGenerator
    {
        /// <summary>
        /// Moves the time later by a random number of minutes, from 0 up to and including the offset.
        /// </summary>
        public static TimeOnly GetTimeOffset(TimeOnly start, TimeOnly offset)
        {
            return start.AddMinutes(GetOffsetMinutes(offset, Random.Shared.NextDouble()));
        }

        /// <summary>
        /// Maps a random draw in [0, 1) to whole minutes, evenly from 0 up to and including the offset.
        /// </summary>
        public static int GetOffsetMinutes(TimeOnly offset, double draw)
        {
            var maxMinutes = offset.Hour * 60 + offset.Minute;
            return (int)(draw * (maxMinutes + 1));
        }
    }
}

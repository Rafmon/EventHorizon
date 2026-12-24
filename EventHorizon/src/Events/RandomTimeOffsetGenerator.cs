namespace EventHorizon.src.Events
{
    public class RandomTimeOffsetGenerator
    {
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

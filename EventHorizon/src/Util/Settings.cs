using System.ComponentModel.DataAnnotations;

namespace EventHorizon.src.Util
{
    public class Settings
    {
        public const int MinTimelineDuration = 1;
        public const int MaxTimelineDuration = 24 * 60 * 60; // a day in real time
        public const int DefaultTimelineDuration = 180;

        [Key]
        public int Id { get; set; } = 1;
        public bool SimulateI2CDevices { get; set; } = false;
        public bool InvertMemoryOutputs { get; set; } = false;
        // the error message is a translation key
        [Range(MinTimelineDuration, MaxTimelineDuration, ErrorMessage = "TimelineDurationRangeMessage")]
        public int TimelineDuration { get; set; } = DefaultTimelineDuration;

        public static bool IsValidTimelineDuration(int duration) =>
            duration is >= MinTimelineDuration and <= MaxTimelineDuration;
    }
}

using System.ComponentModel.DataAnnotations;

namespace EventHorizon.src.Events
{
    public class Event
    {
        [Required(ErrorMessage = "Please enter a name.")]
        public string Name { get; set; } = "Event";

        [Required(ErrorMessage = "Please enter a start time.")]
        public TimeOnly EventStart { get; set; }

        [Required(ErrorMessage = "Please enter an end time.")]
        public TimeOnly EventEnd { get; set; }

        public bool IsEventStartRandom { get; set; } = false;
        public bool IsEventEndRandom { get; set; } = false;
        public TimeOnly EventStartOffset { get; set; }
        public TimeOnly EventEndOffset { get; set; }
        
        [Required]
        public int Address { get; set; }
        
        [Key]
        public Guid ID { get; set; }

        public Event()
        {
            ID = Guid.NewGuid();
        }

        public Event Clone() => (Event)MemberwiseClone();

        public override string ToString() => Address.ToString();
    }
}

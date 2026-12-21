using EventHorizon.src.Events;
using EventHorizon.src.TimeLine;
using EventHorizon.src.Util;

public class TimeLineController
{
    private readonly EventManager _eventManager;
    private readonly MemoryController _memoryController;
    private readonly SettingsManager _settingsManager;
    // guards the timeline state, which the background loop and the UI sessions access concurrently
    private readonly object _sync = new();
    public Queue<TimeLineEvent> TimeLineEvents { get; set; }
    List<TimeLineEvent> UpcomingTimeLineEvents { get; set; }
    public int Duration { get; set; }
    public int currentTime = 0;
    public TimeLinePlayState CurrentPlayState { get; private set; } = TimeLinePlayState.Play;

    public TimeLineController(EventManager eventManager, MemoryController memoryController, SettingsManager settingsManager)
    {
        _eventManager = eventManager;
        _settingsManager = settingsManager;
        _memoryController = memoryController;
        Console.WriteLine("init TimeLineController");

        Duration = _settingsManager.TimelineDuration;
        CurrentPlayState = TimeLinePlayState.Play;

        TimeLineEvents = new Queue<TimeLineEvent>();
        UpcomingTimeLineEvents = new List<TimeLineEvent>();
        GenerateTimeLine();
        Reset();
        Console.WriteLine(" Done init TimeLineController");
        Console.WriteLine("upcoming events amount: " + TimeLineEvents.Count);
        currentTime = Duration / 2;

    }
    public async Task RunTimeLineAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                lock (_sync)
                {
                    Tick();
                }
            }
            catch (Exception ex)
            {
                // keep running, a single failing tick must not stop the timeline for good
                Console.WriteLine($"Error in RunTimeLineAsync: {ex}");
            }

            try
            {
                await Task.Delay(1000, cancellationToken);
            }
            catch (TaskCanceledException)
            {
                return;
            }
        }
    }

    private void Tick()
    {
        currentTime += (int)CurrentPlayState;

        if (currentTime <= Duration)
        {
            while (TimeLineEvents.TryPeek(out var timeLineEvent) && timeLineEvent.ExecutionTime <= currentTime)
            {
                // dequeue first, so an event whose update fails is not retried every tick
                TimeLineEvents.Dequeue();
                timeLineEvent.Address.Update(timeLineEvent.IsActive);
            }
        }
        else
        {
            Console.WriteLine("Resetting Timeline");
            Reset();
        }
    }

    /// <summary>
    /// The next event to be executed, or null if there is none left in this cycle.
    /// </summary>
    public TimeLineEvent? NextEvent
    {
        get
        {
            lock (_sync)
            {
                return TimeLineEvents.TryPeek(out var next) ? next : null;
            }
        }
    }

    public void GenerateTimeLine()
    {
        var events = _eventManager.Events;
        if (events == null || events.Count == 0)
        {
            Console.WriteLine("no events found skipping event generation");
            return;
        }

        foreach (Event e in events)
        {
            GenerateTimeLineEventsForEvent(UpcomingTimeLineEvents, e);
        }

        UpcomingTimeLineEvents.Sort();
        foreach (TimeLineEvent e in UpcomingTimeLineEvents)
        {
            Console.WriteLine(e.ExecutionTime + " " + e.IsActive + " " + e.ExecutionTime);
        }
    }

    private void GenerateTimeLineEventsForEvent(List<TimeLineEvent> list, Event e)
    {
        if (!_memoryController.TryGetMemoryAddress(e.Address, out var address))
        {
            Console.WriteLine($"Skipping event '{e.Name}': memory address {e.Address} does not exist");
            return;
        }

        list.Add(new TimeLineEvent(true, e.GetEventStartPercent() * (float)Duration, address, e.Name));
        list.Add(new TimeLineEvent(false, e.GetEventEndPercent() * (float)Duration, address, e.Name));
    }

    private void Reset()
    {
        TimeLineEvents = new Queue<TimeLineEvent>(UpcomingTimeLineEvents);
        UpcomingTimeLineEvents = new List<TimeLineEvent>();
        GenerateTimeLine();
        currentTime = 0;
    }

    public void CompleteReset()
    {
        lock (_sync)
        {
            Duration = _settingsManager.TimelineDuration;
            // replace the precalculated next cycle as well, it was generated with the old settings
            UpcomingTimeLineEvents = new List<TimeLineEvent>();
            GenerateTimeLine();
            Reset();
        }
    }

    public void SetPlayState(TimeLinePlayState playState)
    {
        CurrentPlayState = playState;
    }

    public void SkipToNextEvent()
    {
        lock (_sync)
        {
            if (TimeLineEvents.TryPeek(out var nextEvent))
            {
                currentTime = nextEvent.ExecutionTime;
            }
        }
    }

}

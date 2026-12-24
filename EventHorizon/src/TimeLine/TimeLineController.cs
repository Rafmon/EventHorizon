using EventHorizon.src.Events;
using EventHorizon.src.TimeLine;
using EventHorizon.src.Util;

/// <summary>
/// Runs the clock of the model day and switches the memory addresses to the state the events ask for.
/// </summary>
public class TimeLineController
{
    private readonly EventManager _eventManager;
    private readonly MemoryController _memoryController;
    private readonly SettingsManager _settingsManager;
    private readonly Random _random;
    // guards the timeline state, which the background loop and the UI sessions access concurrently.
    // Lock order: _sync first, then the lock inside EventManager.
    private readonly object _sync = new();
    private readonly Dictionary<Guid, EventOccurrences> _occurrences = new();
    // the last state asked for per address that is used by an event, null until the first update
    private Dictionary<int, bool>? _desiredStates;
    public int Duration { get; private set; }
    public int currentTime = 0;
    public TimeLinePlayState CurrentPlayState { get; private set; } = TimeLinePlayState.Play;

    public TimeLineController(EventManager eventManager, MemoryController memoryController, SettingsManager settingsManager, Random? random = null)
    {
        _eventManager = eventManager;
        _settingsManager = settingsManager;
        _memoryController = memoryController;
        _random = random ?? Random.Shared;

        Duration = ReadDuration();
        currentTime = Duration / 2;
        _eventManager.EventsChanged += OnEventsChanged;
    }

    public async Task RunTimeLineAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                Tick();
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

    /// <summary>
    /// Advances the clock by one second at the current play speed and updates the addresses.
    /// </summary>
    public void Tick()
    {
        lock (_sync)
        {
            currentTime += (int)CurrentPlayState;
            if (currentTime > Duration)
            {
                Console.WriteLine("Starting next timeline cycle");
                StartNextCycle();
            }
            UpdateAddresses();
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
                return GetTimeLineEvents()
                    .Where(e => e.ExecutionTime > currentTime && e.ExecutionTime <= Duration)
                    .Min();
            }
        }
    }

    /// <summary>
    /// Restarts the timeline at the beginning of a cycle with the current settings.
    /// </summary>
    public void CompleteReset()
    {
        lock (_sync)
        {
            Duration = ReadDuration();
            currentTime = 0;
            _occurrences.Clear();
            UpdateAddresses();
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
            var nextEvent = NextEvent;
            if (nextEvent == null) return;

            currentTime = nextEvent.ExecutionTime;
            UpdateAddresses();
        }
    }

    private void OnEventsChanged()
    {
        lock (_sync)
        {
            UpdateAddresses();
        }
    }

    private int ReadDuration()
    {
        var duration = _settingsManager.TimelineDuration;
        if (duration > 0) return duration;

        var defaultDuration = new Settings().TimelineDuration;
        Console.WriteLine($"Invalid timeline duration {duration}, using {defaultDuration} seconds");
        return defaultDuration;
    }

    private void StartNextCycle()
    {
        currentTime = 0;

        var existingIds = _eventManager.Events.Select(e => e.ID).ToHashSet();
        foreach (var (id, occurrences) in _occurrences)
        {
            if (existingIds.Contains(id))
                occurrences.NextCycle();
            else
                _occurrences.Remove(id);
        }
    }

    /// <summary>
    /// Switches every address whose desired state has changed. The others are not written,
    /// so an address switched by hand keeps its state until the next scheduled change.
    /// </summary>
    private void UpdateAddresses()
    {
        var desiredStates = new Dictionary<int, bool>();
        foreach (var e in _eventManager.Events)
        {
            var isActive = GetPeriods(e).Any(p => p.Start <= currentTime && currentTime < p.End);
            desiredStates[e.Address] = isActive || desiredStates.GetValueOrDefault(e.Address);
        }

        var previousStates = _desiredStates;
        // stored before writing, so an address whose update fails is not retried every tick
        _desiredStates = desiredStates;

        foreach (var (address, isActive) in desiredStates)
        {
            // after the program start the outputs may be in any state, so write all of them once
            if (previousStates == null || previousStates.GetValueOrDefault(address) != isActive)
                SwitchAddress(address, isActive);
        }

        if (previousStates == null) return;
        foreach (var (address, wasActive) in previousStates)
        {
            // no event uses this address any more
            if (wasActive && !desiredStates.ContainsKey(address))
                SwitchAddress(address, false);
        }
    }

    private void SwitchAddress(int address, bool isActive)
    {
        if (!_memoryController.TryGetMemoryAddress(address, out var memoryAddress))
        {
            Console.WriteLine($"Memory address {address} does not exist, its events are skipped");
            return;
        }

        try
        {
            memoryAddress.Update(isActive);
        }
        catch (Exception ex)
        {
            // one failing device must not keep the other addresses from being switched
            Console.WriteLine($"Error switching memory address {address}: {ex.Message}");
        }
    }

    private IEnumerable<TimeLineEvent> GetTimeLineEvents()
    {
        foreach (var e in _eventManager.Events)
        {
            if (!_memoryController.TryGetMemoryAddress(e.Address, out var address)) continue;

            foreach (var (start, end) in GetPeriods(e))
            {
                yield return new TimeLineEvent(true, start, address, e.Name);
                yield return new TimeLineEvent(false, end, address, e.Name);
            }
        }
    }

    private IEnumerable<(int Start, int End)> GetPeriods(Event e)
    {
        if (!_occurrences.TryGetValue(e.ID, out var occurrences))
        {
            occurrences = new EventOccurrences(_random);
            _occurrences.Add(e.ID, occurrences);
        }
        return occurrences.GetPeriods(e, Duration);
    }
}

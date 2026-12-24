using EventHorizon.src.Events;
using EventHorizon.src.Memory;
using EventHorizon.src.Util;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

// every TestApp changes the working directory of the process
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace EventHorizon.Tests
{
    /// <summary>
    /// The services of the app with simulated devices and an own temporary database.
    /// The working directory is a temporary one as well, because backups are written relative to it.
    /// The timeline is not running, tests move the clock with <see cref="TickTo"/> or Tick.
    /// </summary>
    public sealed class TestApp : IDisposable
    {
        /// <summary>One timeline second is one minute of the model day.</summary>
        public const int MinuteDuration = 24 * 60;

        private readonly string _directory = Directory.CreateTempSubdirectory("EventHorizonTests").FullName;
        private readonly string _previousDirectory = Directory.GetCurrentDirectory();
        private readonly ServiceProvider _services;

        public EventManager Events { get; }
        public MemoryController Memory { get; }
        public TimeLineController TimeLine { get; }

        public TestApp(IEnumerable<Event> events, int duration = MinuteDuration, Random? random = null)
        {
            Directory.SetCurrentDirectory(_directory);
            var services = new ServiceCollection();
            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite($"Data Source={Path.Combine(_directory, "app.db")};Pooling=False"));
            services.AddSingleton<MemoryController>();
            services.AddSingleton<SettingsManager>();
            services.AddSingleton<EventManager>();
            services.AddSingleton<TimeLineController>();
            if (random != null) services.AddSingleton(random);
            _services = services.BuildServiceProvider();

            UseDatabase(db =>
            {
                db.Database.Migrate();
                db.Events.AddRange(events);
                db.Settings.Add(new Settings { SimulateI2CDevices = true, TimelineDuration = duration });
                db.SaveChanges();
            });

            Memory = _services.GetRequiredService<MemoryController>();
            Events = _services.GetRequiredService<EventManager>();
            TimeLine = _services.GetRequiredService<TimeLineController>();
        }

        public void UseDatabase(Action<AppDbContext> action)
        {
            using var scope = _services.CreateScope();
            action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        }

        public List<Guid> StoredEventIds()
        {
            var ids = new List<Guid>();
            UseDatabase(db => ids = db.Events.Select(e => e.ID).ToList());
            return ids;
        }

        /// <summary>Stores a new duration and restarts the timeline, as saving the settings does.</summary>
        public void ChangeDuration(int duration)
        {
            UseDatabase(db => db.Settings.Where(s => s.Id == 1)
                .ExecuteUpdate(s => s.SetProperty(x => x.TimelineDuration, duration)));
            _services.GetRequiredService<SettingsManager>().LoadSettings();
            TimeLine.CompleteReset();
        }

        // MemoryDeviceDummy has one state for all pins, the address knows its own
        public bool IsOn(int address) => Memory.GetMemoryAddresses()[address].IsActive;

        /// <summary>Switches an address like the memory page does.</summary>
        public void SwitchByHand(int address, bool isActive) => Memory.GetMemoryAddresses()[address].Update(isActive);

        /// <summary>Runs single ticks up to the given time, through midnight if necessary.</summary>
        public void TickTo(int hour, int minute = 0)
        {
            var target = (hour * 60 + minute) * TimeLine.Duration / MinuteDuration;
            do TimeLine.Tick(); while (TimeLine.currentTime != target);
        }

        /// <summary>Records everything written from now on.</summary>
        public List<(int Address, bool IsActive)> RecordWrites(int? failingAddress = null)
        {
            var device = new RecordingDevice(failingAddress);
            foreach (var address in Memory.GetMemoryAddresses().Values) address.Device = device;
            return device.Writes;
        }

        public void Dispose()
        {
            _services.Dispose();
            Directory.SetCurrentDirectory(_previousDirectory);
            Directory.Delete(_directory, true);
        }

        private class RecordingDevice(int? failingAddress) : IMemoryDevice
        {
            public List<(int, bool)> Writes { get; } = new();

            public void UpdatePin(int ID, bool IsActive)
            {
                if (ID == failingAddress) throw new IOException("I2C error");
                Writes.Add((ID, IsActive));
            }

            public bool GetIsActive(int ID) => false;
        }
    }
}

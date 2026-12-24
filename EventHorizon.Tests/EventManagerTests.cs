using System.Text.Json;
using EventHorizon.src.Events;
using Xunit;

namespace EventHorizon.Tests
{
    public class EventManagerTests
    {
        private static Event NewEvent(string name) => new()
        {
            Name = name,
            EventStart = new TimeOnly(17, 0),
            EventEnd = new TimeOnly(20, 0),
            Address = 5
        };

        [Fact]
        public void EveryChangeIsAnnouncedOutsideTheLock()
        {
            var existing = NewEvent("existing");
            using var app = new TestApp([existing]);
            var seen = new List<string>();
            app.Events.EventsChanged += () =>
            {
                // another thread can only read the events if the change is no longer holding the lock
                var read = Task.Run(() => app.Events.Events);
                Assert.True(read.Wait(TimeSpan.FromSeconds(10)));
                seen.Add(string.Join(",", read.Result.Select(e => e.Name)));
            };

            app.Events.AddEvent(NewEvent("added"));
            var renamed = existing.Clone();
            renamed.Name = "renamed";
            app.Events.UpdateEvent(renamed);
            app.Events.RemoveEvent(renamed);
            Assert.True(app.Events.ImportEventsFromJson(JsonSerializer.Serialize(new[] { NewEvent("imported") })));

            Assert.Equal(["existing,added", "renamed,added", "added", "imported"], seen);
        }

        [Fact]
        public void ImportReplacesAllEvents()
        {
            using var app = new TestApp([NewEvent("old")]);
            var imported = new[] { NewEvent("a"), NewEvent("b") };

            Assert.True(app.Events.ImportEventsFromJson(JsonSerializer.Serialize(imported)));

            Assert.Equal(imported.Select(e => e.ID), app.Events.Events.Select(e => e.ID));
            Assert.Equal(imported.Select(e => e.ID).Order(), app.StoredEventIds().Order());
        }

        [Fact]
        public void ImportWithDuplicateIdsIsRejectedAndChangesNothing()
        {
            var existing = NewEvent("existing");
            using var app = new TestApp([existing]);
            var changes = 0;
            app.Events.EventsChanged += () => changes++;
            var duplicate = NewEvent("duplicate");

            Assert.False(app.Events.ImportEventsFromJson(JsonSerializer.Serialize(new[] { duplicate, duplicate })));

            Assert.Equal([existing.ID], app.Events.Events.Select(e => e.ID));
            Assert.Equal([existing.ID], app.StoredEventIds());
            Assert.Equal(0, changes);
        }
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;
using EventHorizon.src.Events;
using Xunit;

namespace EventHorizon.Tests
{
    public class EventImportTests
    {
        private static Event NewEvent(string name, int address = 5) => new()
        {
            Name = name,
            EventStart = new TimeOnly(17, 0),
            EventEnd = new TimeOnly(20, 0),
            Address = address
        };

        /// <summary>A valid import file with one event, changed by the test.</summary>
        private static string FileWith(Action<JsonObject> change)
        {
            var file = JsonSerializer.SerializeToNode(new[] { NewEvent("imported") })!.AsArray();
            change(file[0]!.AsObject());
            return file.ToJsonString();
        }

        private static void AssertRejected(string json, string expectedMessageKey)
        {
            Assert.False(EventImport.TryParse(json, out var events, out var error));
            Assert.Empty(events);
            Assert.Equal(expectedMessageKey, error!.MessageKey);

            var existing = NewEvent("existing");
            using var app = new TestApp([existing]);
            Assert.False(app.Events.ImportEventsFromJson(json));
            Assert.Equal([existing.ID], app.Events.Events.Select(e => e.ID));
            Assert.Equal([existing.ID], app.StoredEventIds());
            Assert.False(Directory.Exists(EventBackup.BackupDirectory));
        }

        [Theory]
        [InlineData("", "ImportInvalidFileMessage")]
        [InlineData("[{", "ImportInvalidFileMessage")]
        [InlineData("{}", "ImportInvalidFileMessage")]
        [InlineData("[]", "ImportNoEventsMessage")]
        [InlineData("[null]", "ImportInvalidEventMessage")]
        [InlineData("[{}]", "ImportMissingFieldMessage")]
        public void FilesWithoutCompleteEventsAreRejected(string json, string expectedMessageKey) =>
            AssertRejected(json, expectedMessageKey);

        [Theory]
        [InlineData("Name")]
        [InlineData("EventStart")]
        [InlineData("EventEnd")]
        [InlineData("Address")]
        public void MissingFieldIsRejected(string field) =>
            AssertRejected(FileWith(e => e.Remove(field)), "ImportMissingFieldMessage");

        [Theory]
        [InlineData("")]
        [InlineData("  ")]
        [InlineData(null)]
        public void EmptyNameIsRejected(string? name) =>
            AssertRejected(FileWith(e => e["Name"] = name), "ImportMissingFieldMessage");

        [Fact]
        public void InvalidTimeIsRejected() =>
            AssertRejected(FileWith(e => e["EventStart"] = "25:00:00"), "ImportInvalidEventMessage");

        [Theory]
        [InlineData(-1)]
        [InlineData(128)]
        [InlineData(9999)]
        public void UnknownAddressIsRejected(int address) =>
            AssertRejected(FileWith(e => e["Address"] = address), "ImportInvalidAddressMessage");

        [Theory]
        [InlineData(0)]
        [InlineData(127)]
        public void FirstAndLastAddressAreAccepted(int address)
        {
            Assert.True(EventImport.TryParse(FileWith(e => e["Address"] = address), out var events, out _));
            Assert.Equal(address, Assert.Single(events).Address);
        }

        [Fact]
        public void OneInvalidEventRejectsTheWholeFile()
        {
            var file = JsonSerializer.Serialize(new[] { NewEvent("valid"), NewEvent("invalid", 128) });

            AssertRejected(file, "ImportInvalidAddressMessage");
        }

        [Fact]
        public void ExportCanBeImportedAgainUnchanged()
        {
            var random = NewEvent("Türmchen \"Süd\"", 127);
            random.IsEventStartRandom = random.IsEventEndRandom = true;
            random.EventStartOffset = new TimeOnly(0, 45);
            random.EventEndOffset = new TimeOnly(1, 30);
            using var app = new TestApp([NewEvent("first", 0), random]);
            var export = app.Events.ExportEventsToJson();
            app.Events.RemoveEvent(random);

            Assert.True(app.Events.ImportEventsFromJson(export));

            Assert.Equal(export, app.Events.ExportEventsToJson());
        }

        [Fact]
        public void BackupContainsTheReplacedEvents()
        {
            using var app = new TestApp([NewEvent("old")]);
            var export = app.Events.ExportEventsToJson();

            Assert.True(app.Events.ImportEventsFromJson(FileWith(_ => { })));

            Assert.Equal(export, File.ReadAllText(Assert.Single(Directory.GetFiles(EventBackup.BackupDirectory))));
        }

        [Fact]
        public void FailedBackupKeepsTheEvents()
        {
            var existing = NewEvent("existing");
            using var app = new TestApp([existing]);
            Directory.CreateDirectory(Path.GetDirectoryName(EventBackup.BackupDirectory)!);
            File.WriteAllText(EventBackup.BackupDirectory, "a file where the directory should be");

            Assert.Throws<EventBackupException>(() => app.Events.ImportEventsFromJson(FileWith(_ => { })));

            Assert.Equal([existing.ID], app.Events.Events.Select(e => e.ID));
            Assert.Equal([existing.ID], app.StoredEventIds());
        }

        [Fact]
        public void OnlyTheNewestBackupsAreKept()
        {
            using var app = new TestApp([NewEvent("0")]);
            Directory.CreateDirectory(EventBackup.BackupDirectory);
            var foreignFile = Path.Combine(EventBackup.BackupDirectory, "events-my-own.json");
            File.WriteAllText(foreignFile, "[]");
            var imports = EventBackup.MaxBackups + 2;

            for (var i = 1; i <= imports; i++)
            {
                Assert.True(app.Events.ImportEventsFromJson(FileWith(e => e["Name"] = i.ToString())));
                Thread.Sleep(2); // the file names have a resolution of one millisecond
            }

            Assert.True(File.Exists(foreignFile));
            var backedUpNames = Directory.GetFiles(EventBackup.BackupDirectory)
                .Where(path => path != foreignFile)
                .Order(StringComparer.Ordinal)
                .Select(path => JsonSerializer.Deserialize<List<Event>>(File.ReadAllText(path))!.Single().Name);
            // the last import is live, not backed up
            Assert.Equal(Enumerable.Range(imports - EventBackup.MaxBackups, EventBackup.MaxBackups).Select(i => i.ToString()), backedUpNames);
        }
    }
}

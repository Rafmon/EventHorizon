using System.Collections;
using System.Data.Common;
using System.Text.Json;
using EventHorizon.src.Util;
using Microsoft.EntityFrameworkCore;
using static System.Formats.Asn1.AsnWriter;

namespace EventHorizon.src.Events
{
    public class EventManager
    {
        private static readonly JsonSerializerOptions ExportOptions = new() { WriteIndented = true };

        // shared between all UI sessions and the timeline thread, guarded by _lock
        private readonly List<Event> _events;
        private readonly object _lock = new();
        private readonly IServiceScopeFactory _scopeFactory;

        /// <summary>
        /// A snapshot of the current events, safe to iterate.
        /// </summary>
        public List<Event> Events
        {
            get { lock (_lock) { return new List<Event>(_events); } }
        }

        /// <summary>
        /// Raised after events were added, changed, removed or imported, on the thread that made the change.
        /// Never raised while the internal lock is held, so handlers may read <see cref="Events"/>.
        /// </summary>
        public event Action? EventsChanged;

        public EventManager(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
            using (var scope = _scopeFactory.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                _events = dbContext.Events.ToList();

                if (_events.Count <= 0)
                {
                    CreateSomeEvents();
                    dbContext.Events.AddRange(_events);
                    dbContext.SaveChanges();
                }
            }
        }

        public Event? GetEvent(Guid id)
        {
            lock (_lock) { return _events.FirstOrDefault(e => e.ID == id); }
        }

        public void RemoveEvent(Event e)
        {
            if (e == null) return;

            lock (_lock) { _events.RemoveAll(x => x.ID == e.ID); }
            EventsChanged?.Invoke();
            using (var scope = _scopeFactory.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Events.Where(x => x.ID == e.ID).ExecuteDelete();
            }
        }

        public void AddEvent(Event e)
        {
            if (e == null) return;

            lock (_lock) { _events.Add(e); }
            EventsChanged?.Invoke();
            using (var scope = _scopeFactory.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Events.Add(e);
                dbContext.SaveChanges();
            }
        }

        /// <summary>
        /// Replaces the event with the same ID by the given one.
        /// </summary>
        public void UpdateEvent(Event e)
        {
            if (e == null) return;

            lock (_lock)
            {
                var index = _events.FindIndex(x => x.ID == e.ID);
                if (index >= 0)
                    _events[index] = e;
                else
                    _events.Add(e);
            }
            EventsChanged?.Invoke();
            using (var scope = _scopeFactory.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var stored = dbContext.Events.Find(e.ID);
                if (stored == null)
                    dbContext.Events.Add(e);
                else
                    dbContext.Entry(stored).CurrentValues.SetValues(e);
                dbContext.SaveChanges();
            }
        }

        /// <summary>
        /// Moves an event to a new position in the list (display order only, not persisted).
        /// </summary>
        public void MoveEvent(Event e, int newIndex)
        {
            lock (_lock)
            {
                var oldIndex = _events.FindIndex(x => x.ID == e.ID);
                if (oldIndex < 0 || newIndex < 0 || newIndex >= _events.Count) return;

                var moved = _events[oldIndex];
                _events.RemoveAt(oldIndex);
                _events.Insert(newIndex, moved);
            }
        }

        public string ExportEventsToJson()
        {
            return JsonSerializer.Serialize(Events, ExportOptions);
        }

        /// <summary>
        /// Replaces all events with the ones from the given json, after saving a backup of the current ones.
        /// </summary>
        /// <returns>false if the content contains no valid events.</returns>
        /// <exception cref="EventBackupException">The backup failed, nothing was replaced.</exception>
        public bool ImportEventsFromJson(string uploadedFileContent)
        {
            if (!EventImport.TryParse(uploadedFileContent, out var newEvents, out var error))
            {
                Console.WriteLine($"Error importing events: {error?.MessageKey} {string.Join(", ", error?.Args ?? [])}");
                return false;
            }

            var backup = EventBackup.Create(ExportEventsToJson());

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                using var transaction = dbContext.Database.BeginTransaction();
                dbContext.Events.ExecuteDelete();
                dbContext.Events.AddRange(newEvents);
                dbContext.SaveChanges();
                transaction.Commit();
            }
            catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
            {
                // the transaction is rolled back on dispose, the stored and loaded events stay unchanged
                Console.WriteLine($"Error importing events: {ex.Message}");
                return false;
            }
            EventBackup.DeleteOldBackups(backup);

            lock (_lock)
            {
                _events.Clear();
                _events.AddRange(newEvents);
            }
            EventsChanged?.Invoke();
            Console.WriteLine("Events imported and saved successfully.");
            return true;
        }

        /// <summary>
        /// Replaces all events with the ones from a backup, after saving a backup of the current ones.
        /// </summary>
        /// <returns>false if the backup does not exist or contains no valid events.</returns>
        /// <exception cref="EventBackupException">The current events could not be saved, nothing was replaced.</exception>
        public bool RestoreBackup(string fileName)
        {
            var path = EventBackup.Find(fileName);
            if (path == null) return false;

            if (!EventImport.TryParse(File.ReadAllText(path), out var restoredEvents, out var error))
            {
                Console.WriteLine($"Error restoring {fileName}: {error?.MessageKey} {string.Join(", ", error?.Args ?? [])}");
                return false;
            }

            var backup = EventBackup.Create(ExportEventsToJson());

            using (var scope = _scopeFactory.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Events.ExecuteDelete();
                dbContext.Events.AddRange(restoredEvents);
                dbContext.SaveChanges();
            }
            EventBackup.DeleteOldBackups(backup);

            lock (_lock)
            {
                _events.Clear();
                _events.AddRange(restoredEvents);
            }
            Console.WriteLine($"Restored {restoredEvents.Count} events from {fileName}.");
            return true;
        }

        private void CreateSomeEvents()
        {
            Event e112 = new Event();
            e112.EventStart = new TimeOnly(10, 30);
            e112.EventEnd = new TimeOnly(17, 30);
            e112.Address = 112;
            e112.Name = "Eisdiele";
            _events.Add(e112);

            Event e113 = new Event();
            e113.EventStart = new TimeOnly(10, 00);
            e113.EventEnd = new TimeOnly(18, 00);
            e113.Address = 113;
            e113.Name = "Geschäft";
            _events.Add(e113);

            Event e114 = new Event();
            e114.EventStart = new TimeOnly(14, 30);
            e114.EventEnd = new TimeOnly(00, 30);
            e114.Address = 114;
            e114.Name = "Türmchen auf der Mauer";
            _events.Add(e114);

            Event e115 = new Event();
            e115.EventStart = new TimeOnly(18, 12);
            e115.EventEnd = new TimeOnly(22, 57);
            e115.Address = 115;
            e115.IsEventStartRandom = true;
            e115.IsEventEndRandom = true;
            e115.Name = "normales haus";
            _events.Add(e115);

            Event e116 = new Event();
            e116.EventStart = new TimeOnly(11, 30);
            e116.EventEnd = new TimeOnly(19, 30);
            e116.Address = 114;
            e116.Name = "laden";
            _events.Add(e116);

            Event e117 = new Event();
            e117.EventStart = new TimeOnly(17, 00);
            e117.EventEnd = new TimeOnly(23, 30);
            e117.Address = 117;
            e117.Name = "Wirtschaft";
            _events.Add(e117);

            Event e118 = new Event();
            e118.EventStart = new TimeOnly(17, 30);
            e118.EventEnd = new TimeOnly(6, 30);
            e118.Address = 118;
            e118.Name = "Lichter neue stadt";
            _events.Add(e118);

            Event e119 = new Event();
            e119.EventStart = new TimeOnly(16, 30);
            e119.EventEnd = new TimeOnly(7, 30);
            e119.Address = 119;
            e119.Name = "Lichter altstadt";
            _events.Add(e119);

            Event e120 = new Event();
            e120.EventStart = new TimeOnly(11, 30);
            e120.EventEnd = new TimeOnly(19, 30);
            e120.Address = 120;
            e120.Name = "Gaststätte";
            _events.Add(e120);

            Event e121 = new Event();
            e121.EventStart = new TimeOnly(15, 30);
            e121.EventEnd = new TimeOnly(00, 00);
            e121.Address = 121;
            e121.Name = "Gaststätte";
            _events.Add(e121);

            Event e122 = new Event();
            e122.EventStart = new TimeOnly(11, 00);
            e122.EventEnd = new TimeOnly(19, 00);
            e122.Address = 122;
            e122.Name = "Geschäft";
            _events.Add(e122);

            Event e123 = new Event();
            e123.EventStart = new TimeOnly(17, 30);
            e123.EventEnd = new TimeOnly(21, 30);
            e123.Address = 123;
            e123.Name = "Wohnhaus";
            e123.IsEventStartRandom = true;
            e123.IsEventEndRandom = true;
            _events.Add(e123);

            Event e124 = new Event();
            e124.EventStart = new TimeOnly(10, 00);
            e124.EventEnd = new TimeOnly(17, 30);
            e124.Address = 124;
            e124.Name = "Geschäft";
            _events.Add(e124);

            Event e125 = new Event();
            e125.EventStart = new TimeOnly(20, 00);
            e125.EventEnd = new TimeOnly(1, 30);
            e125.Address = 125;
            e125.IsEventStartRandom = true;
            e125.IsEventEndRandom = true;
            e125.Name = "Wohnhaus Römerzeile Ecke";
            _events.Add(e125);

            Event e126 = new Event();
            e126.EventStart = new TimeOnly(10, 30);
            e126.EventEnd = new TimeOnly(00, 30);
            e126.Address = 126;
            e126.Name = "Kirche";
            _events.Add(e126);

            Event e127 = new Event();
            e127.EventStart = new TimeOnly(6, 30);
            e127.EventEnd = new TimeOnly(13, 30);
            e127.Address = 127;
            e127.Name = "Feinkostladen";
            _events.Add(e127);

        }

    }
}
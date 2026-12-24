using System.Text.Json;

namespace EventHorizon.src.Events
{
    /// <summary>
    /// Why an import file was rejected: a translation key and its arguments.
    /// </summary>
    public record EventImportError(string MessageKey, params object[] Args);

    /// <summary>
    /// Reads and checks the events of an import file without changing anything.
    /// </summary>
    public static class EventImport
    {
        public const long MaxFileSizeInKb = 512;
        public const int MinAddress = 0;
        public const int MaxAddress = 127;

        // without these an entry would silently get default values
        private static readonly string[] RequiredProperties =
            { nameof(Event.Name), nameof(Event.EventStart), nameof(Event.EventEnd), nameof(Event.Address) };

        /// <returns>false with an error if the content is not a complete list of valid events.</returns>
        public static bool TryParse(string? json, out List<Event> events, out EventImportError? error)
        {
            events = new List<Event>();
            error = null;
            try
            {
                using var document = JsonDocument.Parse(json ?? "");
                error = Read(document.RootElement, events);
            }
            // InvalidOperationException: strings with invalid unicode escapes
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                Console.WriteLine($"Error reading events: {ex.Message}");
                error = new EventImportError("ImportInvalidFileMessage");
            }

            if (error != null) events.Clear();
            return error == null;
        }

        private static EventImportError? Read(JsonElement root, List<Event> events)
        {
            if (root.ValueKind != JsonValueKind.Array) return new("ImportInvalidFileMessage");
            if (root.GetArrayLength() == 0) return new("ImportNoEventsMessage");

            var ids = new HashSet<Guid>();
            foreach (var element in root.EnumerateArray())
            {
                var number = events.Count + 1;
                if (element.ValueKind != JsonValueKind.Object) return new("ImportInvalidEventMessage", number);

                foreach (var property in RequiredProperties)
                {
                    if (!element.TryGetProperty(property, out _)) return new("ImportMissingFieldMessage", number, property);
                }

                Event? newEvent;
                try
                {
                    newEvent = element.Deserialize<Event>();
                }
                catch (JsonException ex)
                {
                    Console.WriteLine($"Error reading event {number}: {ex.Message}");
                    return new("ImportInvalidEventMessage", number);
                }

                if (newEvent == null) return new("ImportInvalidEventMessage", number);
                if (string.IsNullOrWhiteSpace(newEvent.Name)) return new("ImportMissingFieldMessage", number, nameof(Event.Name));
                if (newEvent.Address is < MinAddress or > MaxAddress)
                    return new("ImportInvalidAddressMessage", number, newEvent.Address, MinAddress, MaxAddress);
                if (!ids.Add(newEvent.ID)) return new("ImportDuplicateIdMessage", number, newEvent.ID);

                events.Add(newEvent);
            }
            return null;
        }
    }
}

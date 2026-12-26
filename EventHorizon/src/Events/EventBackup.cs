using System.Globalization;
using System.Text;

namespace EventHorizon.src.Events
{
    /// <summary>
    /// The current events could not be saved, so they must not be replaced.
    /// </summary>
    public class EventBackupException : Exception
    {
        public EventBackupException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>
    /// Keeps the events that an import replaces as json files, which can be imported again.
    /// </summary>
    public static class EventBackup
    {
        public const int MaxBackups = 10;
        // next to the database, in Docker the "data" directory is a persistent volume
        public static readonly string BackupDirectory = Path.Combine("data", "backups");

        private const string FilePrefix = "events-";
        private const string FileExtension = ".json";
        private const string TimestampFormat = "yyyyMMdd'T'HHmmssfff'Z'"; // UTC, sorts chronologically

        /// <returns>The path of the new backup.</returns>
        /// <exception cref="EventBackupException">The backup could not be written.</exception>
        public static string Create(string json)
        {
            var timestamp = DateTime.UtcNow.ToString(TimestampFormat, CultureInfo.InvariantCulture);
            var path = Path.Combine(BackupDirectory, FilePrefix + timestamp + FileExtension);
            var temporaryPath = path + ".tmp";
            try
            {
                Directory.CreateDirectory(BackupDirectory);
                // only a completely written file gets the final name
                using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(Encoding.UTF8.GetBytes(json));
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporaryPath, path);
                return path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(temporaryPath);
                throw new EventBackupException($"Could not write the backup {path}: {ex.Message}", ex);
            }
        }

        /// <returns>The file names of the most recent backups, newest first.</returns>
        public static List<string> List(int count)
        {
            if (!Directory.Exists(BackupDirectory)) return new List<string>();

            return Directory.GetFiles(BackupDirectory, FilePrefix + "*" + FileExtension)
                .Where(IsBackup)
                .Select(path => Path.GetFileName(path))
                .OrderBy(name => name, StringComparer.Ordinal)
                .Take(count)
                .ToList();
        }

        /// <returns>The path of the backup, null if it does not exist.</returns>
        public static string? Find(string fileName)
        {
            var path = Path.Combine(BackupDirectory, fileName);
            return File.Exists(path) ? path : null;
        }

        /// <returns>When the backup was written, in local time.</returns>
        public static DateTime GetTimestamp(string fileName)
        {
            var name = Path.GetFileNameWithoutExtension(fileName);
            return DateTime.ParseExact(name[FilePrefix.Length..], TimestampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal);
        }

        /// <summary>
        /// Deletes the oldest backups. Other files in the directory are left alone.
        /// </summary>
        /// <param name="newestBackup">Always kept, even if the clock was wrong when it was written.</param>
        public static void DeleteOldBackups(string newestBackup)
        {
            try
            {
                var oldBackups = Directory.GetFiles(BackupDirectory, FilePrefix + "*" + FileExtension)
                    .Where(path => IsBackup(path) && Path.GetFileName(path) != Path.GetFileName(newestBackup))
                    .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                    .Skip(MaxBackups - 1)
                    .ToList();
                oldBackups.ForEach(TryDelete);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"Error deleting old backups: {ex.Message}");
            }
        }

        private static bool IsBackup(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            return name.StartsWith(FilePrefix, StringComparison.Ordinal)
                && DateTime.TryParseExact(name[FilePrefix.Length..], TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"Could not delete {path}: {ex.Message}");
            }
        }
    }
}

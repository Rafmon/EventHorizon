using Microsoft.EntityFrameworkCore;
using System;

namespace EventHorizon.src.Util
{
    public class SettingsManager
    {
        private readonly IServiceScopeFactory _scopeFactory;


        public bool SimulateI2CDevices { get; set; } = false;
        public bool InvertMemoryOutputs { get; set; } = false;
        public int TimelineDuration { get; set; } = Settings.DefaultTimelineDuration;

        public SettingsManager(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
            Console.WriteLine("Loading Configuration");
            LoadSettings();

            foreach (String arg in Environment.GetCommandLineArgs())
            {
                if (arg.Contains("--simulateI2C") && !SimulateI2CDevices)
                {
                    SimulateI2CDevices = true;
                    Console.WriteLine("Simulating I2CDevices");
                }
            }
        }

        /// <summary>
        /// A copy of the current settings to edit. Changes take effect with <see cref="SaveSettings"/>.
        /// </summary>
        public Settings GetSettings() => new()
        {
            SimulateI2CDevices = SimulateI2CDevices,
            InvertMemoryOutputs = InvertMemoryOutputs,
            TimelineDuration = TimelineDuration
        };

        /// <summary>
        /// Stores the given settings, then applies them and restarts the timeline.
        /// </summary>
        public void SaveSettings(Settings settings)
        {
            if (!Settings.IsValidTimelineDuration(settings.TimelineDuration))
                throw new ArgumentOutOfRangeException(nameof(settings), settings.TimelineDuration, "Invalid timeline duration");

            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settingsEntity = dbContext.Settings.Find(1);
            if (settingsEntity == null)
            {
                settingsEntity = new Settings
                {
                    Id = 1,
                    SimulateI2CDevices = settings.SimulateI2CDevices,
                    InvertMemoryOutputs = settings.InvertMemoryOutputs,
                    TimelineDuration = settings.TimelineDuration
                };
                dbContext.Settings.Add(settingsEntity);
            }
            else
            {
                settingsEntity.SimulateI2CDevices = settings.SimulateI2CDevices;
                settingsEntity.InvertMemoryOutputs = settings.InvertMemoryOutputs;
                settingsEntity.TimelineDuration = settings.TimelineDuration;
                dbContext.Settings.Update(settingsEntity);
            }

            dbContext.SaveChanges();
            SimulateI2CDevices = settings.SimulateI2CDevices;
            InvertMemoryOutputs = settings.InvertMemoryOutputs;
            TimelineDuration = settings.TimelineDuration;
            Console.WriteLine("Settings saved. Resetting timeline");
            //cannot use DI to prevent DI init Circle
            scope.ServiceProvider.GetRequiredService<TimeLineController>().CompleteReset();
        }

        public void LoadSettings()
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settingsEntity = dbContext.Settings.AsNoTracking().FirstOrDefault(s => s.Id == 1);
            if (settingsEntity != null)
            {
                SimulateI2CDevices = settingsEntity.SimulateI2CDevices;
                InvertMemoryOutputs = settingsEntity.InvertMemoryOutputs;
                if (Settings.IsValidTimelineDuration(settingsEntity.TimelineDuration))
                {
                    TimelineDuration = settingsEntity.TimelineDuration;
                }
                else
                {
                    TimelineDuration = Settings.DefaultTimelineDuration;
                    Console.WriteLine($"Ignoring invalid timeline duration {settingsEntity.TimelineDuration}, using {TimelineDuration}");
                }
                Console.WriteLine("Settings loaded.");
            }
            else
            {
                Console.WriteLine("No settings found, using default values.");
            }
        }
    }
}

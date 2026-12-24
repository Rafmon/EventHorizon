using EventHorizon.src.Events;
using EventHorizon.src.TimeLine;
using Xunit;

namespace EventHorizon.Tests
{
    public class TimeLineControllerTests
    {
        private const int Light = 5;
        private const int OtherLight = 40;

        private static Event NewEvent(string start, string end, int address = Light, string name = "Event") => new()
        {
            Name = name,
            EventStart = TimeOnly.Parse(start),
            EventEnd = TimeOnly.Parse(end),
            Address = address
        };

        private static Event Edited(Event e, Action<Event> change)
        {
            var copy = e.Clone();
            change(copy);
            return copy;
        }

        [Fact]
        public void EventSwitchesOnAtStartAndOffAtEnd()
        {
            using var app = new TestApp([NewEvent("17:00", "20:00")]);

            app.TickTo(16, 59);
            Assert.False(app.IsOn(Light));
            app.TickTo(17);
            Assert.True(app.IsOn(Light));
            app.TickTo(19, 59);
            Assert.True(app.IsOn(Light));
            app.TickTo(20);
            Assert.False(app.IsOn(Light));
        }

        [Fact]
        public void OvernightEventStaysOnOverMidnight()
        {
            using var app = new TestApp([NewEvent("17:00", "06:00")]);
            app.TickTo(17);
            var writes = app.RecordWrites();

            app.TickTo(5, 59);
            Assert.True(app.IsOn(Light));
            Assert.Empty(writes);
            app.TickTo(6);
            Assert.False(app.IsOn(Light));
        }

        [Fact]
        public void AddedAndEditedEventsApplyAtOnceWithoutMovingTheClock()
        {
            using var app = new TestApp([NewEvent("20:00", "21:00", OtherLight)]);
            app.TickTo(18);
            var time = app.TimeLine.currentTime;

            var added = NewEvent("17:00", "19:00");
            app.Events.AddEvent(added);
            Assert.True(app.IsOn(Light));

            var shortened = Edited(added, e => e.EventEnd = new TimeOnly(17, 30));
            app.Events.UpdateEvent(shortened);
            Assert.False(app.IsOn(Light));

            // was already over, and now lasts until the next morning
            app.Events.UpdateEvent(Edited(shortened, e => e.EventEnd = new TimeOnly(6, 0)));
            Assert.True(app.IsOn(Light));
            Assert.Equal(time, app.TimeLine.currentTime);
        }

        [Fact]
        public void EventProlongedIntoTheNightAppliesAfterMidnight()
        {
            var evening = NewEvent("17:00", "18:00");
            using var app = new TestApp([evening]);
            app.TickTo(2);
            Assert.False(app.IsOn(Light));

            app.Events.UpdateEvent(Edited(evening, e => e.EventEnd = new TimeOnly(6, 0)));

            Assert.True(app.IsOn(Light));
        }

        [Fact]
        public void ImportedEventsApplyAtOnce()
        {
            using var app = new TestApp([NewEvent("17:00", "20:00")]);
            using var source = new TestApp([NewEvent("17:00", "20:00", OtherLight)]);
            app.TickTo(18);

            Assert.True(app.Events.ImportEventsFromJson(source.Events.ExportEventsToJson()));

            Assert.False(app.IsOn(Light));
            Assert.True(app.IsOn(OtherLight));
        }

        [Theory]
        [InlineData(20)]
        [InlineData(2)]
        public void DeletingAnActiveOvernightEventSwitchesItOffOnce(int hour)
        {
            var overnight = NewEvent("17:00", "06:00");
            using var app = new TestApp([overnight, NewEvent("12:00", "13:00", OtherLight)]);
            app.TickTo(hour);
            Assert.True(app.IsOn(Light));
            var writes = app.RecordWrites();

            app.Events.RemoveEvent(overnight);
            app.TimeLine.Tick();
            app.TimeLine.Tick();

            Assert.False(app.IsOn(Light));
            Assert.Equal([(Light, false)], writes);
        }

        [Fact]
        public void MovingAnActiveEventToAnotherAddressSwitchesBoth()
        {
            var overnight = NewEvent("17:00", "06:00");
            using var app = new TestApp([overnight]);
            app.TickTo(20);

            app.Events.UpdateEvent(Edited(overnight, e => e.Address = OtherLight));

            Assert.False(app.IsOn(Light));
            Assert.True(app.IsOn(OtherLight));
        }

        [Fact]
        public void OffEventInTheTickThatEndsTheCycleIsNotLost()
        {
            using var app = new TestApp([NewEvent("10:00", "23:58")]);
            app.TickTo(23, 56);
            Assert.True(app.IsOn(Light));

            app.TimeLine.SetPlayState(TimeLinePlayState.X5);
            app.TimeLine.Tick();

            Assert.Equal(0, app.TimeLine.currentTime);
            Assert.False(app.IsOn(Light));
        }

        [Fact]
        public void CompleteResetSwitchesToTheStateAtMidnight()
        {
            using var app = new TestApp([NewEvent("17:00", "20:00"), NewEvent("17:00", "06:00", OtherLight)]);
            app.TickTo(18);

            app.TimeLine.CompleteReset();

            Assert.Equal(0, app.TimeLine.currentTime);
            Assert.False(app.IsOn(Light));
            Assert.True(app.IsOn(OtherLight));
        }

        [Fact]
        public void OverlappingEventsKeepTheAddressOnUntilTheLastOneEnds()
        {
            using var app = new TestApp([NewEvent("17:00", "20:00"), NewEvent("18:00", "22:00"), NewEvent("22:00", "23:00")]);
            app.TickTo(16);
            var writes = app.RecordWrites();

            app.TickTo(20);
            Assert.True(app.IsOn(Light));
            app.TickTo(23, 30);

            Assert.Equal([(Light, true), (Light, false)], writes);
        }

        [Fact]
        public void EventsShorterThanATickNeverLeaveTheLightOn()
        {
            // many events, because the order of equal elements in an unstable sort depends on the list size
            var events = Enumerable.Range(0, 40).Select(i => NewEvent("12:01", "12:02", i));
            using var app = new TestApp(events, duration: 180);

            for (var i = 0; i < 400; i++)
            {
                app.TimeLine.Tick();
                if (app.TimeLine.currentTime == 100)
                    Assert.DoesNotContain(Enumerable.Range(0, 40), app.IsOn);
            }
        }

        [Fact]
        public void ManualToggleLastsUntilTheNextScheduledChange()
        {
            using var app = new TestApp([NewEvent("17:00", "20:00")]);
            app.TickTo(18);

            app.SwitchByHand(Light, false);
            app.Events.AddEvent(NewEvent("18:00", "19:00", OtherLight));
            app.TickTo(19, 59);
            Assert.False(app.IsOn(Light));

            app.TickTo(20);
            app.SwitchByHand(Light, true);
            app.TickTo(16, 59);
            Assert.True(app.IsOn(Light));
            app.TickTo(20);
            Assert.False(app.IsOn(Light));
        }

        [Fact]
        public void FirstTickWritesAllUsedAddressesOnce()
        {
            using var app = new TestApp([NewEvent("10:00", "20:00"), NewEvent("17:00", "20:00", OtherLight)]);
            var writes = app.RecordWrites();

            app.TimeLine.Tick();
            app.TimeLine.Tick();

            Assert.Equal([(Light, true), (OtherLight, false)], writes.Order());
        }

        [Fact]
        public void FailingAndMissingAddressesDoNotStopTheOthers()
        {
            using var app = new TestApp([NewEvent("10:00", "20:00"), NewEvent("10:00", "20:00", 999), NewEvent("10:00", "20:00", OtherLight)]);
            var writes = app.RecordWrites(failingAddress: Light);

            app.TimeLine.Tick();

            Assert.Equal([(OtherLight, true)], writes);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void NonPositiveDurationFallsBackToTheDefault(int duration)
        {
            using var app = new TestApp([NewEvent("17:00", "20:00")], duration);
            Assert.Equal(180, app.TimeLine.Duration);

            app.ChangeDuration(60);
            Assert.Equal(60, app.TimeLine.Duration);
            app.ChangeDuration(duration);
            Assert.Equal(180, app.TimeLine.Duration);

            app.TickTo(18);
            Assert.True(app.IsOn(Light));
            app.TickTo(21);
            Assert.False(app.IsOn(Light));
        }

        [Fact]
        public void PausedTimelineKeepsTheClock()
        {
            using var app = new TestApp([NewEvent("17:00", "20:00")]);
            var time = app.TimeLine.currentTime;

            app.TimeLine.SetPlayState(TimeLinePlayState.Pause);
            app.TimeLine.Tick();

            Assert.Equal(TimeLinePlayState.Pause, app.TimeLine.CurrentPlayState);
            Assert.Equal(time, app.TimeLine.currentTime);
        }

        [Fact]
        public void SkipToNextEventAppliesAtOnceAndCanBeRepeated()
        {
            using var app = new TestApp([NewEvent("17:00", "20:00", name: "House"), NewEvent("18:00", "06:00", OtherLight, "Street")]);

            Assert.Equal((17 * 60, true, "House"), Next());
            app.TimeLine.SkipToNextEvent();
            Assert.Equal(17 * 60, app.TimeLine.currentTime);
            Assert.True(app.IsOn(Light));

            Assert.Equal((18 * 60, true, "Street"), Next());
            app.TimeLine.SkipToNextEvent();
            Assert.True(app.IsOn(OtherLight));

            Assert.Equal((20 * 60, false, "House"), Next());
            app.TimeLine.SkipToNextEvent();
            Assert.False(app.IsOn(Light));

            // the street light ends in the next cycle
            Assert.Null(app.TimeLine.NextEvent);
            app.TimeLine.SkipToNextEvent();
            Assert.Equal(20 * 60, app.TimeLine.currentTime);
            app.TickTo(0);
            Assert.Equal((6 * 60, false, "Street"), Next());

            (int, bool, string) Next()
            {
                var next = app.TimeLine.NextEvent!;
                return (next.ExecutionTime, next.IsActive, next.Name);
            }
        }

        [Fact]
        public void RandomTimesAreDrawnOncePerCycle()
        {
            var random = Edited(NewEvent("12:30", "20:00"), e =>
            {
                e.IsEventStartRandom = e.IsEventEndRandom = true;
                e.EventStartOffset = e.EventEndOffset = new TimeOnly(3, 0);
            });
            using var app = new TestApp([random], random: new Random(1));
            app.TimeLine.Tick();
            var starts = new HashSet<int>();

            for (var cycle = 0; cycle < 5; cycle++)
            {
                app.TickTo(12, 29);
                var writes = app.RecordWrites();
                while (writes.Count == 0) app.TimeLine.Tick();
                Assert.InRange(app.TimeLine.currentTime, 12 * 60 + 30, 15 * 60 + 30);
                starts.Add(app.TimeLine.currentTime);

                while (writes.Count == 1) app.TimeLine.Tick();
                Assert.InRange(app.TimeLine.currentTime, 20 * 60, 23 * 60);

                app.TickTo(12);
                Assert.Equal([(Light, true), (Light, false)], writes);
            }
            Assert.True(starts.Count > 1);
        }

        [Fact]
        public void EditingAnEventDoesNotRedrawRandomTimes()
        {
            var random = Edited(NewEvent("17:00", "23:00"), e =>
            {
                e.IsEventStartRandom = true;
                e.EventStartOffset = new TimeOnly(5, 0);
            });
            var other = NewEvent("23:00", "23:30", OtherLight);
            using var app = new TestApp([random, other], random: new Random(1));
            app.TimeLine.Tick();
            var start = app.TimeLine.NextEvent!.ExecutionTime;

            for (var i = 0; i < 20; i++)
            {
                app.Events.UpdateEvent(Edited(other, e => e.EventStart = new TimeOnly(23, 0).AddMinutes(i)));
                app.Events.UpdateEvent(Edited(random, e => e.Name = $"Renamed {i}"));
                Assert.Equal(start, app.TimeLine.NextEvent!.ExecutionTime);
            }
        }

        [Fact]
        public void RandomEndAfterMidnightKeepsItsDraw()
        {
            var random = Edited(NewEvent("20:00", "23:30"), e =>
            {
                e.IsEventEndRandom = true;
                e.EventEndOffset = new TimeOnly(2, 0);
            });
            using var app = new TestApp([random], random: new Random(1));
            app.TimeLine.Tick();
            var endedAfterMidnight = 0;

            for (var cycle = 0; cycle < 20; cycle++)
            {
                app.TickTo(20);
                var writes = app.RecordWrites();
                while (writes.Count == 0) app.TimeLine.Tick();
                if (app.TimeLine.currentTime is > 0 and <= 90) endedAfterMidnight++;

                // neither cut off at midnight nor switched on again by the draw of the new cycle
                app.TickTo(19, 59);
                Assert.Equal([(Light, false)], writes);
            }
            Assert.True(endedAfterMidnight > 0);
        }

        [Fact]
        public void RandomStartBehindTheEndSkipsTheEvent()
        {
            var random = Edited(NewEvent("17:00", "18:00"), e =>
            {
                e.IsEventStartRandom = true;
                e.EventStartOffset = new TimeOnly(3, 0);
            });
            using var app = new TestApp([random], random: new HighestRandom());
            app.TimeLine.Tick();
            var writes = app.RecordWrites();

            app.TickTo(12);

            Assert.Empty(writes);
        }

        [Fact]
        public async Task ConcurrentEditsAndTicksDoNotDeadlock()
        {
            var edited = NewEvent("17:00", "20:00");
            using var app = new TestApp([edited]);

            var ticks = Task.Run(() => { for (var i = 0; i < 2000; i++) app.TimeLine.Tick(); });
            var edits = Task.Run(() => { for (var i = 0; i < 50; i++) app.Events.UpdateEvent(Edited(edited, e => e.Address = i)); });

            await Task.WhenAll(ticks, edits).WaitAsync(TimeSpan.FromSeconds(30));
        }

        private class HighestRandom : Random
        {
            public override double NextDouble() => Math.BitDecrement(1.0);
        }
    }
}

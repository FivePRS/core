using System;
using System.Linq;
using System.Threading.Tasks;
using FivePRS.Core.Civilian;
using FivePRS.Core.Police;
using Xunit;

namespace FivePRS.Tests
{
    [Collection(TestDatabase.Collection)]
    public sealed class SpeedClockTests : IAsyncLifetime
    {
        private static readonly OfficerInfo Officer = new() { License = "license:cop", Name = "Officer Pixel", Callsign = "1-ADAM-12" };
        private static readonly OfficerInfo Partner = new() { License = "license:partner", Name = "Officer Two", Callsign = "1-ADAM-13" };

        private TestDatabase _database = null!;

        public async Task InitializeAsync() => _database = await TestDatabase.CreateAsync();

        public Task DisposeAsync()
        {
            _database.Dispose();
            return Task.CompletedTask;
        }

        private static SpeedClock Clock(int speed, SpeedClockSource source = SpeedClockSource.FrontRadar, string? plate = "ABC 123")
        {
            var clock = new SpeedClock { Source = source, Speed = speed, Plate = plate, Model = "Buffalo", Location = "Route 68, Harmony" };
            Assert.True(clock.Normalize());
            return clock;
        }

        [Fact]
        public async Task Recent_ReturnsOnlyTheOfficersClocks_NewestFirst()
        {
            await _database.SpeedClocks.AddAsync(Clock(61), Officer);
            await _database.SpeedClocks.AddAsync(Clock(88, SpeedClockSource.Lidar), Officer);
            await _database.SpeedClocks.AddAsync(Clock(45), Partner);

            var clocks = await _database.SpeedClocks.RecentAsync(Officer.License, 50);

            Assert.Equal(new[] { 88, 61 }, clocks.Select(clock => clock.Speed));
            Assert.Equal(SpeedClockSource.Lidar, clocks[0].Source);
            Assert.Equal("ABC 123", clocks[0].Plate);
            Assert.Equal("Buffalo", clocks[0].Model);
        }

        [Fact]
        public async Task Recent_KeepsMissingValuesEmpty()
        {
            await _database.SpeedClocks.AddAsync(Clock(30, plate: null), Officer);

            var clock = Assert.Single(await _database.SpeedClocks.RecentAsync(Officer.License, 50));

            Assert.Null(clock.Plate);
            Assert.Null(clock.Fast);
            Assert.Null(clock.Distance);
        }

        [Fact]
        public async Task Prune_RemovesClocksOlderThanTheCutoff()
        {
            await _database.SpeedClocks.AddAsync(Clock(50), Officer);

            await _database.SpeedClocks.PruneAsync(DateTime.UtcNow.AddMinutes(1));

            Assert.Empty(await _database.SpeedClocks.RecentAsync(Officer.License, 50));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(SpeedClock.MaxSpeed + 1)]
        public void Normalize_RejectsImpossibleSpeeds(int speed) =>
            Assert.False(new SpeedClock { Speed = speed }.Normalize());

        [Fact]
        public void Normalize_DropsValuesThatDontApply()
        {
            var clock = new SpeedClock { Source = SpeedClockSource.RearRadar, Speed = 70, Fast = 60, Distance = 40, Units = "furlongs", Plate = "!!", Location = new string('x', 200) };

            Assert.True(clock.Normalize());
            Assert.Null(clock.Fast);
            Assert.Null(clock.Distance);
            Assert.Null(clock.Plate);
            Assert.Equal("mph", clock.Units);
            Assert.Equal(SpeedClock.MaxLocationLength, clock.Location.Length);
        }

        [Fact]
        public void Normalize_KeepsLidarDistanceAndFasterReadings()
        {
            var lidar = new SpeedClock { Source = SpeedClockSource.Lidar, Speed = 70, Distance = 120, Units = "kmh" };
            var radar = new SpeedClock { Source = SpeedClockSource.FrontRadar, Speed = 55, Fast = 80 };

            Assert.True(lidar.Normalize());
            Assert.True(radar.Normalize());
            Assert.Equal(120, lidar.Distance);
            Assert.Equal("kmh", lidar.Units);
            Assert.Equal(80, radar.Fast);
        }

        [Fact]
        public void Normalize_RejectsUnknownSources() =>
            Assert.False(new SpeedClock { Source = (SpeedClockSource)9, Speed = 50 }.Normalize());
    }
}

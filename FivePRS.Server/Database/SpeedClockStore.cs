using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FivePRS.Core.Civilian;
using FivePRS.Core.Police;

namespace FivePRS.Server.Database
{
    public sealed class SpeedClockStore : SqlStore
    {
        private const string Columns = "id, source, speed, fast, units, distance, plate, model, location, created_at";

        public SpeedClockStore(IDatabaseProvider db) : base(db)
        {
        }

        public async Task<int> AddAsync(SpeedClock clock, OfficerInfo officer)
        {
            var id = await InsertAsync(
                "INSERT INTO fiveprs_speed_clocks (officer_license, officer_name, source, speed, fast, units, distance, plate, model, location, created_at) " +
                "VALUES (@license, @name, @source, @speed, @fast, @units, @distance, @plate, @model, @location, @now)",
                ("@license", officer.License), ("@name", officer.Name), ("@source", (int)clock.Source), ("@speed", clock.Speed),
                ("@fast", clock.Fast), ("@units", clock.Units), ("@distance", clock.Distance), ("@plate", clock.Plate),
                ("@model", clock.Model), ("@location", clock.Location), ("@now", DateTime.UtcNow));
            return Convert.ToInt32(id);
        }

        public Task<List<SpeedClock>> RecentAsync(string license, int limit) =>
            QueryAsync($"SELECT {Columns} FROM fiveprs_speed_clocks WHERE officer_license = @license ORDER BY created_at DESC, id DESC LIMIT {limit}",
                Read, ("@license", license));

        public Task PruneAsync(DateTime before) =>
            ExecuteAsync("DELETE FROM fiveprs_speed_clocks WHERE created_at < @before", ("@before", before));

        private static SpeedClock Read(DbRow row) => new()
        {
            Id        = row.GetInt32("id"),
            Source    = (SpeedClockSource)row.GetInt32("source"),
            Speed     = row.GetInt32("speed"),
            Fast      = row.IsNull("fast") ? null : row.GetInt32("fast"),
            Units     = row.GetString("units"),
            Distance  = row.IsNull("distance") ? null : row.GetInt32("distance"),
            Plate     = row.IsNull("plate") ? null : row.GetString("plate"),
            Model     = row.IsNull("model") ? null : row.GetString("model"),
            Location  = row.GetString("location"),
            CreatedAt = row.GetDateTime("created_at"),
        };
    }
}

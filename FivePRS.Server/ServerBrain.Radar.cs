using System;
using System.Threading.Tasks;
using CitizenFX.FiveM.Server;
using CitizenFX.FiveM.Server.Entities;
using CitizenFX.FiveM.Shared.Serialization;
using FivePRS.Core.Config;
using FivePRS.Core.Events;
using FivePRS.Core.Police;
using Newtonsoft.Json;

namespace FivePRS.Server
{
    public partial class ServerBrain
    {
        private const int ClockHistoryLimit = 50;

        private void RegisterRadarEvents()
        {
            API.OnNetEvent(EventNames.ServerSpeedClock, new Action<Player, string>(OnSpeedClock));
            API.OnNetEvent(EventNames.ServerSpeedClocksRequest, new Action<Player>(OnSpeedClocksRequest));
        }

        private async void OnSpeedClock([FromSource] Player player, string json)
        {
            if (!ConfigManager.Settings.Radar.Enabled || !_db.IsReady) return;
            if (!Allow(player, "speedClocks", l => l.SpeedClocks) || !TryGetOfficer(player, out var officer)) return;

            SpeedClock? clock;
            try
            {
                clock = JsonConvert.DeserializeObject<SpeedClock>(json);
            }
            catch (JsonException)
            {
                return;
            }

            if (clock is null || !clock.Normalize()) return;

            try
            {
                await _db.SpeedClocks.AddAsync(clock, officer);
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not save a speed clock for {player.Name}", ex);
            }
        }

        private async void OnSpeedClocksRequest([FromSource] Player player)
        {
            if (!_db.IsReady || !Allow(player, "requests", l => l.Requests) || !TryGetOfficer(player, out var officer)) return;

            try
            {
                var clocks = await _db.SpeedClocks.RecentAsync(officer.License, ClockHistoryLimit);
                TriggerClientEvent(player, EventNames.ClientSpeedClocks, JsonConvert.SerializeObject(clocks));
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not load speed clocks for {player.Name}", ex);
            }
        }

        private async Task PruneSpeedClocksAsync()
        {
            try
            {
                await _db.SpeedClocks.PruneAsync(DateTime.UtcNow.AddDays(-SpeedClock.KeepDays));
            }
            catch (Exception ex)
            {
                Log.Warn("Could not remove old speed clocks", ex);
            }
        }
    }
}

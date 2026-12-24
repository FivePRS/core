using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CitizenFX.FiveM.Server;
using CitizenFX.FiveM.Server.Entities;
using CitizenFX.FiveM.Shared.Serialization;
using FivePRS.Core.Civilian;
using FivePRS.Core.Config;
using FivePRS.Core.Events;
using FivePRS.Core.Models;
using Newtonsoft.Json;

namespace FivePRS.Server
{
    public partial class ServerBrain
    {
        private const int PositionFlushMs = 300_000;

        private readonly Dictionary<string, SavedPosition> _positions = new();
        private readonly HashSet<string> _unsavedPositions = new();

        private void RegisterPositionEvents()
        {
            API.OnNetEvent(EventNames.ServerReportPosition, new Action<Player, float, float, float, float>(OnReportPosition));
            API.OnNetEvent(EventNames.ServerLastPositionRequest, new Action<Player>(OnLastPositionRequest));
            API.EveryTick(FlushPositionsTickAsync);
        }

        private void OnReportPosition([FromSource] Player player, float x, float y, float z, float heading)
        {
            if (!Allow(player, "positions", l => l.Positions) || UsesFramework) return;

            var license  = GetLicense(player);
            var position = SavedPosition.Create(x, y, z, heading);
            if (license is null || position is null) return;

            _positions[license] = position;
            _unsavedPositions.Add(license);
        }

        private async void OnLastPositionRequest([FromSource] Player player)
        {
            if (!Allow(player, "requests", l => l.Requests)) return;

            var license = GetLicense(player);
            if (license is null) return;

            SavedPosition? position = null;
            try
            {
                if (ConfigManager.Settings.Spawn.RestoreLastLocation && _db.IsReady && !UsesFramework)
                    position = _positions.TryGetValue(license, out var cached) ? cached : await _db.Positions.GetAsync(license);
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not load {player.Name}'s last position", ex);
            }

            var model = string.Empty;
            try
            {
                if (!UsesFramework) model = await SpawnModelAsync(license);
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not load {player.Name}'s spawn model", ex);
            }

            TriggerClientEvent(player, EventNames.ClientLastPosition, position is not null,
                position?.X ?? 0f, position?.Y ?? 0f, position?.Z ?? 0f, position?.Heading ?? 0f, model);
        }

        private async Task<string> SpawnModelAsync(string license)
        {
            if (_civilians is null || _appearances is null || !_db.IsReady) return string.Empty;

            var active = await _civilians.GetActiveCharacterAsync(license);
            if (active is null) return string.Empty;

            var json = await _appearances.GetAsync(active.Id);
            if (!string.IsNullOrEmpty(json))
            {
                var model = JsonConvert.DeserializeObject<CharacterAppearance>(json!)?.Model;
                if (!string.IsNullOrEmpty(model)) return model!;
            }

            return string.Equals(active.Gender, "Female", StringComparison.OrdinalIgnoreCase)
                ? AppearanceRules.FemaleFreemode
                : AppearanceRules.MaleFreemode;
        }

        private async Task SavePositionAsync(string license)
        {
            if (!_db.IsReady || !_unsavedPositions.Remove(license) || !_positions.TryGetValue(license, out var position)) return;

            try
            {
                await _db.Positions.SaveAsync(license, position);
            }
            catch (Exception ex)
            {
                Log.Warn("Could not save a position", ex);
            }
        }

        private async Task ForgetPositionAsync(string license)
        {
            await SavePositionAsync(license);
            _positions.Remove(license);
        }

        private async Task FlushPositionsTickAsync()
        {
            await API.Delay(PositionFlushMs);
            foreach (var license in _unsavedPositions.ToList())
                await SavePositionAsync(license);
        }
    }
}

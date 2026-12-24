using System;
using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Server;
using CitizenFX.FiveM.Server.Entities;
using CitizenFX.FiveM.Shared.Serialization;
using FivePRS.Core.Events;
using FivePRS.Server.Civilian;
using FivePRS.Server.Database;
using Newtonsoft.Json;

namespace FivePRS.Server
{
    public partial class ServerBrain
    {
        private const float ShowCardRangeM = 4f;

        private CivilianService? _civilians;

        private void RegisterCivilianEvents()
        {
            API.OnNetEvent(EventNames.ServerCivilianRequest, new Action<Player>(OnCivilianRequest));
            API.OnNetEvent(EventNames.ServerCharacterCreate, new Action<Player, string, string, string, string>(OnCharacterCreate));
            API.OnNetEvent(EventNames.ServerCharacterSelect, new Action<Player, int>(OnCharacterSelect));
            API.OnNetEvent(EventNames.ServerCharacterDelete, new Action<Player, int>(OnCharacterDelete));
            API.OnNetEvent(EventNames.ServerLicenseApply, new Action<Player, string>(OnLicenseApply));
            API.OnNetEvent(EventNames.ServerVehicleRegister, new Action<Player, string>(OnVehicleRegister));
            API.OnNetEvent(EventNames.ServerVehicleRemove, new Action<Player, int>(OnVehicleRemove));
            API.OnNetEvent(EventNames.ServerVehicleSetStolen, new Action<Player, int, bool>(OnVehicleSetStolen));
            API.OnNetEvent(EventNames.ServerCharacterPhoto, new Action<Player, int, string>(OnCharacterPhoto));
            API.OnNetEvent(EventNames.ServerShowLicense, new Action<Player, int, string>(OnShowLicense));
        }

        private void OnCharacterPhoto([FromSource] Player player, int characterId, string photo) =>
            RunCivilian(player, (service, license) => service.SetPhotoAsync(license, characterId, photo),
                AuditActions.PhotoSet, $"character {characterId}");

        private async void OnShowLicense([FromSource] Player player, int targetId, string type)
        {
            if (!Allow(player, "civilian", l => l.Civilian) || _civilians is null) return;

            var license = GetLicense(player);
            if (license is null) return;

            if (!TryGetPlayer(targetId, out var target) || target.StrHandle == player.StrHandle || !AreNear(player, target, ShowCardRangeM))
            {
                Notify(player, "~r~Nobody is close enough to show your license to.");
                return;
            }

            try
            {
                var card = await _civilians.GetLicenseCardAsync(license, type);
                if (card is null)
                {
                    Notify(player, "~r~You don't hold that license.");
                    return;
                }

                TriggerClientEvent(target, EventNames.ClientShowCard, JsonConvert.SerializeObject(card));
                Notify(player, $"You showed your {card.License.Name} to {target.Name}.");
            }
            catch (Exception ex)
            {
                Log.Error($"Showing {player.Name}'s license failed", ex);
            }
        }

        private static bool AreNear(Player first, Player second, float range)
        {
            var a = Native.GetEntityCoords(Native.GetPlayerPed(first.StrHandle));
            var b = Native.GetEntityCoords(Native.GetPlayerPed(second.StrHandle));
            if (a == Vector3.Zero || b == Vector3.Zero) return true;
            return Vector3.Distance(a, b) <= range;
        }

        private void OnCivilianRequest([FromSource] Player player) =>
            RunCivilian(player, (_, __) => Task.FromResult<string?>(null));

        private void OnCharacterCreate([FromSource] Player player, string firstName, string lastName, string dateOfBirth, string gender) =>
            RunCivilian(player, (service, license) => service.CreateCharacterAsync(license, firstName, lastName, dateOfBirth, gender),
                AuditActions.CharacterCreated, $"{firstName} {lastName}");

        private void OnCharacterSelect([FromSource] Player player, int characterId) =>
            RunCivilian(player, (service, license) => service.SelectCharacterAsync(license, characterId));

        private void OnCharacterDelete([FromSource] Player player, int characterId) =>
            RunCivilian(player, async (service, license) =>
                {
                    var error = await service.DeleteCharacterAsync(license, characterId);
                    if (error is null && _appearances is not null) await _appearances.DeleteAsync(characterId);
                    return error;
                },
                AuditActions.CharacterDeleted, $"character {characterId}");

        private void OnLicenseApply([FromSource] Player player, string type) =>
            RunCivilian(player, (service, license) => service.ApplyForLicenseAsync(license, type),
                AuditActions.LicenseIssued, type);

        private void OnVehicleRegister([FromSource] Player player, string model)
        {
            var ped = Native.GetPlayerPed(player.StrHandle);
            var vehicle = ped == 0 ? 0 : Native.GetVehiclePedIsIn(ped, false);

            if (vehicle == 0 || Native.GetPedInVehicleSeat(vehicle, -1) != ped)
            {
                TriggerClientEvent(player, EventNames.ClientCivilianError, "Get in the driver's seat of the vehicle you want to register.");
                return;
            }

            var plate = Native.GetVehicleNumberPlateText(vehicle);
            RunCivilian(player, (service, license) => service.RegisterVehicleAsync(license, plate, model),
                AuditActions.VehicleRegistered, plate?.Trim() ?? string.Empty);
        }

        private void OnVehicleRemove([FromSource] Player player, int vehicleId) =>
            RunCivilian(player, (service, license) => service.RemoveVehicleAsync(license, vehicleId),
                AuditActions.VehicleRemoved, $"vehicle {vehicleId}");

        private void OnVehicleSetStolen([FromSource] Player player, int vehicleId, bool stolen) =>
            RunCivilian(player, (service, license) => service.SetVehicleStolenAsync(license, vehicleId, stolen));

        private async void RunCivilian(Player player, Func<CivilianService, string, Task<string?>> action,
            string? auditAction = null, string? auditDetails = null)
        {
            var license = GetLicense(player);
            if (license is null) return;

            if (!Allow(player, "civilian", l => l.Civilian))
            {
                TriggerClientEvent(player, EventNames.ClientCivilianError, "Slow down. Try again in a few seconds.");
                return;
            }

            if (_civilians is null)
            {
                TriggerClientEvent(player, EventNames.ClientCivilianError, "Civilian records are not available yet.");
                return;
            }

            try
            {
                var error = await action(_civilians, license);
                if (error is not null)
                    TriggerClientEvent(player, EventNames.ClientCivilianError, error);
                else if (auditAction is not null)
                    Audit(auditAction, player, license, auditDetails ?? string.Empty);

                var state = await _civilians.GetStateAsync(license);
                TriggerClientEvent(player, EventNames.ClientCivilianState, JsonConvert.SerializeObject(state));
                await SendAppearanceAsync(player, license);
            }
            catch (Exception ex)
            {
                Log.Error($"Civilian action failed for {player.Name}", ex);
                TriggerClientEvent(player, EventNames.ClientCivilianError, "Something went wrong. Please try again.");
            }
        }
    }
}

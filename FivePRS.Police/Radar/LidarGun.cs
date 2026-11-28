using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CitizenFX.Core;
using CitizenFX.Core.Native;
using FivePRS.Client;
using FivePRS.Client.Agency;
using FivePRS.Core.Config;
using FivePRS.Core.Models;
using FivePRS.Core.Police;
using FivePRS.Core.Text;
using Newtonsoft.Json;

namespace FivePRS.Police.Radar
{
    public class LidarGun : BaseScript
    {
        private const int AttackControl = 24;
        private const int VehicleShapeFlags = 2;
        private const int LspdTint = 5;
        private const int ReticleComponent = 14;
        private const uint Unarmed = 0xA2719263;

        private bool _on;
        private bool _aiming;
        private uint _device;
        private bool _hadDevice;
        private int _previousTint;
        private uint _previousWeapon;

        public LidarGun()
        {
            API.RegisterCommand(KeyCommands.Lidar, new Action<int, List<object>, string>((_, __, ___) => Toggle()), false);
            API.RegisterKeyMapping(KeyCommands.Lidar, "FivePRS: Toggle lidar gun", "keyboard", "K");

            EventHandlers["onClientResourceStop"] += new Action<string>(name =>
            {
                if (name == API.GetCurrentResourceName()) Stop();
            });
        }

        private static RadarSettings Settings => ConfigManager.Settings.Radar;

        private static bool CanUse =>
            BaseAgency.Active?.Department == Department.Police && Game.PlayerPed.Exists() && !Game.PlayerPed.IsDead && !Game.PlayerPed.IsInVehicle();

        private void Toggle()
        {
            if (!Settings.Lidar) return;
            if (_on)
            {
                Stop();
                return;
            }

            if (!CanUse)
            {
                ClientBrain.ShowNotification("Use the lidar on foot while you're on duty with Police.", "~b~Lidar");
                return;
            }

            var ped = Game.PlayerPed.Handle;
            _device = Weapon();
            _previousWeapon = (uint)API.GetSelectedPedWeapon(ped);
            _hadDevice = API.HasPedGotWeapon(ped, _device, false);
            _previousTint = _hadDevice ? API.GetPedWeaponTintIndex(ped, _device) : 0;

            API.GiveWeaponToPed(ped, _device, 1, false, true);
            if (IsDefaultWeapon) API.SetPedWeaponTintIndex(ped, _device, LspdTint);
            API.SetCurrentPedWeapon(ped, _device, true);

            _on = true;
            _aiming = false;
            Send("show", new { units = Settings.Metric ? "KM/H" : "MPH", anchor = HudAnchor.Minimap() });
            Tick += OnTick;
        }

        private bool IsDefaultWeapon => _device == (uint)API.GetHashKey(RadarSettings.DefaultLidarWeapon);

        private static uint Weapon()
        {
            var configured = (uint)API.GetHashKey(string.IsNullOrWhiteSpace(Settings.LidarWeapon) ? RadarSettings.DefaultLidarWeapon : Settings.LidarWeapon.Trim());
            return API.IsWeaponValid(configured) ? configured : (uint)API.GetHashKey(RadarSettings.DefaultLidarWeapon);
        }

        private void Stop()
        {
            if (!_on) return;
            _on = false;
            Tick -= OnTick;
            Send("hide", null);

            var ped = Game.PlayerPed;
            if (!ped.Exists()) return;

            if (_hadDevice)
            {
                if (IsDefaultWeapon) API.SetPedWeaponTintIndex(ped.Handle, _device, _previousTint);
            }
            else API.RemoveWeaponFromPed(ped.Handle, _device);
            var restore = _previousWeapon != _device && API.HasPedGotWeapon(ped.Handle, _previousWeapon, false) ? _previousWeapon : Unarmed;
            API.SetCurrentPedWeapon(ped.Handle, restore, true);
        }

        private async Task OnTick()
        {
            if (!CanUse || (uint)API.GetSelectedPedWeapon(Game.PlayerPed.Handle) != _device)
            {
                Stop();
                return;
            }

            API.DisablePlayerFiring(API.PlayerId(), true);
            API.DisableControlAction(0, AttackControl, true);

            var aiming = API.IsPlayerFreeAiming(API.PlayerId());
            if (aiming) API.HideHudComponentThisFrame(ReticleComponent);
            if (aiming != _aiming)
            {
                _aiming = aiming;
                Send("aim", new { aiming });
            }

            if (API.IsDisabledControlJustPressed(0, AttackControl)) Measure();
            await Task.FromResult(0);
        }

        private void Measure()
        {
            var target = AimedVehicle() ?? RaycastVehicle();
            if (target is null)
            {
                Send("reading", new { miss = true });
                return;
            }

            var distance = Vector3.Distance(Game.PlayerPed.Position, API.GetEntityCoords(target.Value, false));
            var speed = Settings.ToDisplaySpeed(API.GetEntitySpeed(target.Value));
            SpeedClocks.Record(SpeedClockSource.Lidar, speed, null, (int)Math.Round(distance), target.Value);
            Send("reading", new
            {
                speed,
                distance = (int)Math.Round(Settings.Metric ? distance : distance * 3.28084f),
                distanceUnits = Settings.Metric ? "m" : "ft",
            });
        }

        private static int? AimedVehicle()
        {
            var entity = 0;
            if (!API.IsPlayerFreeAiming(API.PlayerId()) || !API.GetEntityPlayerIsFreeAimingAt(API.PlayerId(), ref entity) || entity == 0)
                return null;

            if (API.IsEntityAVehicle(entity)) return entity;
            if (API.IsEntityAPed(entity) && API.IsPedInAnyVehicle(entity, false)) return API.GetVehiclePedIsIn(entity, false);
            return null;
        }

        private static int? RaycastVehicle()
        {
            var origin = API.GetGameplayCamCoord();
            var rotation = API.GetGameplayCamRot(2);
            var pitch = rotation.X * Math.PI / 180.0;
            var yaw = rotation.Z * Math.PI / 180.0;
            var direction = new Vector3(
                (float)(-Math.Sin(yaw) * Math.Abs(Math.Cos(pitch))),
                (float)(Math.Cos(yaw) * Math.Abs(Math.Cos(pitch))),
                (float)Math.Sin(pitch));
            var end = origin + direction * Settings.LidarRange;

            var test = API.StartExpensiveSynchronousShapeTestLosProbe(origin.X, origin.Y, origin.Z, end.X, end.Y, end.Z,
                VehicleShapeFlags, Game.PlayerPed.Handle, 7);

            var hit = false;
            var position = Vector3.Zero;
            var normal = Vector3.Zero;
            var entity = 0;
            API.GetShapeTestResult(test, ref hit, ref position, ref normal, ref entity);
            return hit && entity != 0 && API.IsEntityAVehicle(entity) ? entity : null;
        }

        private static void Send(string type, object? payload) =>
            API.SendNuiMessage(JsonConvert.SerializeObject(new { screen = "lidar", type, payload }));
    }
}

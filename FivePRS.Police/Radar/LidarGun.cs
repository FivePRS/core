using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client;
using FivePRS.Client.Agency;
using FivePRS.Client.Gta;
using FivePRS.Core.Config;
using FivePRS.Core.Models;
using FivePRS.Core.Police;
using FivePRS.Core.Text;
using Newtonsoft.Json;

namespace FivePRS.Police.Radar
{
    public class LidarGun : IScript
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
            CommandRegistry.Register(KeyCommands.Lidar, new Action<int, List<object>, string>((_, __, ___) => Toggle()), false);
            KeyMappings.Register(KeyCommands.Lidar, "FivePRS: Toggle lidar gun", "K");

            API.OnEvent("onClientResourceStop", new Action<string>(name =>
            {
                if (name == Native.GetCurrentResourceName()) Stop();
            }));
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
            _previousWeapon = (uint)Native.GetSelectedPedWeapon(ped);
            _hadDevice = Native.HasPedGotWeapon(ped, _device, 0);
            _previousTint = _hadDevice ? Native.GetPedWeaponTintIndex(ped, _device) : 0;

            Native.GiveWeaponToPed(ped, _device, 1, false, true);
            if (IsDefaultWeapon) Native.SetPedWeaponTintIndex(ped, _device, LspdTint);
            Native.SetCurrentPedWeapon(ped, _device, true);

            _on = true;
            _aiming = false;
            Send("show", new { units = Settings.Metric ? "KM/H" : "MPH", anchor = HudAnchor.Minimap() });
            Ticks.Add(OnTick);
        }

        private bool IsDefaultWeapon => _device == (uint)Native.GetHashKey(RadarSettings.DefaultLidarWeapon);

        private static uint Weapon()
        {
            var configured = (uint)Native.GetHashKey(string.IsNullOrWhiteSpace(Settings.LidarWeapon) ? RadarSettings.DefaultLidarWeapon : Settings.LidarWeapon.Trim());
            return Native.IsWeaponValid(configured) ? configured : (uint)Native.GetHashKey(RadarSettings.DefaultLidarWeapon);
        }

        private void Stop()
        {
            if (!_on) return;
            _on = false;
            Ticks.Remove(OnTick);
            Send("hide", null);

            var ped = Game.PlayerPed;
            if (!ped.Exists()) return;

            if (_hadDevice)
            {
                if (IsDefaultWeapon) Native.SetPedWeaponTintIndex(ped.Handle, _device, _previousTint);
            }
            else Native.RemoveWeaponFromPed(ped.Handle, _device);
            var restore = _previousWeapon != _device && Native.HasPedGotWeapon(ped.Handle, _previousWeapon, 0) ? _previousWeapon : Unarmed;
            Native.SetCurrentPedWeapon(ped.Handle, restore, true);
        }

        private async Task OnTick()
        {
            if (!CanUse || (uint)Native.GetSelectedPedWeapon(Game.PlayerPed.Handle) != _device)
            {
                Stop();
                return;
            }

            Native.DisablePlayerFiring(Native.PlayerId(), true);
            Native.DisableControlAction(0, AttackControl, true);

            var aiming = Native.IsPlayerFreeAiming(Native.PlayerId());
            if (aiming) Native.HideHudComponentThisFrame(ReticleComponent);
            if (aiming != _aiming)
            {
                _aiming = aiming;
                Send("aim", new { aiming });
            }

            if (Native.IsDisabledControlJustPressed(0, AttackControl)) Measure();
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

            var distance = Vector3.Distance(Game.PlayerPed.Position, Native.GetEntityCoords(target.Value, false));
            var speed = Settings.ToDisplaySpeed(Native.GetEntitySpeed(target.Value));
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
            if (!Native.IsPlayerFreeAiming(Native.PlayerId()) || !Native.GetEntityPlayerIsFreeAimingAt(Native.PlayerId(), out entity) || entity == 0)
                return null;

            if (Native.IsEntityAVehicle(entity)) return entity;
            if (Native.IsEntityAPed(entity) && Native.IsPedInAnyVehicle(entity, false)) return Native.GetVehiclePedIsIn(entity, false);
            return null;
        }

        private static int? RaycastVehicle()
        {
            var origin = Native.GetGameplayCamCoord();
            var rotation = Native.GetGameplayCamRot(2);
            var pitch = rotation.X * Math.PI / 180.0;
            var yaw = rotation.Z * Math.PI / 180.0;
            var direction = new Vector3(
                (float)(-Math.Sin(yaw) * Math.Abs(Math.Cos(pitch))),
                (float)(Math.Cos(yaw) * Math.Abs(Math.Cos(pitch))),
                (float)Math.Sin(pitch));
            var end = origin + direction * Settings.LidarRange;

            var test = Native.StartExpensiveSynchronousShapeTestLosProbe(origin.X, origin.Y, origin.Z, end.X, end.Y, end.Z,
                VehicleShapeFlags, Game.PlayerPed.Handle, 7);

            Native.GetShapeTestResult(test, out var hit, out _, out _, out var entity);
            return hit != 0 && entity != 0 && Native.IsEntityAVehicle(entity) ? entity : null;
        }

        private static void Send(string type, object? payload) =>
            Native.SendNuiMessage(JsonConvert.SerializeObject(new { screen = "lidar", type, payload }));
    }
}

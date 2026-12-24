using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using FivePRS.Client.Gta;
using FivePRS.Core.Events;
using FivePRS.Core.Logging;

namespace FivePRS.Client.Arrest
{
    public enum ArrestState
    {
        None,
        Cuffed,
        Escorted
    }

    public static class ArrestManager
    {
        private static readonly Logger Log = Logger.For("Arrest");

        public const float CuffRangeM    = 2.5f;
        public const float EscortRangeM  = 5.0f;
        public const float BookRangeM    = 5.0f;

        private const int TurnMs = 1_000;

        private const string CuffAnimDict = "mp_arresting";
        private const string CuffAnimClip = "idle";
        private const string OfficerAnimDict = "mp_arresting";
        private const string OfficerAnimClip = "a_uncuff";

        private static readonly HashSet<int> _registeredSuspects = new();
        private static readonly int[] RearSeats = { (int)VehicleSeat.LeftRear, (int)VehicleSeat.RightRear };
        private static bool _cuffing;

        public static Ped?       CuffedPed  { get; private set; }
        public static ArrestState State     { get; private set; } = ArrestState.None;

        public static bool IsCuffed  => State == ArrestState.Cuffed;
        public static bool IsEscorted => State == ArrestState.Escorted;
        public static bool HasCustody => CuffedPed is not null;

        public static bool IsInCustody(Ped ped) => CuffedPed is not null && CuffedPed.Handle == ped.Handle;

        public static void RegisterSuspect(Ped ped)
        {
            if (ped?.Exists() == true)
                _registeredSuspects.Add(ped.Handle);
        }

        public static void UnregisterSuspect(Ped ped)
        {
            if (ped is not null)
                _registeredSuspects.Remove(ped.Handle);
        }

        public static async Task<bool> TryCuffNearestAsync()
        {
            if (HasCustody)
            {
                ClientBrain.ShowNotification("~r~Already have a suspect in custody.");
                return false;
            }

            if (_cuffing) return false;

            if (Game.PlayerPed.IsInVehicle())
            {
                ClientBrain.ShowNotification("~r~Get out of the vehicle to cuff a suspect.");
                return false;
            }

            var suspect = FindNearestRegisteredSuspect();
            if (suspect is null)
            {
                ClientBrain.ShowNotification(
                    $"~r~No suspect within {CuffRangeM}m.~w~ Get closer first.");
                return false;
            }

            await ExecuteCuffSequenceAsync(suspect);
            return true;
        }

        public static async Task CuffPedAsync(Ped suspect)
        {
            if (suspect is null || !suspect.Exists() || HasCustody || _cuffing) return;
            await ExecuteCuffSequenceAsync(suspect);
        }

        private static async Task ExecuteCuffSequenceAsync(Ped suspect)
        {
            _cuffing = true;
            try
            {
                await CuffSequenceAsync(suspect);
            }
            finally
            {
                _cuffing = false;
            }
        }

        private static async Task CuffSequenceAsync(Ped suspect)
        {
            var player = Game.PlayerPed;

            player.Task.TurnTo(suspect, TurnMs);
            suspect.Task.TurnTo(player, TurnMs);
            await API.Delay(400);
            player.Task.ClearAll();

            await LoadAnimDictAsync(OfficerAnimDict);
            await player.Task.PlayAnimation(OfficerAnimDict, OfficerAnimClip,
                blendInSpeed:  8f, blendOutSpeed: -8f,
                duration:      1_500,
                flags:         AnimationFlags.UpperBodyOnly | AnimationFlags.AllowRotation,
                playbackRate:  1f);

            suspect.Task.ClearAll();
            await ApplyCuffedAnimationAsync(suspect);

            await API.Delay(1_200);
            player.Task.ClearAnimation(OfficerAnimDict, OfficerAnimClip);

            suspect.IsPositionFrozen = false;
            suspect.BlockPermanentEvents = true;
            Native.SetPedFleeAttributes(suspect.Handle, 0, false);
            Native.SetPedCombatAttributes(suspect.Handle, 17, false);

            CuffedPed = suspect;
            State     = ArrestState.Cuffed;

            StartFollowTask(suspect);

            ClientBrain.ShowNotification(
                "~g~Suspect cuffed.");
            ClientBrain.ShowHelp($"{Binds.Uncuff} Release  {Binds.Escort} Place in vehicle", 6_000);

            ClientEvents.TriggerLocal(EventNames.LocalSuspectCuffed, suspect.Handle);

            Log.Debug($"Suspect {suspect.Handle} cuffed.");
        }

        public static void Uncuff()
        {
            if (CuffedPed is null) return;

            var suspect = CuffedPed;
            CuffedPed = null;
            State     = ArrestState.None;
            _registeredSuspects.Remove(suspect.Handle);

            if (!suspect.Exists()) return;

            Native.ClearPedTasksImmediately(suspect.Handle);
            suspect.BlockPermanentEvents = false;
            Native.SetPedFleeAttributes(suspect.Handle, 512, true);

            var handle = suspect.Handle;
            Native.SetEntityAsNoLongerNeeded(ref handle);

            ClientBrain.ShowNotification("~o~Suspect released.");
            ClientEvents.TriggerLocal(EventNames.LocalSuspectUncuffed, suspect.Handle);

            Log.Debug($"Suspect {suspect.Handle} released.");
        }

        public static async Task<bool> EscortToVehicleAsync(Vehicle vehicle)
        {
            if (!IsCuffed || CuffedPed is null)
            {
                ClientBrain.ShowNotification("~r~No suspect in custody.");
                return false;
            }

            if (vehicle is null || !vehicle.Exists())
            {
                ClientBrain.ShowNotification("~r~No vehicle to escort to.");
                return false;
            }

            var distToVehicle = Vector3.Distance(Game.PlayerPed.Position, vehicle.Position);
            if (distToVehicle > EscortRangeM)
            {
                ClientBrain.ShowNotification(
                    $"~r~Too far from vehicle~w~ ({distToVehicle:F0}m). " +
                    $"Get within ~w~{EscortRangeM}m~r~ first.");
                return false;
            }

            var seat = RearSeats.Where(s => Native.IsVehicleSeatFree(vehicle.Handle, s, false)).Cast<int?>().FirstOrDefault();
            if (seat is null)
            {
                ClientBrain.ShowNotification("~r~No free rear seat~w~ in this vehicle.");
                return false;
            }

            var suspect = CuffedPed;

            suspect.Task.ClearAll();
            Native.TaskWarpPedIntoVehicle(suspect.Handle, vehicle.Handle, seat.Value);
            await API.Delay(500);

            await ApplyCuffedAnimationAsync(suspect);

            State = ArrestState.Escorted;

            ClientBrain.ShowNotification("~g~Suspect secured in vehicle.");
            ClientBrain.ShowHelp($"Drive to a station. On foot beside the vehicle, press {Binds.Escort} to take the suspect out.", 6_000);
            ClientEvents.TriggerLocal(EventNames.LocalSuspectEscorted, suspect.Handle, vehicle.Handle);

            Log.Debug($"Suspect placed in vehicle {vehicle.Handle}.");
            return true;
        }

        public static async Task<bool> TakeOutOfVehicleAsync()
        {
            if (!IsEscorted || CuffedPed is null || !CuffedPed.Exists()) return false;

            var suspect = CuffedPed;
            var vehicle = suspect.CurrentVehicle;
            if (vehicle is null || !vehicle.Exists())
            {
                State = ArrestState.Cuffed;
                StartFollowTask(suspect);
                return true;
            }

            var distance = Vector3.Distance(Game.PlayerPed.Position, vehicle.Position);
            if (distance > EscortRangeM)
            {
                ClientBrain.ShowNotification($"~r~Too far from the vehicle~w~ ({distance:F0}m). Get within ~w~{EscortRangeM}m~r~ first.");
                return false;
            }

            suspect.Task.ClearAll();
            Native.TaskLeaveVehicle(suspect.Handle, vehicle.Handle, 0);
            for (var i = 0; i < 30 && suspect.Exists() && suspect.IsInVehicle(); i++)
                await API.Delay(100);

            if (suspect.Exists() && suspect.IsInVehicle())
                Native.TaskLeaveVehicle(suspect.Handle, vehicle.Handle, 16);

            await API.Delay(300);
            if (!suspect.Exists()) return false;

            State = ArrestState.Cuffed;
            await ApplyCuffedAnimationAsync(suspect);
            StartFollowTask(suspect);

            ClientBrain.ShowNotification("~g~Suspect out of the vehicle.");
            return true;
        }

        public static string? BookingProblem()
        {
            if (CuffedPed is null || !CuffedPed.Exists()) return "No suspect in custody";
            if (IsEscorted) return $"Take the suspect out of the vehicle ({Binds.Escort})";
            if (Vector3.Distance(Game.PlayerPed.Position, CuffedPed.Position) > BookRangeM) return "Bring the suspect closer";
            return null;
        }

        public static async Task<bool> BookAsync(string location)
        {
            var problem = BookingProblem();
            if (problem is not null)
            {
                ClientBrain.ShowNotification($"~r~{problem}.");
                return false;
            }

            var suspect = CuffedPed!;
            var handle  = suspect.Handle;

            CuffedPed = null;
            State     = ArrestState.None;
            _registeredSuspects.Remove(handle);

            Native.NetworkFadeOutEntity(handle, false, true);
            await API.Delay(1_000);
            if (suspect.Exists()) suspect.Delete();

            ClientBrain.ShowNotification($"~g~Suspect booked~w~ at {location}.");
            ClientEvents.TriggerLocal(EventNames.LocalSuspectBooked, handle, location);

            Log.Debug($"Suspect {handle} booked at {location}.");
            return true;
        }

        private static Ped? FindNearestRegisteredSuspect()
        {
            var playerPos  = Game.PlayerPed.Position;
            Ped? nearest   = null;
            var nearestDist = float.MaxValue;

            foreach (var handle in _registeredSuspects)
            {
                if (Entity.FromHandle(handle) is not Ped ped || !ped.Exists() || ped.IsDead)
                    continue;

                var dist = Vector3.Distance(playerPos, ped.Position);
                if (dist < CuffRangeM && dist < nearestDist)
                {
                    nearest     = ped;
                    nearestDist = dist;
                }
            }

            return nearest;
        }

        internal static void StartFollowTask(Ped suspect)
        {
            if (suspect is null || !suspect.Exists()) return;

            Native.TaskFollowToOffsetOfEntity(
                suspect.Handle,
                Game.PlayerPed.Handle,
                -0.5f, -0.6f, 0f,
                1.0f,
                -1,
                0.3f,
                true);
        }

        internal static async Task ApplyCuffedAnimationAsync(Ped suspect)
        {
            if (suspect is null || !suspect.Exists()) return;

            await LoadAnimDictAsync(CuffAnimDict);
            await suspect.Task.PlayAnimation(
                CuffAnimDict, CuffAnimClip,
                blendInSpeed:  8f,
                blendOutSpeed: -8f,
                duration:      -1,
                flags:         AnimationFlags.Loop | AnimationFlags.UpperBodyOnly | AnimationFlags.AllowRotation,
                playbackRate:  1f);
        }

        internal static void ClearCuffedState()
        {
            CuffedPed = null;
            State     = ArrestState.None;
            _registeredSuspects.Clear();
        }

        private static async Task LoadAnimDictAsync(string dict)
        {
            if (Native.HasAnimDictLoaded(dict)) return;
            Native.RequestAnimDict(dict);
            for (var i = 0; i < 100 && !Native.HasAnimDictLoaded(dict); i++)
                await API.Delay(50);
        }
    }
}

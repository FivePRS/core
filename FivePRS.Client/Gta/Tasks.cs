using System;
using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;

namespace FivePRS.Client.Gta
{
    public sealed class Tasks
    {
        private const int AnimDictTimeoutMs = 1_000;

        private readonly Ped _ped;

        internal Tasks(Ped ped) => _ped = ped;

        public void ClearAll() => Native.ClearPedTasks(_ped.Handle);

        public void ClearAnimation(string animSet, string animName) =>
            Native.StopAnimTask(_ped.Handle, animSet, animName, -4f);

        public void EnterVehicle(Vehicle vehicle, VehicleSeat seat = VehicleSeat.Any, int timeout = -1, float speed = 0f, int flag = 0) =>
            Native.TaskEnterVehicle(_ped.Handle, vehicle.Handle, timeout, (int)seat, speed, flag, null!);

        public void LeaveVehicle(LeaveVehicleFlags flags = LeaveVehicleFlags.None) =>
            Native.TaskLeaveAnyVehicle(_ped.Handle, 0, (int)flags);

        public void LeaveVehicle(Vehicle vehicle, LeaveVehicleFlags flags) =>
            Native.TaskLeaveVehicle(_ped.Handle, vehicle.Handle, (int)flags);

        public void LeaveVehicle(Vehicle vehicle, bool closeDoor) =>
            LeaveVehicle(vehicle, closeDoor ? LeaveVehicleFlags.None : LeaveVehicleFlags.LeaveDoorOpen);

        public void PlayAnimation(string animDict, string animName) =>
            _ = PlayAnimation(animDict, animName, 8f, -8f, -1, AnimationFlags.None, 0f);

        public void PlayAnimation(string animDict, string animName, float blendInSpeed, int duration, AnimationFlags flags) =>
            _ = PlayAnimation(animDict, animName, blendInSpeed, -8f, duration, flags, 0f);

        public void PlayAnimation(string animDict, string animName, float speed, int duration, float playbackRate) =>
            _ = PlayAnimation(animDict, animName, speed, -speed, duration, AnimationFlags.None, playbackRate);

        public async Task PlayAnimation(string animDict, string animName, float blendInSpeed, float blendOutSpeed, int duration, AnimationFlags flags, float playbackRate)
        {
            if (!Native.HasAnimDictLoaded(animDict))
                Native.RequestAnimDict(animDict);

            var end = DateTime.UtcNow.AddMilliseconds(AnimDictTimeoutMs);
            while (!Native.HasAnimDictLoaded(animDict))
            {
                await API.Delay(0);
                if (DateTime.UtcNow >= end) return;
            }

            Native.TaskPlayAnim(_ped.Handle, animDict, animName, blendInSpeed, blendOutSpeed, duration, (int)flags, playbackRate, false, 0, false);
        }

        public void StandStill(int duration) => Native.TaskStandStill(_ped.Handle, duration);

        public void TurnTo(Entity target, int duration = -1) =>
            Native.TaskTurnPedToFaceEntity(_ped.Handle, target.Handle, duration);

        public void TurnTo(Vector3 position, int duration = -1) =>
            Native.TaskTurnPedToFaceCoord(_ped.Handle, position.X, position.Y, position.Z, duration);

        public void WanderAround() => Native.TaskWanderStandard(_ped.Handle, 0f, 0);

        public void WanderAround(Vector3 position, float radius) =>
            Native.TaskWanderInArea(_ped.Handle, position.X, position.Y, position.Z, radius, 0f, 0f);
    }
}

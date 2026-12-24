using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Core.Events;

namespace FivePRS.Client.Arrest
{
    public class ArrestTick : IScript
    {
        private const int AnimCheckIntervalMs = 1_000;

        private const int FollowRecheckIntervalMs = 2_000;

        private const uint FollowTaskHash = 0x304AE42E;

        private const int TaskFinished = 7;

        private int _animTickCounter   = 0;
        private int _followTickCounter = 0;

        public ArrestTick()
        {
            Ticks.Add(OnTickAsync);
            API.OnEvent(EventNames.LocalDutyChanged, new System.Action<bool, int>((onDuty, _) =>
            {
                if (!onDuty && ArrestManager.HasCustody) ArrestManager.Uncuff();
            }));
        }

        private async Task OnTickAsync()
        {
            if (ArrestManager.CuffedPed is null)
            {
                await API.Delay(1_000);
                return;
            }

            var suspect = ArrestManager.CuffedPed;

            if (!suspect.Exists() || suspect.IsDead)
            {
                ArrestManager.ClearCuffedState();
                await API.Delay(500);
                return;
            }

            if (ArrestManager.IsEscorted)
            {
                await API.Delay(500);
                return;
            }

            _animTickCounter += 50;
            if (_animTickCounter >= AnimCheckIntervalMs)
            {
                _animTickCounter = 0;

                bool isPlayingCuffAnim = Native.IsEntityPlayingAnim(
                    suspect.Handle,
                    "mp_arresting",
                    "idle",
                    3);

                if (!isPlayingCuffAnim)
                {
                    _ = ArrestManager.ApplyCuffedAnimationAsync(suspect);
                }
            }

            _followTickCounter += 50;
            if (_followTickCounter >= FollowRecheckIntervalMs)
            {
                _followTickCounter = 0;

                if (Native.GetScriptTaskStatus(suspect.Handle, FollowTaskHash) == TaskFinished)
                    ArrestManager.StartFollowTask(suspect);
            }

            await API.Delay(50);
        }
    }
}

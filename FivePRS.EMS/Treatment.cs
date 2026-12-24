using System;
using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using FivePRS.Client;
using FivePRS.Client.Gta;

namespace FivePRS.EMS
{
    public static class Treatment
    {
        private const string MedicDict = "amb@medic@standing@tendtodead@idle_a";
        private const string MedicClip = "idle_a";
        private const float AbortRange = 3.5f;

        public static async Task<bool> RunAsync(Func<Vector3?> patientPosition, int durationMs, string label)
        {
            var medic = Game.PlayerPed;
            await Animations.PlayAsync(medic, MedicDict, MedicClip);

            var started = Native.GetGameTimer();
            try
            {
                while (Native.GetGameTimer() - started < durationMs)
                {
                    var position = patientPosition();
                    if (position is null || Vector3.Distance(medic.Position, position.Value) > AbortRange)
                    {
                        ClientBrain.ShowNotification("Treatment interrupted.", "~b~EMS");
                        return false;
                    }

                    ClientBrain.ShowHelp($"{label}… ~g~{(Native.GetGameTimer() - started) * 100 / durationMs}%", 300);
                    await API.Delay(250);
                }

                return true;
            }
            finally
            {
                medic.Task.ClearAnimation(MedicDict, MedicClip);
            }
        }
    }

    public static class Animations
    {
        public static async Task PlayAsync(Ped ped, string dict, string clip)
        {
            Native.RequestAnimDict(dict);
            for (var i = 0; i < 100 && !Native.HasAnimDictLoaded(dict); i++)
                await API.Delay(50);

            if (ped.Exists())
                await ped.Task.PlayAnimation(dict, clip, 8f, -8f, -1, AnimationFlags.Loop, 0f);
        }
    }
}

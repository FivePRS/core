using System;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client.Gta;
using FivePRS.Core.Config;

namespace FivePRS.Client
{
    public class GameWorld : IScript
    {
        private const int DefaultMaxWantedLevel = 5;
        private const int DispatchServiceCount = 15;
        private const int CheckIntervalMs = 1_000;

        public GameWorld()
        {
            API.OnEvent("onClientResourceStop", new Action<string>(name =>
            {
                if (name == Native.GetCurrentResourceName()) Restore();
            }));

            Ticks.Add(OnTickAsync);
        }

        private static WorldSettings Settings => ConfigManager.Settings.World;

        private async Task OnTickAsync()
        {
            var settings = Settings;
            var player   = Native.PlayerId();

            if (settings.DisableWantedLevel)
            {
                Native.SetMaxWantedLevel(0);
                if (Native.GetPlayerWantedLevel(player) > 0)
                {
                    Native.ClearPlayerWantedLevel(player);
                    Native.SetPlayerWantedLevelNow(player, false);
                }
            }

            if (settings.DisableDispatchServices)
            {
                for (var service = 1; service <= DispatchServiceCount; service++)
                    Native.EnableDispatchService(service, false);
            }

            if (settings.DisableRandomCops)
            {
                Native.SetCreateRandomCops(false);
                Native.SetCreateRandomCopsNotOnScenarios(false);
                Native.SetCreateRandomCopsOnScenarios(false);
            }

            await API.Delay(CheckIntervalMs);
        }

        private static void Restore()
        {
            var settings = Settings;

            if (settings.DisableWantedLevel) Native.SetMaxWantedLevel(DefaultMaxWantedLevel);

            if (settings.DisableDispatchServices)
            {
                for (var service = 1; service <= DispatchServiceCount; service++)
                    Native.EnableDispatchService(service, true);
            }

            if (settings.DisableRandomCops)
            {
                Native.SetCreateRandomCops(true);
                Native.SetCreateRandomCopsNotOnScenarios(true);
                Native.SetCreateRandomCopsOnScenarios(true);
            }
        }
    }
}

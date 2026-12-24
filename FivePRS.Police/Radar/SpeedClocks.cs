using CitizenFX.FiveM.Client;
using FivePRS.Client;
using FivePRS.Client.Gta;
using FivePRS.Core.Config;
using FivePRS.Core.Events;
using FivePRS.Core.Police;
using Newtonsoft.Json;

namespace FivePRS.Police.Radar
{
    internal static class SpeedClocks
    {
        public static void Record(SpeedClockSource source, int speed, int? fast, int? distance, int vehicle)
        {
            string? plate = null, model = null;
            if (vehicle != 0 && Native.DoesEntityExist(vehicle) && Native.IsEntityAVehicle(vehicle))
            {
                var target = new Vehicle(vehicle);
                plate = StreetIdentity.PlateOf(target);
                model = StreetIdentity.VehicleName(target);
            }

            var clock = new SpeedClock
            {
                Source   = source,
                Speed    = speed,
                Fast     = fast,
                Units    = ConfigManager.Settings.Radar.Metric ? "kmh" : "mph",
                Distance = distance,
                Plate    = plate,
                Model    = model,
                Location = Reports.Describe(Game.PlayerPed.Position),
            };
            ClientEvents.TriggerServer(EventNames.ServerSpeedClock, JsonConvert.SerializeObject(clock));
        }
    }
}

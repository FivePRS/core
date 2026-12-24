using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client.Gta;
using FivePRS.Core.Logging;
using Newtonsoft.Json;

namespace FivePRS.Client
{
    public class CoordsCommand : IScript
    {
        private static readonly Logger Log = Logger.For("Coords");

        private static readonly string[] PointNames = { "Armory", "Locker", "Garage", "Parking" };

        public CoordsCommand()
        {
            CommandRegistry.Register("fprs_coords", new Action<int, List<object>, string>((_, args, __) => OnCommand(args)), false);
        }

        private static void OnCommand(List<object> args)
        {
            var point     = args.Count == 1 ? args[0]?.ToString()?.Trim() : null;
            var pointName = PointNames.FirstOrDefault(p => string.Equals(p, point, StringComparison.OrdinalIgnoreCase));
            if (args.Count > 1 || (point is not null && pointName is null))
            {
                ClientBrain.ShowNotification($"~r~Usage: ~w~/fprs_coords [{string.Join("|", PointNames).ToLowerInvariant()}]");
                return;
            }

            Capture(pointName);
        }

        private static void Capture(string? pointName)
        {

            var ped       = Game.PlayerPed;
            var vehicle   = ped.CurrentVehicle;
            var inVehicle = vehicle is not null && vehicle.Exists();
            var entity    = inVehicle ? (Entity)vehicle! : ped;

            var x = Format(entity.Position.X);
            var y = Format(entity.Position.Y);
            var z = Format(entity.Position.Z);
            var h = Format(entity.Heading);

            string label, text;
            if (inVehicle || pointName == "Parking")
            {
                label = "Parking spot";
                text  = $"[{x}, {y}, {z}, {h}]";
            }
            else if (pointName is not null)
            {
                label = $"{pointName} point";
                text  = $"\"{pointName.ToLowerInvariant()}\": [{x}, {y}, {z}]";
            }
            else
            {
                label = "Duty point";
                text  = $"\"dutyPoint\": [{x}, {y}, {z}], \"heading\": {h}";
            }

            Log.Info($"{label}: {text}");
            Native.SendNuiMessage(JsonConvert.SerializeObject(new { screen = "clipboard", type = "copy", payload = text }));
            ClientBrain.ShowNotification($"~b~{label}~w~ copied to clipboard~n~{x}, {y}, {z}~n~Heading {h}", "Coordinates");
        }

        private static string Format(float value) =>
            Math.Round(value, 2).ToString("0.0#", CultureInfo.InvariantCulture);
    }
}

using System.Numerics;
using CitizenFX.FiveM.Client;
using FivePRS.Core.Civilian;
using FivePRS.Core.Events;
using Newtonsoft.Json;

namespace FivePRS.Client
{
    public static class Reports
    {
        public static void Draft(ReportDraft draft) =>
            ClientEvents.TriggerServer(EventNames.ServerReportDraft, JsonConvert.SerializeObject(draft));

        public static string Describe(Vector3 position)
        {
            Native.GetStreetNameAtCoord(position.X, position.Y, position.Z, out var street, out _);

            var road = Native.GetStreetNameFromHashKey(unchecked((uint)street));
            var zone = Native.GetLabelText(Native.GetNameOfZone(position.X, position.Y, position.Z));
            if (string.IsNullOrEmpty(zone) || zone == "NULL") return road;
            return string.IsNullOrEmpty(road) ? zone : $"{road}, {zone}";
        }
    }
}

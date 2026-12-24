using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using MessagePack;

namespace FivePRS.Client.Gta
{
    public static class World
    {
        private const int ModelTimeoutMs = 1_000;
        private const int NetworkedPedType = 26;
        private const float NodeZMeasureMult = 3f;

        public static TimeSpan CurrentDayTime =>
            new(Native.GetClockHours(), Native.GetClockMinutes(), Native.GetClockSeconds());

        public static Blip CreateBlip(Vector3 position) =>
            new(Native.AddBlipForCoord(position.X, position.Y, position.Z));

        public static Blip CreateBlip(Vector3 position, float radius) =>
            new(Native.AddBlipForRadius(position.X, position.Y, position.Z, radius));

        public static async Task<Ped?> CreatePed(Model model, Vector3 position, float heading = 0f)
        {
            if (!model.IsPed || !await model.Request(ModelTimeoutMs)) return null;
            return new Ped(Native.CreatePed(NetworkedPedType, (uint)model, position.X, position.Y, position.Z, heading, true, false));
        }

        public static async Task<Vehicle?> CreateVehicle(Model model, Vector3 position, float heading = 0f)
        {
            if (!model.IsVehicle || !await model.Request(ModelTimeoutMs)) return null;
            return new Vehicle(Native.CreateVehicle((uint)model, position.X, position.Y, position.Z, heading, true, false, false));
        }

        public static Blip[] GetAllBlips()
        {
            var blips = new List<Blip>();
            foreach (BlipSprite sprite in Enum.GetValues(typeof(BlipSprite)))
            {
                for (var handle = Native.GetFirstBlipInfoId((int)sprite); Native.DoesBlipExist(handle); handle = Native.GetNextBlipInfoId((int)sprite))
                    blips.Add(new Blip(handle));
            }

            return blips.ToArray();
        }

        public static Ped[] GetAllPeds() => Array.ConvertAll(GamePool("CPed"), handle => new Ped(handle));

        public static Vehicle[] GetAllVehicles() => Array.ConvertAll(GamePool("CVehicle"), handle => new Vehicle(handle));

        private static int[] GamePool(string pool)
        {
            var data = Native.GetGamePool(pool);
            return data is null || data.Length == 0 ? Array.Empty<int>() : MessagePackSerializer.Deserialize<int[]>(data);
        }

        public static Vector3 GetNextPositionOnStreet(Vector3 position, bool unoccupied = false)
        {
            var found = Vector3.Zero;
            if (unoccupied)
            {
                for (var node = 1; node < 40; node++)
                {
                    Native.GetNthClosestVehicleNode(position.X, position.Y, position.Z, node, out found, 1, NodeZMeasureMult, 0f);
                    if (!Native.IsPointObscuredByAMissionEntity(found.X, found.Y, found.Z, 5f, 5f, 5f, 0))
                        return found;
                }
            }
            else if (Native.GetNthClosestVehicleNode(position.X, position.Y, position.Z, 1, out found, 1, NodeZMeasureMult, 0f))
            {
                return found;
            }

            return Vector3.Zero;
        }

        public static Vector3 GetNextPositionOnSidewalk(Vector3 position)
        {
            var found = Vector3.Zero;
            if (Native.GetSafeCoordForPed(position.X, position.Y, position.Z, true, out found, 0)) return found;
            if (Native.GetSafeCoordForPed(position.X, position.Y, position.Z, false, out found, 0)) return found;
            return Vector3.Zero;
        }
    }
}

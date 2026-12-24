using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using FivePRS.Client.Gta;

namespace FivePRS.Client
{
    public static class Teleporter
    {
        private const int FadeMs = 400;
        private const int CollisionTimeoutMs = 5000;

        public static async Task ToAsync(Vector3 position, float heading)
        {
            var ped = Game.PlayerPed.Handle;

            Native.DoScreenFadeOut(FadeMs);
            await API.Delay(FadeMs);

            Native.RequestCollisionAtCoord(position.X, position.Y, position.Z);
            Native.SetEntityCoords(ped, position.X, position.Y, position.Z, false, false, false, false);
            Native.SetEntityHeading(ped, heading);

            var until = Native.GetGameTimer() + CollisionTimeoutMs;
            while (!Native.HasCollisionLoadedAroundEntity(ped) && Native.GetGameTimer() < until)
                await API.Delay(0);

            Native.DoScreenFadeIn(FadeMs);
        }
    }
}

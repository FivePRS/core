using System.Collections.Generic;
using System.Numerics;
using CitizenFX.FiveM.Client;
using FivePRS.Client.Gta;

namespace FivePRS.Fire
{
    public sealed class FireScene
    {
        private const int MaxSpread = 25;

        private readonly List<int> _fires = new();
        private int _quietChecks;

        public FireScene(Vector3 center, float radius)
        {
            Center = center;
            Radius = radius;
        }

        public Vector3 Center { get; }

        public float Radius { get; }

        public bool Ignited => _fires.Count > 0;

        public void Ignite(Vector3 position, bool gas = false) =>
            _fires.Add(Native.StartScriptFire(position.X, position.Y, position.Z, MaxSpread, gas));

        public int ActiveFires => Native.GetNumberOfFiresInRange(Center.X, Center.Y, Center.Z, Radius);

        public bool IsOut(Entity? burning = null)
        {
            var quiet = ActiveFires == 0 && (burning is null || !burning.Exists() || !Native.IsEntityOnFire(burning.Handle));
            _quietChecks = quiet ? _quietChecks + 1 : 0;
            return _quietChecks >= 3;
        }

        public void Extinguish()
        {
            foreach (var fire in _fires)
                Native.RemoveScriptFire(fire);
            _fires.Clear();
            Native.StopFireInRange(Center.X, Center.Y, Center.Z, Radius);
        }

        public static bool TryGround(float x, float y, float nearZ, out Vector3 ground)
        {
            var found = Native.GetGroundZFor_3dCoord(x, y, nearZ + 50f, out var z, false, false);
            ground = new Vector3(x, y, z);

            return found && !Native.GetWaterHeight(x, y, z, out _);
        }
    }
}

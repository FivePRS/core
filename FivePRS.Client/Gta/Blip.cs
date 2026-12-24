using System;
using System.Numerics;
using CitizenFX.FiveM.Client;

namespace FivePRS.Client.Gta
{
    public sealed class Blip : IEquatable<Blip>
    {
        public Blip(int handle) => Handle = handle;

        public int Handle { get; private set; }

        public bool Exists() => Native.DoesBlipExist(Handle);

        public void Delete()
        {
            var handle = Handle;
            Native.RemoveBlip(ref handle);
            Handle = handle;
        }

        public Vector3 Position
        {
            get => Native.GetBlipInfoIdCoord(Handle);
            set => Native.SetBlipCoords(Handle, value.X, value.Y, value.Z);
        }

        public BlipSprite Sprite
        {
            get => (BlipSprite)Native.GetBlipSprite(Handle);
            set => Native.SetBlipSprite(Handle, (int)value);
        }

        public BlipColor Color
        {
            get => (BlipColor)Native.GetBlipColour(Handle);
            set => Native.SetBlipColour(Handle, (int)value);
        }

        public int Alpha
        {
            get => Native.GetBlipAlpha(Handle);
            set => Native.SetBlipAlpha(Handle, value);
        }

        public bool IsFlashing
        {
            get => Native.IsBlipFlashing(Handle);
            set => Native.SetBlipFlashes(Handle, value);
        }

        public float Scale
        {
            set => Native.SetBlipScale(Handle, value);
        }

        public bool ShowRoute
        {
            set => Native.SetBlipRoute(Handle, value);
        }

        public bool IsShortRange
        {
            set => Native.SetBlipAsShortRange(Handle, value);
        }

        public string Name
        {
            set
            {
                Native.BeginTextCommandSetBlipName("STRING");
                Native.AddTextComponentSubstringPlayerName(value);
                Native.EndTextCommandSetBlipName(Handle);
            }
        }

        public bool Equals(Blip? other) => other is not null && Handle == other.Handle;

        public override bool Equals(object? obj) => obj is Blip blip && Equals(blip);

        public override int GetHashCode() => Handle.GetHashCode();

        public static bool operator ==(Blip? left, Blip? right) => left is null ? right is null : left.Equals(right);

        public static bool operator !=(Blip? left, Blip? right) => !(left == right);
    }
}

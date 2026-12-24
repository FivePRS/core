using System;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;

namespace FivePRS.Client.Gta
{
    public struct Model : IEquatable<Model>
    {
        public Model(int hash) => Hash = hash;

        public Model(string name) : this(Native.GetHashKey(name))
        {
        }

        public int Hash { get; }

        private uint Key => unchecked((uint)Hash);

        public bool IsValid => Native.IsModelValid(Key);

        public bool IsInCdImage => Native.IsModelInCdimage(Key);

        public bool IsPed => Native.IsModelAPed(Key);

        public bool IsVehicle => Native.IsModelAVehicle(Key);

        public bool IsLoaded => Native.HasModelLoaded(Key);

        public void Request() => Native.RequestModel(Key);

        public async Task<bool> Request(int timeout)
        {
            if (!IsInCdImage || !IsValid) return false;

            Request();
            var end = timeout >= 0 ? DateTime.UtcNow.AddMilliseconds(timeout) : DateTime.MaxValue;
            while (!IsLoaded)
            {
                await API.Delay(0);
                if (DateTime.UtcNow >= end) return false;
            }

            return true;
        }

        public void MarkAsNoLongerNeeded() => Native.SetModelAsNoLongerNeeded(Key);

        public bool Equals(Model other) => Hash == other.Hash;

        public override bool Equals(object? obj) => obj is Model model && Equals(model);

        public override int GetHashCode() => Hash;

        public override string ToString() => "0x" + Key.ToString("X");

        public static bool operator ==(Model left, Model right) => left.Equals(right);

        public static bool operator !=(Model left, Model right) => !left.Equals(right);

        public static implicit operator Model(int hash) => new(hash);

        public static implicit operator Model(string name) => new(name);

        public static implicit operator int(Model model) => model.Hash;

        public static implicit operator uint(Model model) => model.Key;
    }
}

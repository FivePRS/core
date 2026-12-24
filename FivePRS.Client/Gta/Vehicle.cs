using CitizenFX.FiveM.Client;

namespace FivePRS.Client.Gta
{
    public sealed class Vehicle : Entity
    {
        public Vehicle(int handle) : base(handle)
        {
        }

        protected override StateBag Bag => API.Vehicles.GetOrCreate(Handle)!.State;

        public bool IsEngineRunning
        {
            get => Native.GetIsVehicleEngineRunning(Handle);
            set => Native.SetVehicleEngineOn(Handle, value, true, true);
        }

        public Ped? Driver => GetPedOnSeat(VehicleSeat.Driver);

        public Ped? GetPedOnSeat(VehicleSeat seat)
        {
            var ped = new Ped(Native.GetPedInVehicleSeat(Handle, (int)seat, false));
            return ped.Exists() ? ped : null;
        }

        public float FuelLevel
        {
            set => Native.SetVehicleFuelLevel(Handle, value);
        }

        public void Repair() => Native.SetVehicleFixed(Handle);
    }

    public sealed class Prop : Entity
    {
        public Prop(int handle) : base(handle)
        {
        }

        protected override StateBag Bag => API.Props.GetOrCreate(Handle)!.State;
    }
}

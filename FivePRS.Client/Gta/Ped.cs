using CitizenFX.FiveM.Client;

namespace FivePRS.Client.Gta
{
    public sealed class Ped : Entity
    {
        private Tasks? _tasks;

        public Ped(int handle) : base(handle)
        {
        }

        public Tasks Task => _tasks ??= new Tasks(this);

        protected override StateBag Bag => API.Peds.GetOrCreate(Handle)!.State;

        public bool IsPlayer => Native.IsPedAPlayer(Handle);

        public bool IsInVehicle() => Native.IsPedInAnyVehicle(Handle, false);

        public bool IsInVehicle(Vehicle vehicle) => Native.IsPedInVehicle(Handle, vehicle.Handle, false);

        public Vehicle? CurrentVehicle
        {
            get
            {
                var vehicle = new Vehicle(Native.GetVehiclePedIsIn(Handle, false));
                return vehicle.Exists() ? vehicle : null;
            }
        }

        public bool BlockPermanentEvents
        {
            set => Native.SetBlockingOfNonTemporaryEvents(Handle, value);
        }
    }
}

using System;
using System.Linq;
using System.Numerics;
using CitizenFX.FiveM.Client;

namespace FivePRS.Client.Gta
{
    public abstract class Entity : IEquatable<Entity>
    {
        private StateBagView? _state;

        protected Entity(int handle) => Handle = handle;

        public int Handle { get; protected set; }

        public bool Exists() => Native.DoesEntityExist(Handle);

        public Vector3 Position
        {
            get => Native.GetEntityCoords(Handle, false);
            set => Native.SetEntityCoords(Handle, value.X, value.Y, value.Z, false, false, false, true);
        }

        public float Heading
        {
            get => Native.GetEntityHeading(Handle);
            set => Native.SetEntityHeading(Handle, value);
        }

        public bool IsDead => Native.IsEntityDead(Handle, false);

        public bool IsPositionFrozen
        {
            get => Native.IsEntityPositionFrozen(Handle);
            set => Native.FreezeEntityPosition(Handle, value);
        }

        public float Speed => Native.GetEntitySpeed(Handle);

        public int Health
        {
            get => Native.GetEntityHealth(Handle);
            set => Native.SetEntityHealth(Handle, value, 0, 0);
        }

        public bool IsInvincible
        {
            set => Native.SetEntityInvincible(Handle, value, false);
        }

        public Vector3 ForwardVector => Native.GetEntityForwardVector(Handle);

        public Vector3 RightVector
        {
            get
            {
                Native.GetEntityMatrix(Handle, out _, out var right, out _, out _);
                return right;
            }
        }

        public Model Model => new((int)Native.GetEntityModel(Handle));

        public Vector3 Velocity => Native.GetEntityVelocity(Handle);

        public StateBagView State => _state ??= new StateBagView(() => Bag);

        protected abstract StateBag Bag { get; }

        public Blip[] AttachedBlips => World.GetAllBlips().Where(blip => Native.GetBlipInfoIdEntityIndex(blip.Handle) == Handle).ToArray();

        public Blip AttachBlip() => new(Native.AddBlipForEntity(Handle));

        public void Delete()
        {
            var handle = Handle;
            Native.SetEntityAsMissionEntity(handle, false, true);
            Native.DeleteEntity(ref handle);
            Handle = handle;
        }

        public void MarkAsNoLongerNeeded()
        {
            var handle = Handle;
            Native.SetEntityAsNoLongerNeeded(ref handle);
        }

        public static Entity? FromHandle(int handle) => Native.GetEntityType(handle) switch
        {
            1 => new Ped(handle),
            2 => new Vehicle(handle),
            3 => new Prop(handle),
            _ => null,
        };

        public bool Equals(Entity? other) => other is not null && Handle == other.Handle;

        public override bool Equals(object? obj) => obj is Entity entity && Equals(entity);

        public override int GetHashCode() => Handle.GetHashCode();

        public static bool operator ==(Entity? left, Entity? right) => left is null ? right is null : left.Equals(right);

        public static bool operator !=(Entity? left, Entity? right) => !(left == right);
    }
}

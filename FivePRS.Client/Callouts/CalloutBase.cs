using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CitizenFX.Core;
using CitizenFX.Core.Native;
using FivePRS.Client.Arrest;
using FivePRS.Client.Tasks;
using FivePRS.Core.Config;
using FivePRS.Core.Jurisdiction;
using FivePRS.Core.Logging;
using FivePRS.Core.Models;

namespace FivePRS.Client.Callouts
{
    public abstract class CalloutBase
    {
        private Logger? _log;

        protected Logger Log => _log ??= Logger.For(GetType().Name);

        public CalloutData Data { get; internal set; } = new();

        public CalloutState State { get; private set; } = CalloutState.Idle;

        internal event Action<CalloutBase, CalloutResult>? Ended;

        private readonly List<Entity> _trackedEntities = new();
        private readonly List<Blip>   _trackedBlips    = new();

        protected Ped? TrackEntity(Ped? ped)
        {
            Track(ped);
            return ped;
        }

        protected Vehicle? TrackEntity(Vehicle? vehicle)
        {
            Track(vehicle);
            return vehicle;
        }

        protected Prop? TrackEntity(Prop? prop)
        {
            Track(prop);
            return prop;
        }

        private void Track(Entity? entity)
        {
            if (entity is not null)
                _trackedEntities.Add(entity);
        }

        protected Blip TrackBlip(Blip blip)
        {
            if (blip is null) throw new ArgumentNullException(nameof(blip));
            _trackedBlips.Add(blip);
            return blip;
        }

        public abstract Task OnCalloutAccepted(CancellationToken ct);

        public virtual void OnUpdate() { }

        public virtual void OnCalloutDeclined() { }

        public virtual void OnCalloutFailed() { }

        protected virtual void OnCleanup() { }

        public virtual Vector3 GetDispatchLocation() =>
            new(Data.LocationX, Data.LocationY, Data.LocationZ);

        public virtual bool CanBeDispatched() => true;

        protected void CalloutCompleted()
        {
            if (State != CalloutState.Active) return;
            State = CalloutState.Completed;
            Ended?.Invoke(this, CalloutResult.Completed);
        }

        protected void CalloutFailed()
        {
            if (State != CalloutState.Active) return;
            State = CalloutState.Failed;
            Ended?.Invoke(this, CalloutResult.Failed);
        }

        protected static Vector3 PickLocation(IReadOnlyList<Vector3> locations, Random rng)
        {
            var map    = ConfigManager.Territories;
            var player = ClientBrain.LocalPlayerData;
            var agency = map.ResolveAgency(player.Department, player.Agency);

            var local = locations
                .Where(l => TerritoryMap.IsInJurisdiction(agency, map.Resolve(l.X, l.Y)?.Id))
                .ToList();

            var pool = local.Count > 0 ? local : locations;
            return pool[rng.Next(pool.Count)];
        }

        public const float SpawnDistance = 150f;

        public const float SightDistance = 40f;

        public const float CloseDistance = 15f;

        protected static async Task WaitForArrivalAsync(Vector3 position, float distance, CancellationToken ct)
        {
            while (Vector3.Distance(Game.PlayerPed.Position, position) > distance)
                await Timing.WaitAsync(500, ct);
        }

        protected static bool CanSee(Entity? target, float range = SightDistance)
        {
            if (target is null || !target.Exists()) return false;

            var distance = Vector3.Distance(Game.PlayerPed.Position, target.Position);
            return distance <= range && API.HasEntityClearLosToEntity(Game.PlayerPed.Handle, target.Handle, 17);
        }

        protected static async Task<bool> WaitUntilWitnessedAsync(Entity target, CancellationToken ct,
            float sightRange = SightDistance, float closeRange = CloseDistance)
        {
            while (true)
            {
                if (!target.Exists()) return false;
                if (target is Ped ped && ped.IsDead) return false;

                var distance = Vector3.Distance(Game.PlayerPed.Position, target.Position);
                if (distance <= closeRange || CanSee(target, sightRange)) return true;

                await Timing.WaitAsync(250, ct);
            }
        }

        protected async Task WaitForArrestAsync(Ped suspect, CancellationToken ct, string? prompt = null)
        {
            const int PollMs = 250;
            var help = prompt ?? $"Press {Binds.Cuff} to arrest the suspect";

            ArrestManager.RegisterSuspect(suspect);

            while (true)
            {
                if (ArrestManager.IsInCustody(suspect))
                {
                    ClientBrain.ShowNotification("~g~Suspect in custody~w~ | Callout complete.");
                    CalloutCompleted();
                    return;
                }

                if (!suspect.Exists() || suspect.IsDead)
                {
                    ClientBrain.ShowNotification("~g~Suspect down~w~ | Callout complete.");
                    CalloutCompleted();
                    return;
                }

                ClientBrain.ShowHelp(help, PollMs + 50);
                await Timing.WaitAsync(PollMs, ct);
            }
        }

        protected async Task FootPursuitAsync(Ped suspect, float catchDistM, float escapeDistM, CancellationToken ct)
        {
            const int PollMs = 400;

            suspect.BlockPermanentEvents = true;
            API.SetPedFleeAttributes(suspect.Handle, 0, false);
            API.SetPedCombatAttributes(suspect.Handle, 17, true);
            await TaskManager.AssignTaskAsync(suspect, PedTaskType.FleeFromPlayer);
            using var pace = new FootPursuitPace(suspect);

            ClientBrain.ShowNotification("~r~Suspect fleeing on foot~w~ | Pursue and arrest!");

            while (true)
            {
                await Timing.WaitAsync(PollMs, ct);

                if (ArrestManager.IsInCustody(suspect))
                {
                    pace.Dispose();
                    ClientBrain.ShowNotification("~g~Suspect in custody~w~ | Callout complete.");
                    CalloutCompleted();
                    return;
                }

                if (!suspect.Exists() || suspect.IsDead)
                {
                    pace.Dispose();
                    ClientBrain.ShowNotification("~g~Suspect down~w~ | Callout complete.");
                    CalloutCompleted();
                    return;
                }

                var dist = Vector3.Distance(Game.PlayerPed.Position, suspect.Position);

                var cornered = dist <= catchDistM;
                var exhausted = !cornered && pace.Update();
                if (cornered || exhausted)
                {
                    pace.Dispose();
                    await TaskManager.AssignTaskAsync(suspect, PedTaskType.PutHandsUp);
                    var status = exhausted ? "Suspect exhausted" : "Suspect cornered";
                    ClientBrain.ShowNotification($"~g~{status}~w~ | Move in and arrest them.");
                    await WaitForArrestAsync(suspect, ct);
                    return;
                }

                if (dist > escapeDistM)
                {
                    pace.Dispose();
                    ClientBrain.ShowNotification("~r~Suspect escaped~w~ | Callout failed.");
                    CalloutFailed();
                    return;
                }

                if (dist < 80f)
                    ClientBrain.ShowHelp($"~r~Suspect on foot~w~ ~y~{dist:F0}m~w~ away", PollMs + 50);
            }
        }

        internal void SetState(CalloutState state) => State = state;

        internal void RaiseEnded(CalloutResult result) => Ended?.Invoke(this, result);

        internal void Cleanup(bool releaseToWorld = false)
        {
            try
            {
                OnCleanup();
            }
            catch (Exception ex)
            {
                Log.Warn("Scene cleanup failed", ex);
            }

            foreach (var entity in _trackedEntities)
            {
                try
                {
                    if (!entity.Exists()) continue;

                    if (entity is Ped ped)
                    {
                        if (ArrestManager.IsInCustody(ped)) continue;
                        ArrestManager.UnregisterSuspect(ped);
                    }

                    if (releaseToWorld)
                    {
                        if (entity is Ped released && !released.IsDead)
                        {
                            released.BlockPermanentEvents = false;
                            if (!released.IsInVehicle()) API.ClearPedTasks(released.Handle);
                        }

                        var handle = entity.Handle;
                        API.SetEntityAsNoLongerNeeded(ref handle);
                    }
                    else
                    {
                        entity.Delete();
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("Entity cleanup failed", ex);
                }
            }
            _trackedEntities.Clear();

            foreach (var blip in _trackedBlips)
            {
                try { blip.Delete(); }
                catch (Exception ex) { Log.Warn("Blip cleanup failed", ex); }
            }
            _trackedBlips.Clear();
        }
    }
}

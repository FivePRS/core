using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared;

namespace FivePRS.Client
{
    public static class Ticks
    {
        private static readonly Dictionary<Delegate, TickManager.EveryTick> Active = new();

        public static void Add(Func<Task> tick)
        {
            if (Active.ContainsKey(tick)) return;
            Active[tick] = API.EveryTick(tick);
        }

        public static void Remove(Func<Task> tick)
        {
            if (Active.TryGetValue(tick, out var handle))
            {
                Active.Remove(tick);
                handle.Cancel();
            }
        }
    }
}

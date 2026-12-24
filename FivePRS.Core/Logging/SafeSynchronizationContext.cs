using System;
using System.Threading;

namespace FivePRS.Core.Logging
{
    public sealed class SafeSynchronizationContext : SynchronizationContext
    {
        private static readonly Logger Log = Logger.For("Runtime");

        private readonly SynchronizationContext _inner;

        private SafeSynchronizationContext(SynchronizationContext inner) => _inner = inner;

        public static void Install()
        {
            var current = Current;
            if (current is null || current is SafeSynchronizationContext) return;
            SetSynchronizationContext(new SafeSynchronizationContext(current));
        }

        public override void Post(SendOrPostCallback callback, object? state) =>
            _inner.Post(Guard, new Work(callback, state));

        public override void Send(SendOrPostCallback callback, object? state) =>
            _inner.Send(Guard, new Work(callback, state));

        public override SynchronizationContext CreateCopy() => this;

        private static void Guard(object? state)
        {
            var work = (Work)state!;
            try
            {
                work.Callback(work.State);
            }
            catch (Exception ex)
            {
                Log.Error("Unhandled error in a script callback", ex);
            }
        }

        private sealed class Work
        {
            public Work(SendOrPostCallback callback, object? state)
            {
                Callback = callback;
                State = state;
            }

            public SendOrPostCallback Callback { get; }

            public object? State { get; }
        }
    }
}

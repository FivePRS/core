using System;
using System.Threading;
using FivePRS.Core.Logging;
using Xunit;

namespace FivePRS.Tests
{
    public class SafeSynchronizationContextTests
    {
        private sealed class InlineContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object? state) => d(state);
        }

        [Fact]
        public void Post_ContainsExceptionsThrownByInlineCallbacks()
        {
            var previous = SynchronizationContext.Current;
            try
            {
                SynchronizationContext.SetSynchronizationContext(new InlineContext());
                SafeSynchronizationContext.Install();

                var context = SynchronizationContext.Current!;
                var ran = false;

                Assert.IsType<SafeSynchronizationContext>(context);
                var thrown = Record.Exception(() => context.Post(_ => throw new InvalidOperationException("boom"), null));
                context.Post(_ => ran = true, null);

                Assert.Null(thrown);
                Assert.True(ran);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }
    }
}

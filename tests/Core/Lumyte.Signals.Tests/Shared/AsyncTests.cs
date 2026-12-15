namespace Lumyte.Signals.Tests;

/// <summary>Checks asynchronous conversion, latest-operation publication and owned cancellation.</summary>
public sealed partial class AsyncTests
{
    private sealed class SynchronousThreadScheduler : ISignalScheduler
    {
        internal int Deliveries { get; private set; }

        public void Schedule(Action work)
        {
            Deliveries++;
            Task delivery = Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            if (!delivery.Wait(TimeSpan.FromSeconds(2)))
            {
                throw new TimeoutException("Signal delivery was blocked by the graph lock.");
            }
        }
    }
}

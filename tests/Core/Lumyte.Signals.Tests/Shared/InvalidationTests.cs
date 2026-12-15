namespace Lumyte.Signals.Tests;

/// <summary>Exercises invalidation paths after replacing traversal allocations with mutation stamps.</summary>
public sealed partial class InvalidationTests
{
    private sealed class Scheduler : ISignalScheduler
    {
        private readonly Queue<Action> _work = new();

        public void Schedule(Action work) => _work.Enqueue(work);

        internal void Drain()
        {
            while (_work.TryDequeue(out Action? work))
            {
                work();
            }
        }
    }
}

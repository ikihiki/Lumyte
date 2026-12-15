namespace Lumyte.Signals.Tests;

/// <summary>Checks independent graph evaluation and observer lifetime without a host or pump.</summary>
public sealed partial class GraphTests
{
    private sealed class ManualScheduler : ISignalScheduler
    {
        internal Queue<Action> Work { get; } = [];

        public void Schedule(Action work) => Work.Enqueue(work);

        internal void Run()
        {
            while (Work.TryDequeue(out Action? work))
            {
                work();
            }
        }
    }
}

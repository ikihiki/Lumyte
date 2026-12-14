namespace Lumyte.Signals.Tests;

/// <summary>Checks context restoration and revision reduction for direct Action evaluation.</summary>
public sealed partial class DirectEvaluationTests
{
    private sealed class RejectingScheduler : ISignalScheduler
    {
        internal Exception Error { get; } = new ArithmeticException("scheduler rejection");

        internal int Calls { get; private set; }

        public void Schedule(Action work)
        {
            Calls++;
            throw Error;
        }
    }
}

namespace Lumyte.Signals.Tests;

/// <summary>Checks cached passive validation preserves freshness and retries failed evaluations.</summary>
public sealed partial class PassiveCacheTests
{
    private sealed class RecoverableComparer : IEqualityComparer<int>
    {
        internal bool Throw { get; set; }

        public bool Equals(int first, int second) => Throw ? throw new ArithmeticException() : first == second;

        public int GetHashCode(int value) => value;
    }
}

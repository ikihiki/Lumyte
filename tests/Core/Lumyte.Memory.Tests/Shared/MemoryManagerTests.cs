namespace Lumyte.Memory.Tests;

/// <summary>Tests memory ownership, budgets, reclamation and dependency injection.</summary>
public sealed partial class MemoryManagerTests
{
    private static readonly MemoryPoolId _cpu = new("cpu");

    private static MemoryManager CreateManager(ulong softLimit, ulong hardLimit)
        => new(new Dictionary<MemoryPoolId, MemoryBudget> { [_cpu] = new(softLimit, hardLimit) });

    private static MemoryRequest Request(ulong bytes) => new() { Pool = _cpu, Bytes = bytes, Purpose = MemoryPurpose.Resident };

    private sealed class DelegateReclaimer(Func<MemoryPoolId, ulong, CancellationToken, ValueTask<ulong>> callback) : IMemoryReclaimer
    {
        internal int Calls { get; private set; }

        public ValueTask<ulong> ReclaimAsync(MemoryPoolId pool, ulong targetBytes, CancellationToken cancellationToken = default)
        {
            Calls++;
            return callback(pool, targetBytes, cancellationToken);
        }
    }
}

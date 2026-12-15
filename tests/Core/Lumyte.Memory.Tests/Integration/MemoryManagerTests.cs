using Xunit;

namespace Lumyte.Memory.Tests;

/// <summary>Tests memory ownership, budgets, reclamation and dependency injection.</summary>
public sealed partial class MemoryManagerTests
{
    /// <summary>Concurrent reservations cannot consume the same remaining hard-limit capacity.</summary>
    /// <returns>Completion of all competing reservations.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ConcurrentReservationsShareOneBudgetAsync()
    {
        await using MemoryManager manager = CreateManager(100, 100);
        await using IMemoryScope scope = manager.CreateScope("parallel");
        Task<IMemoryReservation>[] attempts = Enumerable.Range(0, 8)
            .Select(_ => Task.Run(async () => await scope.ReserveAsync(Request(60))))
            .ToArray();
        await Task.WhenAll(attempts.Select(static async task =>
        {
            try
            {
                await task;
            }
            catch (MemoryBudgetExceededException)
            {
            }
        }));

        IMemoryReservation[] accepted = attempts.Where(static task => task.IsCompletedSuccessfully).Select(static task => task.Result).ToArray();
        Assert.Single(accepted);
        Assert.Equal(60UL, manager.GetSnapshot(_cpu).ReservedBytes);
        accepted[0].Dispose();
    }
}

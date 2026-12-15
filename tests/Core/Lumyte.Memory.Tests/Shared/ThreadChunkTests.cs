using System.Runtime.InteropServices;
using Xunit;

namespace Lumyte.Memory.Tests;

/// <summary>Tests thread-owned CPU chunks, shared ownership and concurrent returns.</summary>
public sealed partial class ThreadChunkTests
{
    private static readonly MemoryPoolId _cpu = new("cpu");

    private static MemoryManager CreateManager(ulong hardLimitBytes, int chunkSizeBytes)
        => new(new Dictionary<MemoryPoolId, MemoryBudget> { [_cpu] = new(hardLimitBytes, hardLimitBytes) }, chunkSizeBytes);

    private static IMemoryBuffer<T> Rent<T>(IMemoryScope scope, MemoryPoolId pool, int length)
        where T : unmanaged
    {
        ValueTask<IMemoryBuffer<T>> rental = scope.RentAsync<T>(pool, length, MemoryPurpose.Build);
        Assert.True(rental.IsCompleted);
        return rental.Result;
    }

    private static ArraySegment<T> Segment<T>(IMemoryBuffer<T> buffer)
        where T : unmanaged
    {
        Assert.True(MemoryMarshal.TryGetArray<T>(buffer.Memory, out ArraySegment<T> segment));
        return segment;
    }

    private static Task RunOnThreadAsync(Action action) => StartThread(action).Completion;

    private static (Thread Thread, Task Completion) StartThread(Action action)
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
        return (thread, completion.Task);
    }
}

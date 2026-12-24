using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Tests bounded streaming, independent cursors and retryable session ownership.</summary>
public sealed partial class ResourceStreamTests
{
    [ThreadStatic]
    private static bool _readingAvailable;

    /// <summary>Each session has its own cursor and prefetching stops at the configured buffer bound.</summary>
    /// <returns>Completion of the independent-reader checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task IndependentSessionsHaveBoundedPrefetchAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings());
        await using ResourceStreamSession<int> first = await harness.OpenAsync();
        await using ResourceStreamSession<int> second = await harness.OpenAsync();
        Assert.Equal(2, harness.Settings.ReadersOpened);
        Assert.Equal(16, harness.Settings.ElementsRead);
        Assert.Equal(0UL, first.Position);
        Assert.Equal(0UL, second.Position);
        Assert.Equal(first.Revision, second.Revision);

        int[] values = new int[4];
        Assert.Equal(4, first.ReadAvailable(values));
        Assert.Equal(new[] { 0, 1, 2, 3 }, values);
        Assert.Equal(4UL, first.Position);
        Assert.Equal(0UL, second.Position);
        Assert.Equal(4, second.ReadAvailable(values));
        Assert.Equal(new[] { 0, 1, 2, 3 }, values);
        Assert.True(harness.Memory.GetSnapshot(_cpu).CommittedBytes > 0);
    }

    /// <summary>Reload changes new sessions while an existing reader keeps its old revision, input and cursor.</summary>
    /// <returns>Completion of the old and new streaming generation checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ReloadPreservesExistingSessionAndUpdatesNewSessionsAsync()
    {
        var settings = new StreamSettings();
        await using var harness = new StreamHarness(settings);
        await using ResourceStreamSession<int> original = await harness.OpenAsync();
        ulong originalRevision = original.Revision;
        int[] values = new int[4];
        Assert.Equal(4, original.ReadAvailable(values));
        Assert.Equal(new[] { 0, 1, 2, 3 }, values);

        settings.SourceVersion = 2;
        settings.BaseValue = 1000;
        ResourceReloadResult result = await harness.Manager.ReloadForTestAsync([_key.Address.Id]);
        Assert.Equal(ResourceReloadStatus.Published, result.Status);
        await using ResourceStreamSession<int> current = await harness.OpenAsync();
        Assert.NotEqual(originalRevision, current.Revision);
        Assert.Equal(originalRevision, original.Revision);
        Assert.Equal(4UL, original.Position);
        Assert.Equal(0UL, current.Position);
        Assert.Equal(4, current.ReadAvailable(values));
        Assert.Equal(new[] { 1000, 1001, 1002, 1003 }, values);

        int expected = 4;
        while (expected < 24)
        {
            int count = await original.ReadAsync(values);
            Assert.True(count > 0);
            for (int index = 0; index < count; index++)
            {
                Assert.Equal(expected++, values[index]);
            }
        }

        Assert.Equal(24UL, original.Position);
        Assert.Equal(4UL, current.Position);
        await harness.Manager.TrimAsync();
        Assert.Equal(0, settings.SnapshotsDisposed);
        await original.DisposeAsync();
        await harness.Manager.TrimAsync();
        Assert.Equal(1, settings.SnapshotsDisposed);
        Assert.Equal(4, await current.ReadAsync(values));
        Assert.Equal(new[] { 1004, 1005, 1006, 1007 }, values);
    }

    /// <summary>Short reads preserve ordering and distinguish buffered underflow from the end of input.</summary>
    /// <returns>Completion of the sequential-read checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ShortReadsAndEndOfStreamPreserveSequenceAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { Length = 11, ReadLimit = 3 });
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        var received = new List<int>();
        int[] block = new int[5];
        int count;
        while ((count = await session.ReadAsync(block)) != 0)
        {
            received.AddRange(block.AsSpan(0, count).ToArray());
        }

        Assert.Equal(Enumerable.Range(0, 11), received);
        Assert.Equal(11UL, session.Position);
        Assert.True(session.EndOfStream);
        Assert.Equal(0, session.ReadAvailable(block));
    }

    /// <summary>Repeated ring wraparound preserves all elements without growing the buffer budget.</summary>
    /// <returns>Completion of the sustained read checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task LongStreamReusesFixedBufferBudgetAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { Length = 8192, ReadLimit = 7 });
        var options = new ResourceStreamOptions { BlockSize = 17, MaxBufferedBlocks = 3 };
        await using ResourceStreamSession<int> session = await harness.OpenAsync(options);
        ulong budget = harness.Memory.GetSnapshot(_cpu).CommittedBytes;
        int[] values = new int[53];
        int expected = 0;
        int count;
        while ((count = await session.ReadAsync(values)) != 0)
        {
            for (int index = 0; index < count; index++)
            {
                Assert.Equal(expected++, values[index]);
            }

            Assert.Equal(budget, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
        }

        Assert.Equal(8192, expected);
    }

    /// <summary>A cancelled consumer wait does not stop the producer or consume any elements.</summary>
    /// <returns>Completion of the read cancellation checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ReadCancellationOnlyCancelsItsWaitAsync()
    {
        var settings = new StreamSettings { PauseAt = 8 };
        await using var harness = new StreamHarness(settings);
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        int[] buffered = new int[8];
        Assert.Equal(8, session.ReadAvailable(buffered));
        Assert.Equal(0, session.ReadAvailable(buffered));
        Assert.False(session.EndOfStream);

        using var cancellation = new CancellationTokenSource();
        Task<int> waiting = session.ReadAsync(buffered, cancellation.Token).AsTask();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.Equal(8UL, session.Position);
        settings.Continue.TrySetResult();
        Assert.True(await session.ReadAsync(buffered) > 0);
        Assert.Equal(8, buffered[0]);
    }

    /// <summary>Canceling an old read token cannot cancel the next notification wait.</summary>
    /// <returns>Completion of repeated canceled waits followed by a successful read.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task CanceledReadNotificationsCanBeReusedAsync()
    {
        var settings = new StreamSettings { PauseAt = 8 };
        await using var harness = new StreamHarness(settings);
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        int[] destination = new int[8];
        Assert.Equal(8, session.ReadAvailable(destination));
        await settings.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));
        for (int index = 0; index < 128; index++)
        {
            using var cancellation = new CancellationTokenSource();
            Task<int> pending = session.ReadAsync(destination, cancellation.Token).AsTask();
            Assert.False(pending.IsCompleted);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            Assert.Equal(8UL, session.Position);
        }

        Task<int> next = session.ReadAsync(destination).AsTask();
        Assert.False(next.IsCompleted);
        settings.Continue.TrySetResult();
        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(10)) > 0);
        Assert.Equal(8, destination[0]);
    }

    /// <summary>Reading buffered elements preserves their sequence without calling the input reader.</summary>
    /// <returns>Completion of the callback checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ReadAvailableConsumesBufferedSequenceWithoutReadingInputAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings());
        var options = new ResourceStreamOptions { BlockSize = 16, MaxBufferedBlocks = 1 };
        await using ResourceStreamSession<int> session = await harness.OpenAsync(options);
        int[] destination = new int[1];
        int calls = harness.Settings.ReadCalls;
        for (int expected = 0; expected < 9; expected++)
        {
            Assert.Equal(1, session.ReadAvailable(destination));
            Assert.Equal(expected, destination[0]);
        }

        Assert.Equal(calls, harness.Settings.ReadCalls);
        Assert.Equal(9UL, session.Position);
    }

    /// <summary>Releasing a full block wakes prefetching without calling the reader inline.</summary>
    /// <returns>Completion of the producer notification checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ReleasingBlockWakesProducerWithoutInlineReaderAsync()
    {
        var settings = new StreamSettings
        {
            PauseAt = 4,
            OnRead = () => Assert.False(_readingAvailable),
        };
        await using var harness = new StreamHarness(settings);
        var options = new ResourceStreamOptions { BlockSize = 4, MaxBufferedBlocks = 1 };
        await using ResourceStreamSession<int> session = await harness.OpenAsync(options);
        int[] destination = new int[4];
        try
        {
            _readingAvailable = true;
            Assert.Equal(4, session.ReadAvailable(destination));
        }
        finally
        {
            _readingAvailable = false;
        }

        await settings.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, settings.ReadCalls);
        Assert.Equal(new[] { 0, 1, 2, 3 }, destination);
        settings.Continue.TrySetResult();
        Assert.Equal(4, await session.ReadAsync(destination));
        Assert.Equal(new[] { 4, 5, 6, 7 }, destination);
    }

    /// <summary>A single-block ring repeatedly resumes its producer without losing notifications.</summary>
    /// <returns>Completion of the single-block ordering checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task SingleBlockWakeupsPreserveSequenceAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { Length = 1024 });
        var options = new ResourceStreamOptions { BlockSize = 1, MaxBufferedBlocks = 1 };
        await using ResourceStreamSession<int> session = await harness.OpenAsync(options);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        int[] destination = new int[1];
        for (int expected = 0; expected < 1024; expected++)
        {
            Assert.Equal(1, await session.ReadAsync(destination, timeout.Token));
            Assert.Equal(expected, destination[0]);
        }

        Assert.Equal(0, await session.ReadAsync(destination, timeout.Token));
        Assert.True(session.EndOfStream);
    }

    /// <summary>Stopping a producer waiting for space does not require consumption to wake it.</summary>
    /// <returns>Completion of the full-buffer shutdown checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task FullBufferDisposalStopsWithoutConsumptionAsync()
    {
        var full = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = new StreamHarness(new StreamSettings
        {
            OnElementsProduced = count =>
            {
                if (count == 8)
                {
                    full.TrySetResult();
                }
            },
        });
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        await full.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(8, harness.Settings.ElementsRead);
        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, harness.Settings.ReadersDisposed);
        Assert.Equal(0UL, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
    }

    /// <summary>Seeking discards prefetched elements and resets the public position independently.</summary>
    /// <returns>Completion of the seek checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task SeekReplacesPrefetchedDataAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings());
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        await session.SeekAsync(19);
        Assert.Equal(19UL, session.Position);
        int[] values = new int[4];
        Assert.Equal(4, session.ReadAvailable(values));
        Assert.Equal(new[] { 19, 20, 21, 22 }, values);
        Assert.Equal(23UL, session.Position);
        Assert.Equal(1, harness.Settings.Seeks);
    }

    /// <summary>Seeking cancels an in-flight producer read before moving the reader's cursor.</summary>
    /// <returns>Completion of the producer coordination checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task SeekWaitsForBlockedProducerToStopAsync()
    {
        var settings = new StreamSettings { PauseAt = 8 };
        await using var harness = new StreamHarness(settings);
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        Assert.Equal(4, session.ReadAvailable(new int[4]));
        await settings.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await session.SeekAsync(19);
        Assert.True(settings.PauseExited.Task.IsCompleted);
        int[] values = new int[4];
        Assert.Equal(4, session.ReadAvailable(values));
        Assert.Equal(new[] { 19, 20, 21, 22 }, values);
    }

    /// <summary>An unsuccessful seek faults later reads while retaining cleanup ownership.</summary>
    /// <returns>Completion of the fault checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task FailedSeekFaultsSessionAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { FailSeek = true });
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        await Assert.ThrowsAsync<IOException>(() => session.SeekAsync(8).AsTask());
        Assert.Throws<IOException>(() => session.ReadAvailable(new int[1]));
    }

    /// <summary>A reader error faults only its session and propagates the original error.</summary>
    /// <returns>Completion of the producer fault checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ProducerFailureIsObservableAsync()
    {
        var settings = new StreamSettings { FailReadAt = 8 };
        await using var harness = new StreamHarness(settings);
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        Assert.Equal(8, session.ReadAvailable(new int[8]));
        IOException exception = await Assert.ThrowsAsync<IOException>(() => session.ReadAsync(new int[1]).AsTask());
        Assert.Equal("read failed", exception.Message);
    }

    /// <summary>A failed reader disposal retains both the memory budget and the factory lease until retry.</summary>
    /// <returns>Completion of the cleanup retry checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task FailedDisposalRetainsBuffersUntilRetryAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { DisposeFailures = 1 });
        ResourceStreamSession<int> session = await harness.OpenAsync();
        ulong before = harness.Memory.GetSnapshot(_cpu).CommittedBytes;
        await Assert.ThrowsAsync<IOException>(() => session.DisposeAsync().AsTask());
        Assert.Equal(before, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
        Assert.Throws<ObjectDisposedException>(() => session.ReadAvailable(new int[1]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Manager.DisposeAsync().AsTask());
        await harness.Manager.TrimAsync();
        Assert.Equal(before, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
        Assert.Equal(0, harness.Settings.ReadersDisposed);
        await session.DisposeAsync();
        Assert.Equal(0UL, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
        Assert.Equal(1, harness.Settings.ReadersDisposed);
    }

    /// <summary>Concurrent disposal calls share the same task and release the reader only once.</summary>
    /// <returns>Completion of the concurrent disposal checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ConcurrentDisposalSharesCompletionAsync()
    {
        var settings = new StreamSettings { DisposeGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var harness = new StreamHarness(settings);
        ResourceStreamSession<int> session = await harness.OpenAsync();
        Task first = session.DisposeAsync().AsTask();
        Task second = session.DisposeAsync().AsTask();
        Assert.Same(first, second);
        Assert.False(first.IsCompleted);
        settings.DisposeGate.TrySetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(1, settings.ReadersDisposed);
    }

    /// <summary>A token supplied for opening cannot cancel a session after it has been returned.</summary>
    /// <returns>Completion of the creation token checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task CreationCancellationDoesNotBecomeSessionCancellationAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings());
        using var cancellation = new CancellationTokenSource();
        await using ResourceStreamSession<int> session = await harness.OpenAsync(cancellationToken: cancellation.Token);
        cancellation.Cancel();
        int[] values = new int[8];
        Assert.Equal(8, session.ReadAvailable(values));
        Assert.True(await session.ReadAsync(values) > 0);
        Assert.Equal(8, values[0]);
    }

    /// <summary>Cancellation while waiting for the first block closes the reader and returns its buffers.</summary>
    /// <returns>Completion of the interrupted initialization checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task CancelledCreationReleasesSessionOwnershipAsync()
    {
        var settings = new StreamSettings { PauseAt = 0 };
        await using var harness = new StreamHarness(settings);
        using var cancellation = new CancellationTokenSource();
        Task<ResourceStreamSession<int>> opening = harness.OpenAsync(cancellationToken: cancellation.Token).AsTask();
        await settings.Opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
        Assert.Equal(1, settings.ReadersDisposed);
        Assert.Equal(0UL, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
    }

    /// <summary>A factory failure releases buffers even when it never returns a reader.</summary>
    /// <returns>Completion of the failed initialization checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task FailedReaderCreationReleasesAllocatedBuffersAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { FailOpen = true });
        await Assert.ThrowsAsync<IOException>(() => harness.OpenAsync().AsTask());
        Assert.Equal(0, harness.Settings.ReadersDisposed);
        Assert.Equal(0UL, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
    }

    /// <summary>An empty reader completes opening without allocating additional blocks or inventing data.</summary>
    /// <returns>Completion of the empty stream checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task EmptyStreamIsAtEndImmediatelyAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { Length = 0 });
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        Assert.True(session.EndOfStream);
        Assert.Equal(0UL, session.Position);
        Assert.Equal(0, await session.ReadAsync(new int[4]));
    }

    /// <summary>Failed initialization cleanup remains owned by the manager until a later trim succeeds.</summary>
    /// <returns>Completion of the abandoned session retry checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task ManagerRetainsFailedInitializationCleanupAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { FailReadAt = 0, DisposeFailures = 1 });
        AggregateException error = await Assert.ThrowsAsync<AggregateException>(() => harness.OpenAsync().AsTask());
        Assert.Equal(2, error.InnerExceptions.Count);
        Assert.True(harness.Memory.GetSnapshot(_cpu).CommittedBytes > 0);
        Assert.Equal(0, harness.Settings.ReadersDisposed);
        await harness.Manager.TrimAsync();
        Assert.Equal(0UL, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
        Assert.Equal(1, harness.Settings.ReadersDisposed);
    }

    /// <summary>A nonseekable stream rejects seeking while preserving its buffered data.</summary>
    /// <returns>Completion of the nonseekable checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task UnsupportedSeekPreservesSessionAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings { CanSeek = false });
        await using ResourceStreamSession<int> session = await harness.OpenAsync();
        Assert.False(session.CanSeek);
        await Assert.ThrowsAsync<NotSupportedException>(() => session.SeekAsync(8).AsTask());
        int[] values = new int[4];
        Assert.Equal(4, session.ReadAvailable(values));
        Assert.Equal(new[] { 0, 1, 2, 3 }, values);
    }

    /// <summary>Invalid buffering limits are rejected before a reader or memory scope is acquired.</summary>
    /// <returns>Completion of the options checks.</returns>
    [Trait("Execution", "Cpu")]
    [Fact]
    public async Task InvalidOptionsAreRejectedAsync()
    {
        await using var harness = new StreamHarness(new StreamSettings());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => harness.OpenAsync(new ResourceStreamOptions { BlockSize = 0 }).AsTask());
        await Assert.ThrowsAsync<OverflowException>(() => harness.OpenAsync(new ResourceStreamOptions { BlockSize = int.MaxValue, MaxBufferedBlocks = 2 }).AsTask());
        Assert.Equal(0, harness.Settings.ReadersOpened);
        Assert.Equal(0UL, harness.Memory.GetSnapshot(_cpu).CommittedBytes);
    }
}

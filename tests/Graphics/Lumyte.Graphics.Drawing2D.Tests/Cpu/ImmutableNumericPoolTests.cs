using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks that content-addressed GPU payloads are immutable and completion-owned.</summary>
public sealed partial class ImmutableNumericPoolTests
{
    /// <summary>A throwing return transfers cleanup once and cannot decrement a lease twice.</summary>
    [Fact]
    public void FailedReturnRemainsOwnedByThePoolAndCanBeRetried()
    {
        var device = new ProfilingDevice { FailUploadDisposeOnce = true };
        using var pool = new DrawNumericPool2D(device, 0);
        using DrawNumericPool2D.Lease lease = pool.Rent(new Vector4[3]);
        Assert.Throws<InvalidOperationException>(lease.Dispose);
        lease.Dispose();
        pool.Trim(0);
        Assert.Contains(lease.Upload, device.DisposedBuffers);
        Assert.Contains(lease.Data, device.DisposedBuffers);
    }

    /// <summary>Only confirmed payloads are shared, and another live lease keeps their buffers alive.</summary>
    [Fact]
    public void UnconfirmedPayloadsArePrivateAndConfirmedPayloadsAreShared()
    {
        var device = new ProfilingDevice();
        using var pool = new DrawNumericPool2D(device, 0);
        Vector4[] values = Enumerable.Range(0, 32).Select(index => new Vector4(index)).ToArray();
        using DrawNumericPool2D.Lease first = pool.Rent(values);
        using DrawNumericPool2D.Lease pending = pool.Rent(values);
        Assert.NotSame(first.Data, pending.Data);
        first.ConfirmCompleted();
        using DrawNumericPool2D.Lease shared = pool.Rent(values);
        Assert.Same(first.Data, shared.Data);
        first.Dispose();
        Assert.DoesNotContain(shared.Data, device.DisposedBuffers);
        shared.Dispose();
        Assert.Contains(first.Data, device.DisposedBuffers);
    }

    /// <summary>Unused storage can be rewritten, but only a completed upload publishes the new data.</summary>
    [Fact]
    public void ReusingAnUnrecordedPairDoesNotPublishEitherPayload()
    {
        var device = new ProfilingDevice();
        using var pool = new DrawNumericPool2D(device, 1024);
        using DrawNumericPool2D.Lease first = pool.Rent([Vector4.Zero]);
        first.AllowCapacityReuse();
        first.Dispose();
        using DrawNumericPool2D.Lease second = pool.Rent([Vector4.One]);
        Assert.Same(first.Data, second.Data);
        Assert.Same(first.Upload, second.Upload);
        first.ConfirmCompleted();
        Assert.False(second.Resident);
        Assert.Equal(0, pool.Hits);
        using DrawNumericPool2D.Lease pending = pool.Rent([Vector4.One]);
        Assert.NotSame(second.Data, pending.Data);
        second.ConfirmCompleted();
        using DrawNumericPool2D.Lease shared = pool.Rent([Vector4.One]);
        Assert.Same(second.Data, shared.Data);
        using DrawNumericPool2D.Lease old = pool.Rent([Vector4.Zero]);
        Assert.NotSame(second.Data, old.Data);
    }

    /// <summary>A stable prefix stays alive through a device copy and is released after confirmed initialization.</summary>
    [Fact]
    public void DeviceCopyPrefixesRetainTheirSourceAndPreserveBitPatterns()
    {
        var device = new ProfilingDevice();
        using var pool = new DrawNumericPool2D(device, 0);
        Vector4[] values = Enumerable.Range(0, 32).Select(index => new Vector4(index)).ToArray();
        values[31] = new(BitConverter.UInt32BitsToSingle(0x7fc00001));
        using DrawNumericPool2D.Lease first = pool.Rent(values);
        first.ConfirmCompleted();
        Vector4[] changed = values.ToArray();
        changed[31] = new(BitConverter.UInt32BitsToSingle(0x7fc00002));
        using DrawNumericPool2D.Lease next = pool.Rent(changed);
        Assert.NotSame(first.Data, next.Data);
        Assert.Equal(31, next.PrefixCount);
        Assert.Same(first.Data, next.PrefixSource!.Data);
        var owners = new Dictionary<object, long>(ReferenceEqualityComparer.Instance);
        next.AccountMemory(owners);
        Assert.Equal(2, owners.Count);
        first.Dispose();
        Assert.DoesNotContain(first.Data, device.DisposedBuffers);
        next.ConfirmCompleted();
        Assert.Null(next.PrefixSource);
        Assert.Contains(first.Data, device.DisposedBuffers);
        owners.Clear();
        next.AccountMemory(owners);
        Assert.Single(owners);
        using DrawNumericPool2D.Lease exact = pool.Rent(changed);
        Assert.Same(next.Data, exact.Data);
    }
}

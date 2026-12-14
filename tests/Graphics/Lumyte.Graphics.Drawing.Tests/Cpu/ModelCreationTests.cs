using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks failed asynchronous creation keeps partial native allocations available for retryable cleanup.</summary>
public sealed partial class ModelCreationTests
{
    /// <summary>Checks the retained cleanup retries the failed disposal without losing or repeating completed work.</summary>
    /// <returns>The asynchronous failure check.</returns>
    [Fact]
    public async Task PartialCreationCleanupRemainsOwnedAfterDisposalFailureAsync()
    {
        IGraphicDevice device = DispatchProxy.Create<IGraphicDevice, DeviceProxy>();
        IGraphicsBuffer<ModelVertex> buffer = DispatchProxy.Create<IGraphicsBuffer<ModelVertex>, AllocationProxy>();
        ((DeviceProxy)device).Buffer = buffer;
        IDisposable? cleanup = null;
        await Assert.ThrowsAsync<InvalidOperationException>(() => ModelMesh.CreatePackedAsync(
            device, new byte[64], new ushort[] { 0, 0, 0 }, DrawingShaders.LoadModelVertex(), owner => cleanup = owner));
        Assert.NotNull(cleanup);
        Assert.Equal(0, ((AllocationProxy)buffer).Disposals);
        Assert.Throws<InvalidOperationException>(() => cleanup.Dispose());
        cleanup.Dispose();
        cleanup.Dispose();
        Assert.Equal(2, ((AllocationProxy)buffer).Disposals);
    }
}

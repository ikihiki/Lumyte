using Lumyte.Graphics.Abstractions;
using Lumyte.Tests.Graphics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks the managed device's ownership and explicit non-rendering boundary.</summary>
public sealed class Fake3DContractTests
{
    /// <summary>A fake queue rejects command memory from another device.</summary>
    [Fact]
    public void SubmissionRejectsForeignCommandMemory()
    {
        using var first = new Fake3D();
        using var second = new Fake3D();
        using IGraphicsCommandBuffer commands = first.CreateCommandBuffer(new());
        commands.Finish();
        Assert.Throws<ArgumentException>(() => second.Queue.Submit([commands]));
        Assert.Equal(0, second.Counters.Submissions);
    }

    /// <summary>Recording does not manufacture rasterized pixels or semaphore scheduling.</summary>
    [Fact]
    public void UnsupportedGpuWorkIsExplicit()
    {
        using var device = new Fake3D();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource });
        using IGraphicsBuffer<byte> buffer = device.CreateBuffer<byte>(new() { Count = 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        Assert.Throws<NotSupportedException>(() => commands.CopyTextureToBuffer(new() { Texture = texture, Width = 1, Height = 1 }, new() { Buffer = buffer.SliceElements(0, 4), BytesPerRow = 4, RowsPerImage = 1 }));
        Assert.Throws<NotSupportedException>(() => device.CreateSemaphore());
        Assert.Equal(0, device.Counters.Submissions);
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Regressions for partial reset and nonexecuting CPU history declarations.</summary>
public sealed partial class GraphicsSessionReviewTests
{
    /// <summary>Partial destructive reset blocks recording until cleanup can finish.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task PartialResetFailureRequiresSuccessfulResetBeforeRecordingAsync()
    {
        var device = new TestDevice();
        var layout = new GraphicsSessionLayoutBuilder();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };
        GraphicsHistoryTextureSlot history = layout.HistoryTexture("history", description);
        var targets = new List<TestTexture>();
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, int> template = CreateTemplate(history, description, targets, [], cpuOnly: false);
        await using var session = new GraphicsPipelineSession(device, layout.Build(), new());
        for (int i = 0; i < 2; i++)
        {
            using var commands = new RecordingCommands();
            await session.ExecuteAsync(template, i);
        }

        targets[0].DisposeFailuresRemaining = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ResetAsync().AsTask());
        Assert.True(targets[1].Disposed);
        using (var rejected = new RecordingCommands())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(template, 2).AsTask());
        }

        await session.ResetAsync();
        Assert.Equal(1, targets[1].DisposeAttempts);
        using var recovered = new RecordingCommands();
        await session.ExecuteAsync(template, 3);
        Assert.NotSame(targets[0], targets[^1]);
        Assert.False(targets[^1].Disposed);
    }

    /// <summary>A CPU-only CopyWrite declaration does not produce valid GPU history.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task CpuOnlyTextureWriteDoesNotPublishHistoryAsync()
    {
        var device = new TestDevice();
        var layout = new GraphicsSessionLayoutBuilder();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };
        GraphicsHistoryTextureSlot history = layout.HistoryTexture("history", description);
        var reads = new List<bool>();
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, int> template = CreateTemplate(history, description, [], reads, cpuOnly: true);
        await using var session = new GraphicsPipelineSession(device, layout.Build(), new());
        for (int i = 0; i < 2; i++)
        {
            using var commands = new RecordingCommands();
            await session.ExecuteAsync(template, i);
        }

        Assert.Equal([false, false], reads);
        Assert.Equal(1, device.Textures);
    }
}

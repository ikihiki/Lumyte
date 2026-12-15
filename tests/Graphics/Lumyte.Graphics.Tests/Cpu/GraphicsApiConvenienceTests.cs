using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit units, cancellation cleanup and opt-in draw initialization without a GPU.</summary>
public sealed partial class GraphicsApiConvenienceTests
{
    /// <summary>Checks that element slices and byte copies address different, documented units.</summary>
    [Fact]
    public void ByteCopiesPreserveElementSliceUnits()
    {
        using var buffer = new RawBuffer();
        BufferSlice<uint> slice = buffer.SliceElements(1, 2);
        Assert.Equal(4UL, slice.OffsetInBytes);
        Assert.Equal(8UL, slice.SizeInBytes);
        buffer.CopyBytesFrom(new byte[] { 7, 8 }, 5, 2);
        byte[] result = new byte[2];
        buffer.CopyBytesTo(result, 5, 2);
        Assert.Equal(new byte[] { 7, 8 }, result);
        Assert.Equal(0, buffer.Bytes[4]);
        Assert.Equal(0, buffer.Bytes[7]);
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.ValidateByteRange(15, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.SliceElements(3, 2));
    }

    /// <summary>Pre-cancellation does not begin native mapping.</summary>
    /// <returns>The completed check.</returns>
    [Fact]
    public async Task CancelledMappingDoesNotStartAsync()
    {
        using var buffer = new ShaderBuffer();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => buffer.MapAsync(cancellation.Token).AsTask());
        Assert.Equal(0, buffer.MapCalls);
        Assert.False(buffer.IsMapped);
    }

    /// <summary>Cancellation waits for native completion and releases the resulting mapping.</summary>
    /// <returns>The completed check.</returns>
    [Fact]
    public async Task CancellationDuringMappingUnmapsAfterCompletionAsync()
    {
        using var buffer = new ShaderBuffer();
        using var cancellation = new CancellationTokenSource();
        Task mapping = buffer.MapAsync(cancellation.Token).AsTask();
        cancellation.Cancel();
        Assert.False(mapping.IsCompleted);
        buffer.CompleteMapping();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => mapping);
        Assert.Equal(1, buffer.UnmapCalls);
        Assert.False(buffer.IsMapped);
    }

    /// <summary>Successful mapping stays active and the shader range alias preserves logical units.</summary>
    /// <returns>The completed check.</returns>
    [Fact]
    public async Task SuccessfulMappingRemainsMappedAsync()
    {
        using var buffer = new ShaderBuffer();
        Task mapping = buffer.MapAsync(CancellationToken.None).AsTask();
        buffer.CompleteMapping();
        await mapping;
        Assert.True(buffer.IsMapped);
        Assert.Equal(0, buffer.UnmapCalls);
        ShaderDataSlice<SampleData> slice = buffer.SliceElements(1, 2);
        Assert.Equal(1UL, slice.Offset);
        Assert.Equal(2UL, slice.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.SliceElements(3, 2));
    }

    /// <summary>Native mapping failures are preserved without attempting to unmap nonexistent memory.</summary>
    /// <returns>The completed check.</returns>
    [Fact]
    public async Task MappingFailureDoesNotUnmapAsync()
    {
        using var buffer = new ShaderBuffer();
        Task mapping = buffer.MapAsync(CancellationToken.None).AsTask();
        buffer.FailMapping();
        await Assert.ThrowsAsync<InvalidOperationException>(() => mapping);
        Assert.Equal(0, buffer.UnmapCalls);
    }

    /// <summary>The explicit helper initializes every required dynamic state and preserves overrides.</summary>
    [Fact]
    public void DynamicStateUsesExplicitValuesAndDefaults()
    {
        var encoder = new RecordingEncoder();
        var viewport = new Viewport(2, 3, 20, 10, 0, 1);
        var scissor = new ScissorRect(3, 4, 4, 5);
        encoder.SetDynamicState(viewport, scissor);
        Assert.Equal(viewport, encoder.Viewport);
        Assert.Equal(scissor, encoder.Scissor);
        Assert.Equal(default, encoder.Blend);
        Assert.Equal(0U, encoder.Stencil);
        var blend = new BlendConstant(1, 0.5f, 0.25f, 1);
        encoder.SetDynamicState(viewport, scissor, blend, 7);
        Assert.Equal(blend, encoder.Blend);
        Assert.Equal(7U, encoder.Stencil);
        Assert.Equal(8, encoder.SetterCalls);
    }

    /// <summary>Color state creation supports explicit color counts and depth-only passes.</summary>
    [Fact]
    public void ColorTargetDefaultsMatchRequestedPassShape()
    {
        Assert.Empty(GraphicsRenderStateDesc.ForColorTargets(0).ColorTargets);
        var state = GraphicsRenderStateDesc.ForColorTargets(2);
        Assert.Equal(2, state.ColorTargets.Count);
        Assert.All(state.ColorTargets, target => Assert.Equal(ColorWriteMask.All, target.WriteMask));
        Assert.NotSame(state.ColorTargets[0], state.ColorTargets[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => GraphicsRenderStateDesc.ForColorTargets(-1));
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks returned ownership survives pending upload failure and cancellation.</summary>
public sealed class GraphicsReturnedOwnerTests
{
    /// <summary>A successful body transfers its result even when a started upload later prevents result mapping.</summary>
    /// <param name="cancel">Whether mapping is canceled rather than faulted.</param>
    /// <param name="explicitOwn">Whether the body also transfers the same owner explicitly.</param>
    /// <returns>The asynchronous regression check.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task SuccessfulResultIsRetainedBeforeUploadDrainAsync(bool cancel, bool explicitOwn)
    {
        using var buffer = new UploadBuffer();
        var owner = new RetryOwner();
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint> { Count = 1, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        var native = new GraphicsNativeResourceField<UploadBuffer, IGraphicsBuffer<uint>>("upload", descriptor, value => value, _ => new(TextureState.Undefined, new(PipelineStage.Host, ResourceAccess.HostWrite)));
        var field = new GraphicsResourceField<Input, IGraphicsBuffer<uint>>("upload", descriptor, value => value.Buffer);
        var shape = new GraphicsShape<Input>([field]);
        var root = new GraphicsStageContract<UploadBuffer, Input>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var contract = new GraphicsStageContract<Input, RetryOwner>(shape, new([]), [], [new(field, GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.Host, ResourceAccess.HostWrite), GraphicsResourceRange.Whole)], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Input> input = author.Input(new GraphicsInputStage<UploadBuffer, Input>(root));
        var returned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        GraphicsValue<RetryOwner> output = author.StageAsync("return-before-upload", input, new GraphicsAsyncCpuStage<Input, RetryOwner>(contract, (context, value, cancellationToken) =>
        {
            _ = context.WriteUploadAsync<uint>(value.Buffer, 0, new uint[] { 7 });
            if (explicitOwn)
            {
                context.Own(owner);
            }

            returned.SetResult();
            return ValueTask.FromResult(owner);
        }));
        using GraphicsPipelineTemplate<UploadBuffer, RetryOwner> template = author.Compile<UploadBuffer, RetryOwner>(output);
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, buffer);
        CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        Task recording = plan.RecordAsync(commands).AsTask();
        await returned.Task;
        Assert.False(recording.IsCompleted);
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        Assert.Equal(0, owner.Calls);
        var failure = new InvalidOperationException("map failed");
        if (cancel)
        {
            buffer.Mapping.SetCanceled(new CancellationToken(true));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording);
            Assert.True(recording.IsCanceled);
        }
        else
        {
            buffer.Mapping.SetException(failure);
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => recording));
            Assert.True(recording.IsFaulted);
        }

        Assert.Equal(0, owner.Calls);
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        commands.Dispose();
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        Assert.Equal(1, owner.Calls);
        plan.Dispose();
        plan.Dispose();
        Assert.Equal(2, owner.Calls);
    }

    private sealed record Input(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);

    private sealed class RetryOwner : IDisposable
    {
        internal int Calls { get; private set; }

        public void Dispose()
        {
            if (++Calls == 1)
            {
                throw new InvalidOperationException("retry owner cleanup");
            }
        }
    }

    private sealed class UploadBuffer : IGraphicsBuffer<uint>
    {
        public ulong SizeInBytes => 4;

        public BufferLayout<uint> Layout => new(4, 4, 1, 1);

        public ulong Count => 1;

        public BufferUsage Usage => BufferUsage.CopySource;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public bool IsMapped => false;

        internal TaskCompletionSource Mapping { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public BufferSlice<uint> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void ValidateByteRange(ulong offset, ulong length)
        {
            if (length == 0 || offset > 4 || length > 4 - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }
        }

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => new(Mapping.Task);

        public void Unmap() => throw new NotSupportedException();

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyFrom(ReadOnlySpan<uint> source) => throw new NotSupportedException();

        public void CopyTo(Span<uint> destination) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}

using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

internal class TestDevice : IGraphicDevice
{
    private int _allocations;

    public event EventHandler<GraphicsDeviceLostEventArgs>? DeviceLost
    {
        add
        {
        }

        remove
        {
        }
    }

    public GraphicsDeviceStatus Status => GraphicsDeviceStatus.Ready;

    public GraphicsDeviceLoss? Loss => null;

    public DeviceCaps Caps => new() { ShaderTarget = ShaderTarget.SpirV, MaxColorAttachments = 8 };

    public virtual IGraphicsQueue Queue => new ImmediateQueue();

    internal List<string> Lifetime { get; } = [];

    internal int FailureOnAllocation { get; init; }

    internal Exception? AllocationException { get; init; }

    internal int Textures { get; private set; }

    internal int Buffers { get; private set; }

    internal List<IArgumentTable> Tables { get; } = [];

    public ValueTask WaitForRetirementAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException();

    public IGraphicsTexture CreateTexture(TextureDesc desc)
    {
        Allocate();
        Textures++;
        return new TestTexture
        {
            Width = desc.Width,
            Height = desc.Height,
            MipLevels = desc.MipLevels,
            ArrayLayers = desc.ArrayLayers,
            Format = desc.Format,
            Usage = desc.Usage,
            Lifetime = Lifetime,
        };
    }

    public IGraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> desc)
        where T : unmanaged
    {
        Allocate();
        Buffers++;
        return new TestTypedBuffer<T>(desc, Lifetime);
    }

    public BufferLayout<T> GetBufferLayout<T>()
        where T : unmanaged
    {
        ulong size = (ulong)System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        return new(size, size, 1, 1);
    }

    public IGraphicsSemaphore CreateSemaphore() => throw new NotSupportedException();

    public virtual IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc) => new RecordingCommands();

    public TextureCopyLayout GetTextureCopyLayout(TextureFormat format) => throw new NotSupportedException();

    public IGraphicsSampler CreateSampler(SamplerDesc desc) => new PublicGraphConsumerSampler(desc);

    public IArgumentTable CreateArgumentTable(ArgumentTableDesc desc)
    {
        IArgumentTable table = new PublicGraphConsumerTable(desc);
        Tables.Add(table);
        return table;
    }

    public IGraphicsShader CreateShader(ShaderArtifact artifact) => throw new NotSupportedException();

    public IMeshPipeline CreateMeshPipeline(MeshPipelineDesc desc) => throw new NotSupportedException();

    public IGraphicsPipeline CreateGraphicsPipeline(GraphicsPipelineDesc desc) => throw new NotSupportedException();

    public IGraphicsComputePipeline CreateComputePipeline(ComputePipelineDesc desc) => throw new NotSupportedException();

    public virtual IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments => throw new NotSupportedException();

    private void Allocate()
    {
        if (AllocationException is { } failure)
        {
            throw failure;
        }

        if (++_allocations == FailureOnAllocation)
        {
            throw new InvalidOperationException("Simulated allocation failure.");
        }
    }

    private sealed class ImmediateQueue : IGraphicsQueue
    {
        public IGraphicsSubmission Submit(IReadOnlyList<IGraphicsCommandBuffer> commands)
        {
            foreach (RecordingCommands command in commands)
            {
                command.Submit();
                command.Complete();
            }

            return new CompletedSubmission();
        }

        public IGraphicsSubmission Submit(QueueSubmitDesc desc) => Submit(desc.CommandBuffers);
    }

    private sealed class CompletedSubmission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Completed;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose()
        {
        }
    }
}

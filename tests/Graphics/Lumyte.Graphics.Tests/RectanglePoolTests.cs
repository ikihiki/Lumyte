using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks outstanding frames cannot borrow the same pooled rectangle storage.</summary>
public sealed class RectanglePoolTests
{
    /// <summary>Checks that unrecorded preparations release capacity for reuse and outstanding preparations remain isolated.</summary>
    /// <returns>The asynchronous preparation checks.</returns>
    [Fact]
    public async Task ReturnsOnlyCompletedUsesAsync()
    {
        using var device = new CpuGraphicsDevice();
        await CheckAsync(device);
        Assert.Equal(0, device.Counters.Submissions);
        Assert.Equal(0, device.Counters.LiveResources);
    }

    private static async Task CheckAsync(IGraphicDevice native)
    {
        var device = new CountingDevice(native);
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using IGraphicsTexture texture = native.CreateTexture(new() { Width = 32, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment });
        using IGraphicsTextureView view = texture.CreateView();
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int i = 0; i < 1000; i++)
        {
            canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
        }

        DrawList2D list = canvas.End();
        var outstanding = new List<PreparedDraw2D>();
        try
        {
            for (int i = 0; i < 4; i++)
            {
                outstanding.Add(await renderer.PrepareAsync(list, new() { View = view }));
            }

            // Four outstanding preparations need four independent upload/data pairs.
            Assert.Equal(8, device.Buffers);
            foreach (PreparedDraw2D prepared in outstanding)
            {
                prepared.Dispose();
            }

            outstanding.Clear();
            for (int i = 0; i < 4; i++)
            {
                outstanding.Add(await renderer.PrepareAsync(list, new() { View = view }));
            }

            // Three idle pairs supply capacity for new private preparations.
            // The fourth needs a new pair, and no prior payload was published.
            Assert.Equal(10, device.Buffers);
            renderer.Dispose();
        }
        finally
        {
            foreach (PreparedDraw2D prepared in outstanding)
            {
                prepared.Dispose();
            }
        }
    }

    private sealed class CountingDevice(IGraphicDevice inner) : IGraphicDevice
    {
        public event EventHandler<GraphicsDeviceLostEventArgs>? DeviceLost
        {
            add => inner.DeviceLost += value;
            remove => inner.DeviceLost -= value;
        }

        public GraphicsDeviceStatus Status => inner.Status;

        public GraphicsDeviceLoss? Loss => inner.Loss;

        public DeviceCaps Caps => inner.Caps;

        public IGraphicsQueue Queue => inner.Queue;

        internal int Buffers { get; private set; }

        public ValueTask WaitForRetirementAsync(CancellationToken cancellationToken = default) => inner.WaitForRetirementAsync(cancellationToken);

        public BufferLayout<T> GetBufferLayout<T>()
            where T : unmanaged => inner.GetBufferLayout<T>();

        public IGraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> desc)
            where T : unmanaged
        {
            IGraphicsBuffer<T> buffer = inner.CreateBuffer(desc);
            Buffers++;
            return buffer;
        }

        public IGraphicsTexture CreateTexture(TextureDesc desc) => inner.CreateTexture(desc);

        public IGraphicsSampler CreateSampler(SamplerDesc desc) => inner.CreateSampler(desc);

        public IArgumentTable CreateArgumentTable(ArgumentTableDesc desc) => inner.CreateArgumentTable(desc);

        public IGraphicsShader CreateShader(ShaderArtifact artifact) => inner.CreateShader(artifact);

        public IGraphicsSemaphore CreateSemaphore() => inner.CreateSemaphore();

        public IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc) => inner.CreateCommandBuffer(desc);

        public TextureCopyLayout GetTextureCopyLayout(TextureFormat format) => inner.GetTextureCopyLayout(format);

        public IMeshPipeline CreateMeshPipeline(MeshPipelineDesc desc) => throw new NotSupportedException();

        public IGraphicsPipeline CreateGraphicsPipeline(GraphicsPipelineDesc desc) => inner.CreateGraphicsPipeline(desc);

        public IGraphicsComputePipeline CreateComputePipeline(ComputePipelineDesc desc) => inner.CreateComputePipeline(desc);

        public IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
            where T : struct, IShaderArguments => inner.CreateShaderDataBuffer<T>(artifact, count, memory);
    }
}

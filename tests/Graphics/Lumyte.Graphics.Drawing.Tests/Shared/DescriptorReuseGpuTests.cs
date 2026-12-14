using System.Collections;
using System.Numerics;
using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks immutable per-draw descriptors, root ranges and command-owned retirement on Vulkan.</summary>
public sealed partial class DescriptorReuseGpuTests
{
    private static int TableCount(IArgumentTable table, string property) => (int)table.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(table)!;

    private static int NativeBindCount(IRenderEncoder encoder, string field) => (int)encoder.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(encoder)!;

    private static IEnumerable Bindings(IGraphicsCommandBuffer commands) => (IEnumerable)commands.GetType().GetField("_bindings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(commands)!;

    private static IShaderReference[][] Snapshots(IGraphicsCommandBuffer commands) => ((IEnumerable)commands.GetType().GetField("_registrationSnapshots", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(commands)!).Cast<IShaderReference[]>().ToArray();

    private static IShaderReference[] Registrations(object record) => (IShaderReference[])record.GetType().GetField("_registrations", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(record)!;

    private static long Counter(Scene scene, string name)
    {
        object allocator = scene.Device.GetType().GetProperty("Descriptors", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene.Device)!;
        return Convert.ToInt64(allocator.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(allocator));
    }

    private sealed class Scene : IDisposable
    {
        private readonly ShaderArtifact _artifact = DrawingShaders.LoadModelVertex();
        private readonly IGraphicsShader _vertex;
        private readonly IGraphicsShader _fragment;
        private readonly ModelMesh _mesh;
        private readonly IGraphicsShaderDataBuffer<ModelDrawArguments> _upload;
        private readonly IGraphicsTexture _target;
        private readonly IGraphicsTextureView _view;
        private readonly IGraphicsBuffer<byte> _readback;

        public Scene()
        {
            Device = VulkanDevice.Create(physicalDeviceIndex: 0);
            _vertex = Device.CreateShader(_artifact);
            _fragment = Device.CreateShader(DrawingShaders.LoadModelFragment());
            Pipeline = Device.CreateGraphicsPipeline(new() { VertexShader = _vertex, FragmentShader = _fragment });
            PipelineB = Device.CreateGraphicsPipeline(new() { VertexShader = _vertex, FragmentShader = _fragment });
            _target = Device.CreateTexture(new() { Width = 64, Height = 16, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
            _view = _target.CreateView();
            _readback = Device.CreateBuffer<byte>(new() { Count = 64 * 16 * 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
            Textures = Enumerable.Range(0, 4).Select(_ => Device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination })).ToArray();
            Views = Textures.Select(t => t.CreateView()).ToArray();
            Sampler = Device.CreateSampler(new());
            SamplerB = Device.CreateSampler(new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest });
            ModelVertex[] vertices =
            [
                new(new(-1, -1, 0), Vector3.UnitZ, Vector4.UnitX, new(0.5f), Vector4.One),
                new(new(1, -1, 0), Vector3.UnitZ, Vector4.UnitX, new(0.5f), Vector4.One),
                new(new(1, 1, 0), Vector3.UnitZ, Vector4.UnitX, new(0.5f), Vector4.One),
                new(new(-1, 1, 0), Vector3.UnitZ, Vector4.UnitX, new(0.5f), Vector4.One),
            ];
            _mesh = ModelMesh.CreateAsync(Device, vertices, new ushort[] { 0, 1, 2, 0, 2, 3 }, _artifact).GetAwaiter().GetResult();
            DrawData = Device.CreateShaderDataBuffer<ModelDrawArguments>(_artifact, 40);
            _upload = Device.CreateShaderDataBuffer<ModelDrawArguments>(_artifact, 40, MemoryPreference.Upload);
            Table = Device.CreateArgumentTable(new() { BufferCapacity = 2, TextureCapacity = 1, SamplerCapacity = 1 });
            TableB = Device.CreateArgumentTable(new() { BufferCapacity = 2, TextureCapacity = 1, SamplerCapacity = 1 });
            var white = new SampledTexture(Table.WriteTexture(0, Views[0]), Table.WriteSampler(0, Sampler));
            var whiteB = new SampledTexture(TableB.WriteTexture(0, Views[0]), TableB.WriteSampler(0, SamplerB));
            IGpuRef<ModelVertex> vertexRef = Table.WriteBuffer(0, _mesh.Vertices.SliceElements(0, 4));
            IGpuRef<ModelVertex> vertexRefB = TableB.WriteBuffer(0, _mesh.Vertices.SliceElements(0, 4));
            Vector4 red = new(1, 0, 0, 1);
            Vector4 green = new(0, 1, 0, 1);
            Vector4[] colors = [red, green, Vector4.One, Vector4.One, Vector4.One, red, green, new(0, 0, 1, 1)];
            ModelDrawArguments[] arguments = Enumerable.Range(0, 40).Select(i => ModelDrawing.CreateArguments(i is >= 5 and < 8 ? vertexRefB : vertexRef, ModelDrawing.DefaultMaterial with { Unlit = 1, BaseColor = colors[i % 8] }, i is >= 5 and < 8 ? whiteB : white, i is >= 5 and < 8 ? whiteB : white)).ToArray();
            _upload.MapAsync().GetAwaiter().GetResult();
            _upload.CopyFrom(arguments);
            _upload.Unmap();
            using IGraphicsBuffer<byte> textureUpload = Device.CreateBuffer<byte>(new() { Count = 16, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            textureUpload.MapAsync().GetAwaiter().GetResult();
            textureUpload.CopyFrom([255, 255, 255, 255, 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255]);
            textureUpload.Unmap();
            using IGraphicsCommandBuffer commands = Device.CreateCommandBuffer(new());
            _mesh.RecordInitialUpload(commands);
            commands.Barrier(new ShaderDataBufferBarrierDesc<ModelDrawArguments> { Buffer = _upload.SliceElements(0, 40), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyBuffer(_upload.SliceElements(0, 40), DrawData.SliceElements(0, 40));
            commands.Barrier(new ShaderDataBufferBarrierDesc<ModelDrawArguments> { Buffer = DrawData.SliceElements(0, 40), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) });
            for (int i = 0; i < 4; i++)
            {
                commands.Barrier(new TextureBarrierDesc { Texture = Textures[i], Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = default, After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
                commands.CopyBufferToTexture(new() { Buffer = textureUpload.SliceElements((ulong)i * 4, 4), BytesPerRow = 4, RowsPerImage = 1 }, new() { Texture = Textures[i], Width = 1, Height = 1 });
                commands.Barrier(new TextureBarrierDesc { Texture = Textures[i], Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead) });
            }

            commands.Finish();
            using IGraphicsSubmission submission = Device.Queue.Submit([commands]);
            submission.WaitAsync().GetAwaiter().GetResult();
            _mesh.ReleaseUploadResources();
        }

        public VulkanDevice Device { get; }

        public IGraphicsPipeline Pipeline { get; }

        public IGraphicsPipeline PipelineB { get; }

        public IArgumentTable Table { get; }

        public IArgumentTable TableB { get; }

        public IGraphicsShaderDataBuffer<ModelDrawArguments> DrawData { get; }

        public IGraphicsTexture[] Textures { get; }

        public IGraphicsTextureView[] Views { get; }

        public IGraphicsSampler Sampler { get; }

        public IGraphicsSampler SamplerB { get; }

        public void BeginTarget(IGraphicsCommandBuffer commands) => commands.Barrier(new TextureBarrierDesc { Texture = _target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });

        public IRenderEncoder BeginPass(IGraphicsCommandBuffer commands, bool clear)
        {
            if (!clear)
            {
                commands.Barrier(new TextureBarrierDesc { Texture = _target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.ColorAttachment, Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), After = new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite) });
            }

            IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = _view, LoadOp = clear ? AttachmentLoadOp.Clear : AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });
            render.SetRenderState(ModelDrawing.CreateRenderState(ModelDrawing.DefaultMaterial, doubleSided: true) with { DepthStencil = new() });
            render.SetBlendConstant(new(0, 0, 0, 0));
            render.SetStencilReference(0);
            return render;
        }

        public void Draw(IRenderEncoder render, int i, IArgumentTable table, IGraphicsPipeline pipeline)
        {
            render.SetPipeline(pipeline);
            render.SetArgumentTable(table);
            render.SetViewport(new((i % 8) * 8, 0, 8, 16, 0, 1));
            render.SetScissor(new(((uint)i % 8) * 8, 0, 8, 16));
            var root = new ModelDrawRoot(table.WriteBuffer(1, DrawData.SliceElements((ulong)i, 1)));
            render.SetArguments(in root);
            _mesh.Draw(render);
        }

        public void Repeat(IRenderEncoder render) => _mesh.Draw(render);

        public IArgumentTable CreateWideTable()
        {
            IArgumentTable table = Device.CreateArgumentTable(new() { TextureCapacity = 4, SamplerCapacity = 1, BufferCapacity = 2 });
            table.WriteTexture(0, Views[0]);
            table.WriteSampler(0, Sampler);
            table.WriteBuffer(0, _mesh.Vertices.SliceElements(0, 4));
            return table;
        }

        public void CompleteAndVerify(IGraphicsCommandBuffer commands, int[]? expectedChannels = null)
        {
            commands.Barrier(new TextureBarrierDesc { Texture = _target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyTextureToBuffer(new() { Texture = _target, Width = 64, Height = 16 }, new() { Buffer = _readback.SliceElements(0, _readback.Count), BytesPerRow = 256, RowsPerImage = 16 });
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = _readback.SliceElements(0, _readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
            commands.Finish();
            using IGraphicsSubmission submission = Device.Queue.Submit([commands]);
            submission.WaitAsync().GetAwaiter().GetResult();
            _readback.MapAsync().GetAwaiter().GetResult();
            byte[] pixels = new byte[4096];
            _readback.CopyTo(pixels);
            _readback.Unmap();
            int[] channel = expectedChannels ?? [0, 1, 0, 0, 2, 0, 1, 2];
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    int offset = ((y * 64) + x) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        Assert.Equal(channel[x / 8] == -1 || c == channel[x / 8] ? 255 : 0, pixels[offset + c]);
                    }

                    Assert.Equal(255, pixels[offset + 3]);
                }
            }
        }

        public void Dispose()
        {
            Table.Dispose();
            TableB.Dispose();
            DisposeKeepingTables();
        }

        public void DisposeKeepingTables()
        {
            DrawData.Dispose();
            _upload.Dispose();
            _mesh.Dispose();
            Sampler.Dispose();
            SamplerB.Dispose();
            foreach (IGraphicsTextureView view in Views)
            {
                view.Dispose();
            }

            foreach (IGraphicsTexture texture in Textures)
            {
                texture.Dispose();
            }

            _readback.Dispose();
            _view.Dispose();
            _target.Dispose();
            Pipeline.Dispose();
            PipelineB.Dispose();
            _fragment.Dispose();
            _vertex.Dispose();
            Device.Dispose();
        }
    }
}

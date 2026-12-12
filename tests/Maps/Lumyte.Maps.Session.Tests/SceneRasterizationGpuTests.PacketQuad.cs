using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Distinguishes actual rectangle quads from their conservative AABB fallback on the real GPU.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>The production vertex selects a smaller quad and retains its fallback for unstable transforms.</summary>
    /// <returns>The diagnostic path-selection and rasterized-area assertions.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task PacketActualQuadSelectsGeometryAndConservativeFallbackAsync()
    {
        using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var device = new ValidationDevice(raw);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var vertexArtifact = ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.distance-field-rect-batch-vertex.lshader");
        const string DiagnosticFragment = """
            struct DistanceFieldRectangleVaryings {
                float4 Position : SV_Position;
                float2 SourcePosition : TEXCOORD0;
                float2 ShapePosition : TEXCOORD1;
                float2 ViewportPosition : TEXCOORD2;
                nointerpolation float4 Color : TEXCOORD3;
                nointerpolation float4 ShapeBounds : TEXCOORD4;
                nointerpolation float4 ShapeDerivatives : TEXCOORD5;
                nointerpolation float4 SourceDerivatives : TEXCOORD6;
                nointerpolation float4 AtlasSource : TEXCOORD7;
                nointerpolation float4 Reconstruction : TEXCOORD8;
                nointerpolation float4 ViewportBounds : TEXCOORD9;
                nointerpolation float4 ViewportDerivatives : TEXCOORD10;
                nointerpolation float2 TextureSize : TEXCOORD11;
                nointerpolation uint4 Indices : TEXCOORD12;
            };
            [shader("fragment")]
            float4 main(DistanceFieldRectangleVaryings input) : SV_Target0
            {
                return (input.Indices.z & 131072u) != 0 ? float4(0,1,0,1) : float4(0,0,1,1);
            }
            """;
        ShaderArtifact fragmentArtifact = await new SlangShaderCompiler().CompileAsync(
            new()
            {
                Source = DiagnosticFragment,
                Stage = ShaderStage.Fragment,
                Target = device.Caps.ShaderTarget,
            },
            deadline.Token);
        using IGraphicsShader vertex = device.CreateShader(vertexArtifact);
        using IGraphicsShader fragment = device.CreateShader(fragmentArtifact);
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        DistanceFieldRectangleRecord2D rectangle = QuadDiagnosticRectangle();
        Matrix3x2 rotated = Matrix3x2.CreateRotation(MathF.PI / 4) * Matrix3x2.CreateTranslation(96, 96);
        byte[] actual = await RenderQuadDiagnosticAsync(device, pipeline, vertexArtifact, rectangle, rotated, enabled: true, deadline.Token);
        byte[] aabb = await RenderQuadDiagnosticAsync(device, pipeline, vertexArtifact, rectangle, rotated, enabled: false, deadline.Token);
        (int green, int blue) = QuadDiagnosticColors(actual);
        (int oldGreen, int oldBlue) = QuadDiagnosticColors(aabb);
        Assert.True(green > 0, "The production vertex must select the actual quad for the long rotated rectangle.");
        Assert.Equal(0, blue);
        Assert.Equal(0, oldGreen);
        Assert.True(oldBlue > 0);
        Assert.True(green < oldBlue * 0.7, $"Expected reduced rasterized area, actual={green}, AABB={oldBlue}.");

        // Reflecting the shape changes triangle winding. The normal draw's Cull.None
        // must retain the same reduced geometry on both sides of the determinant.
        Matrix3x2 reflected = Matrix3x2.CreateScale(-1, 1) * rotated;
        (int reflectedGreen, int reflectedBlue) = QuadDiagnosticColors(await RenderQuadDiagnosticAsync(device, pipeline, vertexArtifact, rectangle, reflected, enabled: true, deadline.Token));
        Assert.True(reflectedGreen > 0);
        Assert.Equal(0, reflectedBlue);

        Matrix3x2 unstable = Matrix3x2.CreateScale(0.0001f, 1) * Matrix3x2.CreateTranslation(96, 96);
        (int fallbackGreen, int fallbackBlue) = QuadDiagnosticColors(await RenderQuadDiagnosticAsync(device, pipeline, vertexArtifact, rectangle, unstable, enabled: true, deadline.Token));
        Assert.Equal(0, fallbackGreen);
        Assert.True(fallbackBlue > 0, "An unstable but visible transform must retain the old AABB geometry.");
    }

    private static DistanceFieldRectangleRecord2D QuadDiagnosticRectangle() => new(
        new(-56, -4, 56, 4),
        new(1, 0, 0, 0),
        new(0, 1, 0, BitConverter.UInt32BitsToSingle(64)),
        new(-56, -4, 112, 8),
        new(1, 0, 0, 0),
        new(0, 1, 0, 0),
        new(0, 0, 1, 1),
        new(1, 1, 8, 0),
        Vector4.One);

    private static (int Green, int Blue) QuadDiagnosticColors(byte[] pixels)
    {
        int green = 0, blue = 0;
        for (int offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] == 0)
            {
                continue;
            }

            Assert.Equal(0, pixels[offset]);
            Assert.Equal(255, pixels[offset + 3]);
            if (pixels[offset + 1] == 255 && pixels[offset + 2] == 0)
            {
                green++;
            }
            else
            {
                Assert.Equal(0, pixels[offset + 1]);
                Assert.Equal(255, pixels[offset + 2]);
                blue++;
            }
        }

        return (green, blue);
    }

    private static async Task<byte[]> RenderQuadDiagnosticAsync(
        IGraphicDevice device,
        IGraphicsPipeline pipeline,
        ShaderArtifact artifact,
        DistanceFieldRectangleRecord2D rectangle,
        Matrix3x2 placement,
        bool enabled,
        CancellationToken token)
    {
        TextureDesc description = new() { Width = 192, Height = 192, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture target = device.CreateTexture(description);
        using IGraphicsTextureView targetView = target.CreateView();
        using IGraphicsTexture atlas = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination });
        using IGraphicsTextureView atlasView = atlas.CreateView();
        using IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear });
        uint atlasPitch = device.GetTextureCopyLayout(atlas.Format).BytesPerRowAlignment;
        using IGraphicsBuffer<byte> atlasUpload = device.CreateBuffer<byte>(new() { Count = atlasPitch, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        await atlasUpload.MapAsync(token);
        byte[] atlasPixels = new byte[atlasPitch];
        atlasPixels.AsSpan(0, 4).Fill(255);
        atlasUpload.CopyFrom(atlasPixels);
        atlasUpload.Unmap();
        using var records = new QuadDiagnosticBuffer<DistanceFieldRectangleRecord2D>(device, artifact);
        using var bindings = new QuadDiagnosticBuffer<DistanceFieldBinding2D>(device, artifact);
        using var ranges = new QuadDiagnosticBuffer<DistanceFieldRectangleRange2D>(device, artifact);
        using var plan = new ArgumentTablePlan(device);
        ShaderResources resources = plan.CreateShaderResources();
        plan.ConfigureExecution(resources, 1);
        IGpuRef<DistanceFieldRectangleRecord2D>? recordReference = null;
        IGpuRef<DistanceFieldBinding2D>? bindingReference = null;
        IGpuRef<DistanceFieldRectangleRange2D>? rangeReference = null;
        IGpuRef<IGraphicsTextureView>? textureReference = null;
        IGpuRef<IGraphicsSampler>? samplerReference = null;
        resources.RegisterBuffer(records.Data.SliceElements(0, 1), value => recordReference = value);
        resources.RegisterBuffer(bindings.Data.SliceElements(0, 1), value => bindingReference = value);
        resources.RegisterBuffer(ranges.Data.SliceElements(0, 1), value => rangeReference = value);
        resources.RegisterTexture(atlasView, value => textureReference = value);
        resources.RegisterSampler(sampler, value => samplerReference = value);
        plan.MaterializeResources([resources], token);
        await records.WriteAsync(rectangle, token);
        await bindings.WriteAsync(new(textureReference!, samplerReference!), token);
        var range = new DistanceFieldRectangleRange2D(recordReference!, bindingReference!, 1, 1, new(description.Width, description.Height), Vector2.Zero, 0, 2)
        {
            PlacementLinear = new(placement.M11, placement.M12, placement.M21, placement.M22),
            PlacementOffset = new(placement.M31, placement.M32, 0, 0),
            ViewportLinear = new(1, 0, 0, 1),
            ViewportBounds = new(0, 0, description.Width, description.Height),
        };
        await ranges.WriteAsync(range, token);
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = atlasUpload.SliceElements(0, atlasPitch), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.Barrier(new TextureBarrierDesc { Texture = atlas, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = default, After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
        commands.CopyBufferToTexture(new() { Buffer = atlasUpload.SliceElements(0, atlasPitch), BytesPerRow = atlasPitch, RowsPerImage = 1 }, new() { Texture = atlas, Width = 1, Height = 1 });
        commands.Barrier(new TextureBarrierDesc { Texture = atlas, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) });
        records.Copy(commands);
        bindings.Copy(commands);
        ranges.Copy(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
        IRenderEncoder encoder = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = targetView, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
        try
        {
            encoder.SetPipeline(pipeline);
            encoder.SetRenderState(new() { Rasterization = new() { Cull = CullMode.None }, ColorTargets = [new()] });
            encoder.SetViewport(new(0, 0, description.Width, description.Height, 0, 1));
            encoder.SetScissor(new(0, 0, description.Width, description.Height));
            encoder.SetBlendConstant(default);
            encoder.SetStencilReference(0);
            var arguments = new DistanceFieldRectangleBatch2D(rangeReference!, 0, 1, 1) { Reserved = enabled ? 1u : 0u };
            resources.Draw(encoder, in arguments, 6, 1);
        }
        finally
        {
            encoder.End();
        }

        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync(token);
        return await PixelsAsync(device, target);
    }

    private sealed class QuadDiagnosticBuffer<T> : IDisposable
        where T : struct, IShaderArguments
    {
        private readonly IGraphicsShaderDataBuffer<T> _upload;

        internal QuadDiagnosticBuffer(IGraphicDevice device, ShaderArtifact artifact)
        {
            _upload = device.CreateShaderDataBuffer<T>(artifact, 1, MemoryPreference.Upload);
            try
            {
                Data = device.CreateShaderDataBuffer<T>(artifact, 1);
            }
            catch
            {
                _upload.Dispose();
                throw;
            }
        }

        internal IGraphicsShaderDataBuffer<T> Data { get; }

        public void Dispose()
        {
            Data.Dispose();
            _upload.Dispose();
        }

        internal async Task WriteAsync(T value, CancellationToken token)
        {
            await _upload.MapAsync(token);
            try
            {
                _upload.CopyFrom([value]);
            }
            finally
            {
                _upload.Unmap();
            }
        }

        internal void Copy(IGraphicsCommandBuffer commands)
        {
            commands.Barrier(new ShaderDataBufferBarrierDesc<T> { Buffer = _upload.SliceElements(0, 1), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.Barrier(new ShaderDataBufferBarrierDesc<T> { Buffer = Data.SliceElements(0, 1), Before = default, After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
            commands.CopyBuffer(_upload.SliceElements(0, 1), Data.SliceElements(0, 1));
            commands.Barrier(new ShaderDataBufferBarrierDesc<T> { Buffer = Data.SliceElements(0, 1), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) });
        }
    }
}

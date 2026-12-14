using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class MeshPipelineTests
{
    /// <summary>Executes a mesh PSO on explicitly enabled hardware and verifies rasterized pixels.</summary>
    /// <param name="useTask">Whether an amplification shader launches the mesh group.</param>
    /// <returns>The asynchronous GPU readback verification.</returns>
    [Trait("Execution", "Gpu")]
    [AgilityTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HardwareMeshTriangleAsync(bool useTask)
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        Assert.True((device.Caps.Features & GraphicsFeatures.MeshShader) != 0, "This opt-in test requires mesh-capable hardware, not WARP.");
        const string Source = """
            struct Vertex { float4 position : SV_Position; };
            [shader("mesh")][numthreads(1,1,1)][outputtopology("triangle")]
            void main(out vertices Vertex vertices[3], out indices uint3 triangles[1])
            {
                SetMeshOutputCounts(3,1);
                vertices[0].position=float4(-1,-1,0,1);
                vertices[1].position=float4(-1,3,0,1);
                vertices[2].position=float4(3,-1,0,1);
                triangles[0]=uint3(0,1,2);
            }
            """;
        var compiler = new SlangShaderCompiler();
        string meshSource = useTask ? "struct Payload { uint value; };\n" + Source.Replace("void main(out vertices", "void main(in payload Payload payload, out vertices", StringComparison.Ordinal).Replace("SetMeshOutputCounts(3,1);", "SetMeshOutputCounts(payload.value == 1 ? 3 : 0,1);", StringComparison.Ordinal) : Source;
        using IGraphicsShader? task = useTask ? device.CreateShader(await compiler.CompileAsync(new() { Source = "struct Payload { uint value; }; groupshared Payload payload; [shader(\"amplification\")][numthreads(1,1,1)] void main() { payload.value=1; DispatchMesh(1,1,1,payload); }", Stage = ShaderStage.Task, Target = ShaderTarget.Dxil })) : null;
        using IGraphicsShader mesh = device.CreateShader(await compiler.CompileAsync(new() { Source = meshSource, Stage = ShaderStage.Mesh, Target = ShaderTarget.Dxil }));
        using IGraphicsShader fragment = device.CreateShader(await compiler.CompileAsync(new() { Source = "float4 main() : SV_Target { return float4(1,0,0,1); }", Stage = ShaderStage.Fragment, Target = ShaderTarget.Dxil }));
        using IMeshPipeline pipeline = device.CreateMeshPipeline(new() { MeshShader = mesh, TaskShader = task, FragmentShader = fragment });
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 1024, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, Before = default, AfterState = TextureState.ColorAttachment, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
        render.SetPipeline(pipeline);
        render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
        render.SetViewport(new(0, 0, 4, 4, 0, 1));
        render.SetScissor(new(0, 0, 4, 4));
        render.SetBlendConstant(new(0, 0, 0, 0));
        render.SetStencilReference(0);
        Assert.Throws<InvalidOperationException>(() => render.Draw(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => render.DrawMeshTasks(0));
        render.DrawMeshTasks(1);
        render.End();
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = 4, Height = 4 }, new() { Buffer = readback.SliceElements(0, 1024), BytesPerRow = 256, RowsPerImage = 4 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, 1024), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] pixels = new byte[1024];
        readback.CopyTo(pixels);
        readback.Unmap();
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                Assert.Equal(new byte[] { 255, 0, 0, 255 }, pixels.AsSpan((y * 256) + (x * 4), 4).ToArray());
            }
        }
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.UI;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Deterministic retain, reservation and generation ownership checks.</summary>
public sealed partial class SessionTests
{
    /// <summary>Executes real Vulkan drawing and readback for holes and ordered road passes.</summary>
    /// <returns>Actual GPU completion and analytic interior pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task VulkanMapPixelsAsync()
    {
        await using var memory = new MemoryManager();
        var stage = new Stage();
        stage.CompleteGeometry();
        await using var manager = new ResourceManager("gpu-map", new Source(), [stage], memory, new Runtime());
        var style = new MapStyle("test", "v1", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 1)), new("roads", new(1, 0, 0, 1), new StrokeStyle2D { Width = 8 }), new("roads", new(1, 1, 1, 1), new StrokeStyle2D { Width = 4 })]);
        await using var session = new MapSession(manager, new Tiles(), style, new(), [new(1, 0, 0)]);
        session.SetCamera(new(-90, 66.51326044311186, 1));
        session.SetViewport(new(64, 64));
        await AdoptAsync(session);
        var canvas = new Canvas2D();
        canvas.Begin();
        session.Record(canvas);
        DrawList2D list = canvas.End();
        using var device = VulkanDevice.Create();
        using IGraphicsTexture target = device.CreateTexture(new() { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using PreparedDraw2D prepared = await renderer.PrepareAsync(list, new() { View = view, LoadOp = AttachmentLoadOp.Clear });
        uint alignment = device.GetTextureCopyLayout(TextureFormat.Rgba8Srgb).BytesPerRowAlignment;
        uint pitch = ((256 + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * 64, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = default, BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, After = color });
        prepared.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copyRead });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = 64, Height = 64 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = 64 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] pixels = new byte[readback.Count];
        readback.CopyTo(pixels);
        readback.Unmap();

        // Tile-space polygon shell surrounds a narrow central hole; roads cross that hole.
        int center = (int)((32 * pitch) + (32 * 4));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, pixels[center..(center + 4)]);
        int hole = (int)((20 * pitch) + (32 * 4));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, pixels[hole..(hole + 4)]);
        int shell = (int)((20 * pitch) + (8 * 4));
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, pixels[shell..(shell + 4)]);
        await File.WriteAllBytesAsync("/tmp/lumyte-map-gpu-rgba.bin", pixels);
        using var surface = new UiSurface(new MapView { Session = session, ClipToBounds = true });
        surface.SetViewport(new(64, 64));
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        Assert.Equal(1, scene.LastRecordingCount);
        scene.Update();
        Assert.Equal(0, scene.LastRecordingCount);
        using DrawingSceneReadLease2D borrow = scene.Borrow();
        using PreparedDrawingFrame2D retained = await renderer.PrepareAsync(borrow, new() { View = view, LoadOp = AttachmentLoadOp.Clear });
        using IGraphicsCommandBuffer retainedCommands = device.CreateCommandBuffer(new());
        retainedCommands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopySource, AfterState = TextureState.ColorAttachment, Before = copyRead, After = color });
        retained.Record(retainedCommands);
        retainedCommands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copyRead });
        retainedCommands.CopyTextureToBuffer(new() { Texture = target, Width = 64, Height = 64 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = 64 });
        retainedCommands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        retainedCommands.Finish();
        using IGraphicsSubmission retainedSubmission = device.Queue.Submit([retainedCommands]);
        retained.AttachSubmission(retainedSubmission);
        await retainedSubmission.WaitAsync();
        await readback.MapAsync();
        byte[] retainedPixels = new byte[readback.Count];
        readback.CopyTo(retainedPixels);
        readback.Unmap();
        retainedCommands.Dispose();
        retained.Retire();
        Assert.Equal(pixels, retainedPixels);
    }
}

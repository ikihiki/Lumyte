using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Retains scene-node pages using explicit revisions and GPU-completed session execution.</summary>
public sealed partial class DrawingRenderer2D
{
    /// <summary>Declares a guarded scene using stable node pages. Keep the lease alive through asynchronous recording preparation.</summary>
    /// <param name="pipeline">The bound session's retained receiving graph.</param>
    /// <param name="scene">The guarded scene revision.</param>
    /// <param name="target">The current external or linked destination.</param>
    /// <param name="resources">Borrowed drawing services.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene, DrawingTarget2D target, DrawingPipelineResources2D resources, CancellationToken cancellationToken = default)
        => AppendScene(pipeline, scene, target, resources, cancellationToken, null);

    /// <summary>Draws a retained scene to a borrowed texture and transitions the output for sampling after rendering.</summary>
    /// <param name="pipeline">The bound session's receiving graph.</param>
    /// <param name="scene">The guarded scene revision, held through GPU completion.</param>
    /// <param name="target">The borrowed renderable and sampleable texture.</param>
    /// <param name="resources">Borrowed drawing services.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    public void AppendSampleable(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene, DrawingTarget2D target, DrawingPipelineResources2D resources, CancellationToken cancellationToken = default)
        => AppendSampleable(pipeline, scene, target, resources, Range.All, cancellationToken);

    /// <summary>Draws a painter-order slice of a retained scene and transitions the destination for sampling.</summary>
    /// <param name="pipeline">The bound session's receiving graph.</param>
    /// <param name="scene">The same guarded scene revision for every slice.</param>
    /// <param name="target">The borrowed destination. Load prior pixels when continuing a slice.</param>
    /// <param name="resources">Borrowed drawing services.</param>
    /// <param name="entries">The half-open range of scene entries to draw, in painter order, including invisible entries in the indexing.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    public void AppendSampleable(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene, DrawingTarget2D target, DrawingPipelineResources2D resources, Range entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(target);
        if ((target.Description.Usage & TextureUsage.Sampled) == 0)
        {
            throw new ArgumentException("The prepared scene target must support sampling.", nameof(target));
        }

        IReadOnlyList<DrawingSceneEntry2D> source = ((IDrawingSceneSource2D)scene).Entries;
        (int start, int count) = entries.GetOffsetAndLength(source.Count);
        HashSet<DrawingNodeId2D>? selected = count == source.Count ? null : source.Skip(start).Take(count).Select(entry => entry.Node).ToHashSet();
        AppendScene(pipeline, scene, target, resources, cancellationToken, selected is null ? null : entry => selected.Contains(entry.Node));
        GraphicsPipelineTexture image = target.Image.Linked ?? pipeline.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        TransitionToSampled(pipeline, image);
    }

    /// <summary>Draws selected scene nodes in painter order into a tile, then copies its pixels into a sampleable destination in the same submission.</summary>
    /// <param name="pipeline">The bound session's receiving graph.</param>
    /// <param name="scene">The guarded scene revision.</param>
    /// <param name="tile">The borrowed scratch render target. Its pixel origin positions the scene inside the tile.</param>
    /// <param name="destination">The borrowed destination. Set its load operation to clear on the first tile.</param>
    /// <param name="region">The destination pixel rectangle copied from the top left of the scratch tile.</param>
    /// <param name="nodes">Selected scene nodes from the guarded revision.</param>
    /// <param name="resources">Borrowed drawing services.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    public void AppendTile(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene, DrawingTarget2D tile, DrawingTarget2D destination, ScissorRect region, IReadOnlySet<DrawingNodeId2D> nodes, DrawingPipelineResources2D resources, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(nodes);
        DrawingRecordCompiler2D.ValidateTarget(destination);
        if ((tile.Description.Usage & TextureUsage.CopySource) == 0
            || (destination.Description.Usage & (TextureUsage.CopyDestination | TextureUsage.Sampled)) != (TextureUsage.CopyDestination | TextureUsage.Sampled)
            || tile.Description.Format != destination.Description.Format || region.Width == 0 || region.Height == 0
            || region.Width > tile.Description.Width || region.Height > tile.Description.Height
            || (ulong)region.X + region.Width > destination.Description.Width || (ulong)region.Y + region.Height > destination.Description.Height)
        {
            throw new ArgumentException("The tile copy must fit both compatible render targets.", nameof(region));
        }

        AppendScene(pipeline, scene, tile with { TileScissor = new(0, 0, region.Width, region.Height) }, resources, cancellationToken, entry => nodes.Contains(entry.Node));
        GraphicsPipelineTexture source = tile.Image.Linked ?? pipeline.GetOrImportTexture(tile.Image.Texture, tile.Image.InitialState, tile.Image.InitialScope);
        GraphicsPipelineTexture output = destination.Image.Linked ?? pipeline.GetOrImportTexture(destination.Image.Texture, destination.Image.InitialState, destination.Image.InitialScope);
        if (destination.LoadOp == AttachmentLoadOp.Clear)
        {
            LRgba<float> color = destination.ClearColor.ToLinear<float>().PremultiplyLinear<float>();
            pipeline.AddPass("drawing2d.tiles-clear", context =>
            {
                using GraphicsPipelineRenderEncoder render = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = output, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
            }).UseTexture(output, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
        }

        pipeline.AddPass("drawing2d.tile-copy", context =>
        {
            context.Commands.CopyTexture(
                new() { Texture = context.GetTexture(source), Width = region.Width, Height = region.Height },
                new() { Texture = context.GetTexture(output), OriginX = region.X, OriginY = region.Y, Width = region.Width, Height = region.Height });
        }).UseTexture(source, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead))
            .UseTexture(output, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
        TransitionToSampled(pipeline, output);
    }

    internal void ValidateRetainedAdmission(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene)
    {
        ValidateAdmission(pipeline);
        if (!pipeline.SessionOwned)
        {
            throw new NotSupportedException("Retained scenes require bound session execution.");
        }

        _ = scene.Revision;
    }

    private static void TransitionToSampled(GraphicsPipelineBuilder pipeline, GraphicsPipelineTexture image)
    {
        GraphicsPipelinePass transition = pipeline.AddPass("drawing2d.sampleable-scene", static _ => { });
        transition.UseTextureAccess(image, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead), false);
        transition.KeepAlive();
    }

    private void AppendScene(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene, DrawingTarget2D target, DrawingPipelineResources2D resources, CancellationToken cancellationToken, Predicate<DrawingSceneEntry2D>? select)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(resources);
        ValidateRetainedAdmission(pipeline, scene);
        DrawingRecordCompiler2D.ValidateTarget(target);
        resources.ValidateDevice(pipeline.Device!);
        cancellationToken.ThrowIfCancellationRequested();
        if (target.Image.Linked is { } linked)
        {
            pipeline.CheckResource(linked);
        }

        InScope(pipeline, () =>
        {
            _policy.AppendScene(pipeline, scene, target, resources, _capabilities, cancellationToken, select);
            return true;
        });
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Scene-node revision ownership; node identities select placements, never descriptor/graph hashes.</summary>
internal sealed class DrawingRetainedSceneState(GraphicsRendererStorage owner) : IGraphicsRendererRetainedState
{
    private readonly Dictionary<DrawingNodeId2D, Node> _nodes = [];
    private readonly IDisposable _budget = owner.ReserveRecording();
    private IGraphicsCommandBuffer? _recorded;
    private bool _successful;
    private bool _admitted;

    public void Dispose()
    {
        while (_nodes.Count != 0)
        {
            KeyValuePair<DrawingNodeId2D, Node> last = _nodes.Last();
            last.Value.Dispose();
            _nodes.Remove(last.Key);
            _nodes.TrimExcess();
        }

        _budget.Dispose();
    }

    public void Recorded(IGraphicsCommandBuffer commands)
    {
        if (_admitted)
        {
            _recorded = commands;
            _successful = true;
            _admitted = false;
        }
    }

    public bool Complete(IGraphicsCommandBuffer commands)
    {
        if (_successful && ReferenceEquals(_recorded, commands))
        {
            foreach (Node node in _nodes.Values)
            {
                node.Commit();
            }

            _successful = false;
            _recorded = null;
            return true;
        }

        return false;
    }

    internal void Append(GraphicsPipelineBuilder builder, DrawingSceneReadLease2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token)
    {
        _successful = false;
        _admitted = true;
        _recorded = null;
        IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)source).Entries;
        var present = new HashSet<DrawingNodeId2D>();
        foreach (DrawingSceneEntry2D entry in entries)
        {
            present.Add(entry.Node);
        }

        foreach (DrawingNodeId2D removed in _nodes.Keys.Where(node => !present.Contains(node)).ToArray())
        {
            _nodes[removed].Dispose();
            _nodes.Remove(removed);
            _nodes.TrimExcess();
        }

        GraphicsPipelineTexture texture = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        if (target.LoadOp == AttachmentLoadOp.Clear)
        {
            LRgba<double> color = target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
            builder.AddPass("drawing2d.retained-clear", context =>
            {
                using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = texture, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
                encoder.End();
            }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
        }

        foreach (DrawingSceneEntry2D entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (!_nodes.TryGetValue(entry.Node, out Node? node))
            {
                node = new(owner.CreateIndependent());
                _nodes.Add(entry.Node, node);
            }

            node.Append(builder, entry, target with { LoadOp = AttachmentLoadOp.Load }, resources, caps, token);
        }
    }

    private sealed class Node(GraphicsRendererStorage data) : IDisposable
    {
        private DrawingRecordCompilation2D? _definition;
        private IGraphicsTextureView[] _views = [];
        private IDisposable? _snapshotBudget;
        private IDisposable? _resources;
        private ulong _content;
        private ulong _property;
        private ulong _committedContent;
        private ulong _committedProperty;
        private bool _committed;
        private bool _prepared;

        public void Dispose()
        {
            data.Release();
            _resources?.Dispose();
            _resources = null;
            _snapshotBudget?.Dispose();
            _snapshotBudget = null;
            _views = [];
            _definition = null;
        }

        internal void Commit()
        {
            if (!_prepared)
            {
                return;
            }

            _committedContent = _content;
            _committedProperty = _property;
            _committed = true;
        }

        internal void Append(GraphicsPipelineBuilder builder, DrawingSceneEntry2D entry, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token)
        {
            bool geometryChanged = _definition is null || _definition.Target.Description != target.Description || _definition.Target.PixelScale != target.PixelScale || _definition.Target.PixelOrigin != target.PixelOrigin;
            bool changed = geometryChanged || _content != entry.ContentRevision || _property != entry.PropertyRevision;
            if (changed)
            {
                _committed = false;
                DrawList2D transformed = Renderer2D.TransformPages([entry.Content], entry.Transform, entry.Clips);
                var views = new List<IGraphicsTextureView>();
                DrawingRecordCompilation2D definition = DrawingRecordCompiler2D.Compile(transformed, target, caps, token, (_, view) => views.Add(view));
                _resources?.Dispose();
                _resources = null;
                _snapshotBudget?.Dispose();
                _snapshotBudget = null;
                _definition = null;
                _views = [];
                long bytes = 256;
                foreach (DrawingPageAnalysis2D page in definition.Pages)
                {
                    bytes = checked(bytes + Bytes(page.Records) + (page.Numeric.LongLength * 16) + Bytes(page.Paints) + Bytes(page.Clips) + Bytes(page.Images) + Bytes(page.Masks) + (page.References.LongLength * 128));
                }

                _snapshotBudget = data.ReserveRecording(bytes);
                _resources = ImageResourceRegistry2D.Retain([entry.Content]);
                _definition = definition;
                _views = views.ToArray();
                _content = entry.ContentRevision;
                _property = entry.PropertyRevision;
            }

            _prepared = false;
            bool clean = _committed && _committedContent == _content && _committedProperty == _property;
            data.Begin();
            data.RetainedMode = true;
            data.PreserveContent = clean;
            data.RetainedView = (texture, desc) => _views.First(view => ReferenceEquals(view.Texture, texture) && view.Info.BaseMipLevel == desc.BaseMipLevel && view.Info.BaseArrayLayer == desc.BaseArrayLayer && view.Info.MipLevelCount == desc.MipLevelCount && view.Info.ArrayLayerCount == desc.ArrayLayerCount);
            GraphicsRendererStorage? previous = builder.RendererStorage;
            builder.RendererStorage = data;
            try
            {
                GraphicsInputStage<DrawingFrameInput2D, DrawInput> input = DrawingStages.RetainedInputStage(_definition!, clean, () => _prepared = true);
                var author = new GraphicsPipelineTemplateBuilder();
                GraphicsValue<DrawOutput> output = DrawingPipelineBuilder2D.Standard(author, author.Input(input));
                using GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> template = author.Compile<DrawingFrameInput2D, DrawOutput>(output);
                DrawingTextureInput2D[] images = _views.Select(view => new DrawingTextureInput2D(view.Texture, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead))).ToArray();
                builder.Invoke(template, new DrawingFrameInput2D(target.Image, images, resources), target.Image.Linked is { IsTransient: true } ? GraphicsOutputSelection.None : GraphicsOutputSelection.All);
            }
            finally
            {
                builder.RendererStorage = previous;
            }
        }

        private static long Bytes<T>(T[] values)
            where T : struct, IShaderArguments => checked(values.LongLength * T.TransferSize);
    }
}

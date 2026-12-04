using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Admits fixed adapter command recipes without reopening the pipeline graph author API.</summary>
public static partial class RenderGraphInputImports
{
    /// <summary>Declares a single clear using an exact view recipe and a stage-local linked input.</summary>
    /// <param name="builder">The receiving execution builder.</param>
    /// <param name="texture">The existing graph-local image.</param>
    /// <param name="color">The immutable clear value.</param>
    /// <param name="name">The static pass name.</param>
    public static void ClearTexture(GraphicsPipelineBuilder builder, GraphicsPipelineTexture texture, ClearColor color, string name = "clear")
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(texture);
        var graph = new RenderGraphTemplateBuilder();
        var descriptor = GraphicsResourceDescriptor.Texture(texture.Description);
        GraphicsTemplateTexture symbol = graph.InputTexture(texture.Description, "target");
        var linked = new GraphicsLinkedTextureField<GraphicsPipelineTexture>("target", descriptor, value => value);
        GraphicsResourceField<GraphicsResourceValue<IGraphicsTexture>, IGraphicsTexture> field = graph.TextureField<GraphicsResourceValue<IGraphicsTexture>>(symbol, value => value);
        var contract = new GraphicsStageContract<GraphicsPipelineTexture, GraphicsResourceValue<IGraphicsTexture>>(new([linked]), new([field]), [new(field, GraphicsResourceSource.Field(linked))], [], GraphicsStageEffects.None, inputProjection: projection => projection.Resource(linked));
        TextureViewDesc view = GraphicsViewRecipe.Normalize(texture.Description, null);
        graph.AddPass(name, context =>
        {
            IRenderEncoder encoder = context.Commands.BeginRenderPass(new()
            {
                ColorAttachments = [new() { View = context.CreateTextureView(symbol, view), LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = color }],
            });
            encoder.End();
        }).UseTexture(symbol, view, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
        using GraphicsPipelineTemplate<GraphicsPipelineTexture, RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<GraphicsPipelineTexture, GraphicsResourceValue<IGraphicsTexture>>(contract));
        builder.Invoke(template, texture, GraphicsOutputSelection.None);
    }

    /// <summary>Declares a texture readback and final HostRead scope using a normal typed adapter invocation.</summary>
    /// <param name="builder">The receiving execution builder.</param>
    /// <param name="texture">The graph-local source.</param>
    /// <param name="readback">The borrowed native destination.</param>
    /// <param name="width">The positive copied width.</param>
    /// <param name="height">The positive copied height.</param>
    /// <param name="pitch">The explicit row pitch.</param>
    /// <param name="name">The static pass name.</param>
    public static void ReadbackTexture(GraphicsPipelineBuilder builder, GraphicsPipelineTexture texture, IGraphicsBuffer<byte> readback, uint width, uint height, uint pitch, string name = "readback")
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(readback);
        ArgumentOutOfRangeException.ThrowIfZero(width);
        ArgumentOutOfRangeException.ThrowIfZero(height);
        ulong count = checked((ulong)pitch * height);
        if (count == 0 || count > readback.Count || width > texture.Description.Width || height > texture.Description.Height)
        {
            throw new ArgumentException("Readback dimensions exceed the static resource descriptors.");
        }

        var graph = new RenderGraphTemplateBuilder();
        GraphicsTemplateTexture source = graph.InputTexture(texture.Description, "source");
        var destinationDescription = new BufferDesc<byte> { Count = readback.Count, Memory = readback.Memory, Usage = readback.Usage };
        GraphicsTemplateBuffer<byte> destination = graph.InputBuffer(destinationDescription, "destination");
        var linked = new GraphicsLinkedTextureField<(GraphicsPipelineTexture Source, IGraphicsBuffer<byte> Destination)>("source", GraphicsResourceDescriptor.Texture(texture.Description), frame => frame.Source);
        var native = new GraphicsNativeResourceField<(GraphicsPipelineTexture Source, IGraphicsBuffer<byte> Destination), IGraphicsBuffer<byte>>("destination", GraphicsResourceDescriptor.Buffer(destinationDescription), frame => frame.Destination, _ => new(TextureState.Undefined, default));
        GraphicsResourceField<(GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsBuffer<byte>> Destination), IGraphicsTexture> sourceField = graph.TextureField<(GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsBuffer<byte>> Destination)>(source, values => values.Source);
        GraphicsResourceField<(GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsBuffer<byte>> Destination), IGraphicsBuffer<byte>> destinationField = graph.BufferField<(GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsBuffer<byte>> Destination), byte>(destination, values => values.Destination);
        var contract = new GraphicsStageContract<(GraphicsPipelineTexture Source, IGraphicsBuffer<byte> Destination), (GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsBuffer<byte>> Destination)>(new([linked, native]), new([sourceField, destinationField]), [new(sourceField, GraphicsResourceSource.Field(linked)), new(destinationField, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => (projection.Resource(linked), projection.Resource(native)));
        graph.AddPass(name, context => context.Commands.CopyTextureToBuffer(new() { Texture = context.GetTexture(source), Width = width, Height = height }, new() { Buffer = context.GetBuffer(destination).SliceElements(0, count), BytesPerRow = pitch, RowsPerImage = height }))
            .UseTexture(source, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead))
            .UseBuffer(destination, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
        graph.ExportBuffer(destination, new(PipelineStage.Host, ResourceAccess.HostRead));
        using GraphicsPipelineTemplate<(GraphicsPipelineTexture Source, IGraphicsBuffer<byte> Destination), RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<(GraphicsPipelineTexture Source, IGraphicsBuffer<byte> Destination), (GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsBuffer<byte>> Destination)>(contract));
        builder.Invoke(template, (texture, readback), GraphicsOutputSelection.None);
    }
}

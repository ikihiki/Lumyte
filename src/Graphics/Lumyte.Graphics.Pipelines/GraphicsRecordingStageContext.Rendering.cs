using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Records through declared logical attachments and existing prepared argument bindings.</summary>
public sealed partial class GraphicsRecordingStageContext
{
    /// <summary>Creates a plan-owned view without transferring its lifetime to the stage callback.</summary>
    /// <param name="texture">The declared logical texture.</param>
    /// <param name="description">The immutable view recipe, or the backend default.</param>
    /// <returns>A borrowed view retained through GPU completion and plan retirement.</returns>
    public IGraphicsTextureView CreateTextureView(GraphicsResourceValue<IGraphicsTexture> texture, TextureViewDesc? description = null)
    {
        Check();
        GraphicsLogicalResource resource = _scope.View(texture, description);
        return _context.Context.CreateTextureView(_context.Texture((GraphicsTemplateTexture)resource.Symbol), GraphicsViewRecipe.Normalize((TextureDesc)resource.Descriptor.Recipe, description));
    }

    /// <summary>Begins scoped recording with checked logical attachments and plan-owned views.</summary>
    /// <param name="description">The logical attachment operations.</param>
    /// <returns>The scoped encoder selecting this stage's prepared argument bindings.</returns>
    public GraphicsPipelineRenderEncoder BeginRenderPass(GraphicsStageRenderPassDesc description)
    {
        Check();
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(description.ColorAttachments);
        if (description.ColorAttachments.Count > GraphicsViewRecipe.MaximumViews)
        {
            throw new ArgumentException("Attachment declaration budget exceeded.", nameof(description));
        }

        GraphicsStageColorAttachmentDesc[] colors = description.ColorAttachments.ToArray();
        GraphicsStageDepthStencilAttachmentDesc? depth = description.DepthStencilAttachment;
        return _context.Context.BeginRenderPass(new()
        {
            Label = description.Label,
            ColorAttachments = colors.Select(color => new GraphicsPipelineColorAttachmentDesc
            {
                Texture = Texture(color.Texture, color.ViewDesc),
                ViewDesc = ViewDescription(color.Texture, color.ViewDesc),
                LoadOp = color.LoadOp,
                StoreOp = color.StoreOp,
                ClearValue = color.ClearValue,
            }).ToArray(),
            DepthStencilAttachment = depth is null ? null : new GraphicsPipelineDepthStencilAttachmentDesc
            {
                Texture = Texture(depth.Texture, depth.ViewDesc),
                ViewDesc = ViewDescription(depth.Texture, depth.ViewDesc),
                DepthLoadOp = depth.DepthLoadOp,
                DepthStoreOp = depth.DepthStoreOp,
                DepthClearValue = depth.DepthClearValue,
                StencilLoadOp = depth.StencilLoadOp,
                StencilStoreOp = depth.StencilStoreOp,
                StencilClearValue = depth.StencilClearValue,
            },
        });
    }

    /// <summary>Begins a scoped compute encoder using this stage's declared prepared bindings.</summary>
    /// <param name="label">The optional diagnostic label.</param>
    /// <returns>The callback-scoped compute encoder.</returns>
    public GraphicsPipelineComputeEncoder BeginComputePass(string? label = null)
    {
        Check();
        return _context.Context.BeginComputePass(label);
    }

    private TextureViewDesc ViewDescription(GraphicsResourceValue<IGraphicsTexture> texture, TextureViewDesc? description)
    {
        GraphicsLogicalResource resource = _scope.View(texture, description);
        return GraphicsViewRecipe.Normalize((TextureDesc)resource.Descriptor.Recipe, description);
    }

    private GraphicsPipelineTexture Texture(GraphicsResourceValue<IGraphicsTexture> texture, TextureViewDesc? description)
    {
        GraphicsLogicalResource resource = _scope.View(texture, description);
        return _context.Texture((GraphicsTemplateTexture)resource.Symbol);
    }
}

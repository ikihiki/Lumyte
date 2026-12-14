namespace Lumyte.Graphics.Pipelines;

/// <summary>Describes a render pass using graph-local attachment handles.</summary>
public sealed record GraphicsPipelineRenderPassDesc
{
    /// <summary>Gets an optional diagnostic label.</summary>
    public string? Label { get; init; }

    /// <summary>Gets the ordered logical color attachments.</summary>
    public IReadOnlyList<GraphicsPipelineColorAttachmentDesc> ColorAttachments { get; init; } = [];

    /// <summary>Gets the optional logical depth/stencil attachment.</summary>
    public GraphicsPipelineDepthStencilAttachmentDesc? DepthStencilAttachment { get; init; }
}

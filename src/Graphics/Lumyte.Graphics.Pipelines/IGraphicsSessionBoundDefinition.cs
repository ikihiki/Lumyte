namespace Lumyte.Graphics.Pipelines;

/// <summary>Exposes preflight lifetime validation without a dependency on a component assembly.</summary>
internal interface IGraphicsSessionBoundDefinition
{
    /// <summary>Gets the definition's isolated owner.</summary>
    GraphicsPipelineSessionScope SessionScope { get; }
}

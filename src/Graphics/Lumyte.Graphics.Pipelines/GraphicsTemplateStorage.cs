using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies typed symbolic storage and its immutable descriptor and binding recipe.</summary>
public abstract class GraphicsTemplateStorage
{
    private protected GraphicsTemplateStorage(GraphicsPipelineTemplateBuilder owner, int index, ulong count, string name, bool input)
    {
        Owner = owner;
        Index = index;
        Count = count;
        Name = name;
        IsInput = input;
    }

    /// <summary>Gets the declared element count.</summary>
    public ulong Count { get; }

    /// <summary>Gets the diagnostic name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether storage must be explicitly bound at invocation.</summary>
    public bool IsInput { get; }

    internal GraphicsPipelineTemplateBuilder Owner { get; }

    internal int Index { get; }

    internal abstract bool OwnsBinding(GraphicsTemplateParameter parameter);

    internal abstract GraphicsPipelineResource Instantiate(GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateParameter, object?> arguments);

    internal abstract void ValidateInput(GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateParameter, object?> arguments);

    internal abstract void Declare(GraphicsPipelinePass pass, GraphicsPipelineResource resource, ulong offset, ulong count, BarrierScope scope, bool discard, bool registerReference = true);

    internal abstract void ValidateUse(ulong offset, ulong count, BarrierScope scope, bool discard);

    internal abstract void Export(GraphicsPipelineBuilder builder, GraphicsPipelineResource resource, BarrierScope scope);
}

namespace Lumyte.Pipelines;

/// <summary>An immutable collection of state definitions.</summary>
public sealed class PipelineStateLayout
{
    internal PipelineStateLayout(object owner, StateDefinition[] definitions)
    {
        Owner = owner;
        Definitions = definitions;
    }

    internal object Owner { get; }

    internal StateDefinition[] Definitions { get; }
}

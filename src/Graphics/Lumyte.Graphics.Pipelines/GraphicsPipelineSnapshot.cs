namespace Lumyte.Graphics.Pipelines;

/// <summary>A detached immutable description for diagnostic adapters.</summary>
public sealed class GraphicsPipelineSnapshot
{
    internal GraphicsPipelineSnapshot(string name, long estimatedBytes, GraphicsPipelinePassInfo[] passes, GraphicsPipelineResourceInfo[] resources, GraphicsPipelineDependencyInfo[] dependencies, GraphicsPipelineBarrierInfo[] barriers)
    {
        Name = name;
        EstimatedBytes = estimatedBytes;
        Passes = Array.AsReadOnly(passes);
        Resources = Array.AsReadOnly(resources);
        Dependencies = Array.AsReadOnly(dependencies);
        Barriers = Array.AsReadOnly(barriers);
    }

    /// <summary>Gets the graph name.</summary>
    public string Name { get; }

    /// <summary>Gets the conservative retained metadata estimate used for capture budgeting.</summary>
    /// <remarks>Includes descriptions, arrays and referenced strings; excludes executable plans and native resources.</remarks>
    public long EstimatedBytes { get; }

    /// <summary>Gets all declared passes, including culled passes.</summary>
    public IReadOnlyList<GraphicsPipelinePassInfo> Passes { get; }

    /// <summary>Gets all resource lifetimes in the live execution order.</summary>
    public IReadOnlyList<GraphicsPipelineResourceInfo> Resources { get; }

    /// <summary>Gets ordering dependencies between live passes.</summary>
    public IReadOnlyList<GraphicsPipelineDependencyInfo> Dependencies { get; }

    /// <summary>Gets barriers in recording order, including final exports.</summary>
    public IReadOnlyList<GraphicsPipelineBarrierInfo> Barriers { get; }
}

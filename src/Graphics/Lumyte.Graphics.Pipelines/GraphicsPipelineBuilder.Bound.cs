namespace Lumyte.Graphics.Pipelines;

/// <summary>Admits concrete bound definitions through the ordinary typed execution engine.</summary>
public partial class GraphicsPipelineBuilder
{
    /// <summary>Consumes a bound template once, without a caller frame or replacement import table.</summary>
    /// <param name="template">The concrete bound definition.</param>
    /// <param name="outputs">The output root selection.</param>
    /// <returns>The admitted execution identities.</returns>
    public GraphicsPipelineTemplateInstance Invoke(GraphicsBoundPipelineTemplate template, GraphicsOutputSelection outputs = GraphicsOutputSelection.All)
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(template);
        if (!Enum.IsDefined(outputs))
        {
            throw new ArgumentOutOfRangeException(nameof(outputs));
        }

        return template.Admit(this, outputs);
    }
}

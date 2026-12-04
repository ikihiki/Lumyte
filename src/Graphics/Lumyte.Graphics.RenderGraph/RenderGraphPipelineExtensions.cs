using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides raw-source convenience over the ordinary graphics template insertion path.</summary>
internal static class RenderGraphPipelineExtensions
{
    /// <summary>Compiles an uncompiled author graph and inserts it through normal Invoke.</summary>
    /// <param name="builder">The final common plan builder.</param>
    /// <param name="source">The raw declaration source, never an already compiled template.</param>
    /// <param name="inputs">The explicit input bindings.</param>
    /// <param name="arguments">The typed per-invocation values, including explicit buffer inputs.</param>
    /// <returns>Fresh insertion identities and projected results.</returns>
    public static GraphicsPipelineTemplateInstance AddRenderGraph(this GraphicsPipelineBuilder builder, RenderGraphTemplateBuilder source, IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>? inputs = null, GraphicsTemplateArguments? arguments = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(source);
        if (!builder.IsBuilding)
        {
            throw new InvalidOperationException("The target builder is not building.");
        }

        if (inputs is not null)
        {
            foreach (GraphicsPipelineTexture texture in inputs.Values)
            {
                if (!builder.Contains(texture))
                {
                    throw new ArgumentException("Input belongs to another builder.", nameof(inputs));
                }
            }
        }

        source.ValidateInvocation(builder, inputs, arguments);
        using GraphicsPipelineTemplate template = source.Compile();
        return builder.Invoke(template, inputs, arguments);
    }
}

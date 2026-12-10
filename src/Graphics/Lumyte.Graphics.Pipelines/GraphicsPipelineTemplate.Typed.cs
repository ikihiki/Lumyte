namespace Lumyte.Graphics.Pipelines;

/// <summary>Freezes typed graphics topology and root acquisition without retaining frame resources.</summary>
/// <typeparam name="TFrame">The invocation frame type.</typeparam>
/// <typeparam name="TOutput">The output payload type.</typeparam>
public sealed class GraphicsPipelineTemplate<TFrame, TOutput> : IDisposable
{
    internal GraphicsPipelineTemplate(GraphicsPipelineTemplate definition, GraphicsTemplateParameter<GraphicsInvocationState> parameter, Func<TFrame, GraphicsInvocationAdmission> acquire, GraphicsTemplatePass? output, Action<GraphicsPipelineBuilder, GraphicsPipelineTemplateInstance>? selectOutputs = null, GraphicsDeclaredView[]? views = null, int cpuFields = 0)
    {
        Definition = definition;
        Parameter = parameter;
        Acquire = acquire;
        Output = output;
        SelectOutputs = selectOutputs;
        Views = views?.ToArray() ?? [];
        CpuFields = cpuFields;
    }

    /// <summary>Gets the statically declared stage count.</summary>
    public int PassCount => Definition.PassCount;

    /// <summary>Gets the statically declared texture count.</summary>
    public int TextureCount => Definition.TextureCount;

    internal GraphicsPipelineTemplate Definition { get; }

    internal GraphicsTemplateParameter<GraphicsInvocationState> Parameter { get; }

    internal Func<TFrame, GraphicsInvocationAdmission> Acquire { get; }

    internal GraphicsTemplatePass? Output { get; }

    internal Action<GraphicsPipelineBuilder, GraphicsPipelineTemplateInstance>? SelectOutputs { get; }

    internal IReadOnlyList<GraphicsDeclaredView> Views { get; }

    internal int CpuFields { get; }

    /// <summary>Closes new admissions without invalidating existing invocations.</summary>
    public void Dispose() => Definition.Dispose();
}

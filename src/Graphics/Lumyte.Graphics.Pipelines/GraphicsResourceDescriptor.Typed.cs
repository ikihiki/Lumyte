namespace Lumyte.Graphics.Pipelines;

/// <summary>Retains a strongly typed resource recipe without exposing allocation access.</summary>
/// <typeparam name="TResource">The native graphics resource interface.</typeparam>
public sealed class GraphicsResourceDescriptor<TResource> : GraphicsResourceDescriptor
    where TResource : class
{
    private readonly object _recipe;
    private readonly Func<GraphicsPipelineTemplateBuilder, string, bool, object> _declare;
    private readonly Func<TResource, bool> _accepts;

    private readonly Action<GraphicsNativeBinding, object, GraphicsNativeInput> _bind;

    private readonly Func<GraphicsTemplateContext, object, TResource> _resolve;

    internal GraphicsResourceDescriptor(object recipe, Func<GraphicsPipelineTemplateBuilder, string, bool, object> declare, Func<TResource, bool> accepts, Action<GraphicsNativeBinding, object, GraphicsNativeInput> bind, Func<GraphicsTemplateContext, object, TResource> resolve)
    {
        _recipe = recipe;
        _declare = declare;
        _accepts = accepts;
        _bind = bind;
        _resolve = resolve;
    }

    internal override object Recipe => _recipe;

    internal override object Declare(GraphicsPipelineTemplateBuilder builder, string name, bool input) => _declare(builder, name, input);

    internal override void Bind(GraphicsNativeBinding binding, object symbol, GraphicsNativeInput input) => _bind(binding, symbol, input);

    internal TResource Resolve(GraphicsTemplateContext context, object symbol) => _resolve(context, symbol);

    internal override bool Accepts(object resource) => resource is TResource typed && _accepts(typed);
}

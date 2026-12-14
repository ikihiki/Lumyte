using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Provides synchronous scoped recording with checked logical resource resolution.</summary>
public sealed partial class GraphicsRecordingStageContext
{
    private readonly GraphicsTemplateContext _context;
    private readonly IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> _outputs;
    private readonly GraphicsStageResourceScope _scope;
    private bool _active = true;

    internal GraphicsRecordingStageContext(GraphicsTemplateContext context, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> outputs, GraphicsStageResourceScope scope)
    {
        _context = context;
        _outputs = outputs;
        _scope = scope;
    }

    /// <summary>Gets the borrowed recording command buffer.</summary>
    public IGraphicsCommandBuffer Commands
    {
        get
        {
            Check();
            return _context.Context.Commands;
        }
    }

    /// <summary>Returns a logical resource from the declared output schema.</summary>
    /// <typeparam name="T">The payload type.</typeparam>
    /// <typeparam name="TResource">The native resource interface.</typeparam>
    /// <param name="field">The exact output field.</param>
    /// <returns>The logical output identity.</returns>
    public GraphicsResourceValue<TResource> Output<T, TResource>(GraphicsResourceField<T, TResource> field)
        where TResource : class
    {
        Check();
        return _outputs.TryGetValue(field, out GraphicsLogicalResource? resource) ? new(resource) : throw new ArgumentException("Foreign output field.", nameof(field));
    }

    /// <summary>Resolves native storage only for a declared recording access.</summary>
    /// <typeparam name="TResource">The native resource interface.</typeparam>
    /// <param name="resource">The logical resource declared by this stage.</param>
    /// <returns>The borrowed native storage.</returns>
    public TResource Resolve<TResource>(GraphicsResourceValue<TResource> resource)
        where TResource : class
    {
        Check();
        GraphicsLogicalResource logical = _scope.Check(resource, true);
        return ((GraphicsResourceDescriptor<TResource>)logical.Descriptor).Resolve(_context, logical.Symbol);
    }

    internal void Close() => _active = false;

    private void Check()
    {
        if (!_active)
        {
            throw new InvalidOperationException("Recording stage context is no longer active.");
        }
    }
}

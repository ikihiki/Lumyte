using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Provides scoped ownership and logical outputs without exposing native resources.</summary>
public sealed partial class GraphicsCpuStageContext
{
    private readonly List<Task> _pendingUploads = [];
    private readonly GraphicsTemplatePreparationContext _context;
    private readonly IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> _outputs;
    private readonly GraphicsStageResourceScope _scope;
    private bool _active = true;

    internal GraphicsCpuStageContext(GraphicsTemplatePreparationContext context, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> outputs, GraphicsStageResourceScope scope)
    {
        _context = context;
        _outputs = outputs;
        _scope = scope;
    }

    internal Lumyte.Graphics.Abstractions.IGraphicDevice ExecutionDevice
    {
        get
        {
            Check();
            return _context.Device;
        }
    }

    internal bool HasSession => _context.HasSession;

    /// <summary>Transfers partial ownership immediately to this invocation.</summary>
    /// <param name="owner">The owner retained until recording consumers retire.</param>
    public void Own(IDisposable owner)
    {
        Check();
        _context.Own(owner);
    }

    /// <summary>Returns the exact logical output declared by this stage.</summary>
    /// <typeparam name="T">The output payload type.</typeparam>
    /// <typeparam name="TResource">The native resource interface.</typeparam>
    /// <param name="field">The stage's output field.</param>
    /// <returns>The logical resource identity.</returns>
    public GraphicsResourceValue<TResource> Output<T, TResource>(GraphicsResourceField<T, TResource> field)
        where TResource : class
    {
        Check();
        ArgumentNullException.ThrowIfNull(field);
        return _outputs.TryGetValue(field, out GraphicsLogicalResource? resource) ? new(resource) : throw new ArgumentException("Foreign output field.", nameof(field));
    }

    /// <summary>Returns immutable metadata, not native storage.</summary>
    /// <typeparam name="TResource">The native resource interface.</typeparam>
    /// <param name="resource">A resource declared for this stage.</param>
    /// <returns>The exact descriptor.</returns>
    public GraphicsResourceDescriptor<TResource> Describe<TResource>(GraphicsResourceValue<TResource> resource)
        where TResource : class
    {
        Check();
        return (GraphicsResourceDescriptor<TResource>)_scope.Check(resource).Descriptor;
    }

    internal void OwnRecording(Func<IDisposable> create)
    {
        Check();
        _context.OwnRecording(create);
    }

    internal T AcquireNative<T>(SessionSignature descriptor, long bytes, Func<T> create, Action<T> own)
        where T : IDisposable
    {
        Check();
        return _context.AcquireNative(descriptor, bytes, create, own);
    }

    internal void Close() => _active = false;

    private void Check()
    {
        if (!_active)
        {
            throw new InvalidOperationException("CPU stage context is no longer active.");
        }
    }
}

namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares once-per-invocation native acquisition and initial synchronization.</summary>
/// <typeparam name="TFrame">The frame type.</typeparam>
/// <typeparam name="TResource">The native resource interface.</typeparam>
public sealed class GraphicsNativeResourceField<TFrame, TResource> : GraphicsResourceField
    where TResource : class
{
    private readonly Func<TFrame, TResource> _read;
    private readonly Func<TFrame, GraphicsResourceInitialState> _initial;

    /// <summary>Initializes a new instance of the <see cref="GraphicsNativeResourceField{TFrame, TResource}"/> class.</summary>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="descriptor">The immutable compatibility contract.</param>
    /// <param name="read">The pure resource getter.</param>
    /// <param name="initial">The pure initial-state getter.</param>
    public GraphicsNativeResourceField(string name, GraphicsResourceDescriptor<TResource> descriptor, Func<TFrame, TResource> read, Func<TFrame, GraphicsResourceInitialState> initial)
        : base(name, descriptor)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(initial);
        _read = read;
        _initial = initial;
    }

    internal override Type PayloadType => typeof(TFrame);

    internal override bool IsNative => true;

    internal override object Read(object? frame)
    {
        var input = (TFrame)frame!;
        TResource resource = _read(input) ?? throw new ArgumentException("Native acquisition returned null.");
        GraphicsResourceInitialState initial = _initial(input);
        if (!Descriptor.Accepts(resource))
        {
            throw new ArgumentException("Native resource does not match the static descriptor.");
        }

        GraphicsPipelineValidation.Scope(initial.Scope, false);
        if (Descriptor.Recipe is not Lumyte.Graphics.Abstractions.TextureDesc && initial.State != Lumyte.Graphics.Abstractions.TextureState.Undefined)
        {
            throw new ArgumentException("Buffer initial state must be Undefined.");
        }

        using var validation = new GraphicsPipelineBuilder();
        var declarations = new GraphicsPipelineTemplateBuilder();
        var acquired = new GraphicsNativeInput(resource, initial);
        Descriptor.Bind(new(validation, new()), Descriptor.Declare(declarations, Name, true), acquired);
        return acquired;
    }
}

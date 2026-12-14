namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares a resource's checked origin without resolving native storage.</summary>
public abstract record GraphicsResourceSource
{
    private protected GraphicsResourceSource()
    {
    }

    /// <summary>Uses an exact input field as the resource origin.</summary>
    /// <param name="input">The input schema field.</param>
    /// <returns>An immutable field source.</returns>
    public static GraphicsResourceSource Field(GraphicsResourceField input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new FieldSource(input);
    }

    /// <summary>Uses an existing definition-local logical resource.</summary>
    /// <typeparam name="TResource">The resource interface.</typeparam>
    /// <param name="value">The previously declared logical value.</param>
    /// <returns>An immutable logical source.</returns>
    public static GraphicsResourceSource Logical<TResource>(GraphicsResourceValue<TResource> value)
        where TResource : class => new LogicalSource(value.Resource ?? throw new ArgumentException("Default logical resource.", nameof(value)));

    /// <summary>Declares a fresh allocation for this output.</summary>
    /// <param name="descriptor">The immutable allocation recipe.</param>
    /// <returns>An allocation source, never an allocation.</returns>
    public static GraphicsResourceSource Allocation(GraphicsResourceDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return new AllocationSource(descriptor);
    }

    internal sealed record FieldSource(GraphicsResourceField Input) : GraphicsResourceSource;

    internal sealed record LogicalSource(GraphicsLogicalResource Resource) : GraphicsResourceSource;

    internal sealed record AllocationSource(GraphicsResourceDescriptor Descriptor) : GraphicsResourceSource;
}

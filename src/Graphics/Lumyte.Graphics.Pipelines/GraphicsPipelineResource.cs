using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies a non-owning, whole-allocation resource in one graph.</summary>
public abstract class GraphicsPipelineResource
{
    private protected GraphicsPipelineResource(GraphicsPipelineBuilder owner, object? allocation, TextureState state, BarrierScope scope, string name)
    {
        Owner = owner;
        Name = name;
        Allocation = allocation;
        SessionDeclaration = allocation is null ? owner.NextSessionDeclaration() : null;
        InitialState = state;
        InitialScope = scope;
    }

    /// <summary>Gets the diagnostic resource name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the compiled plan owns the allocation.</summary>
    public bool IsTransient => Allocation is null;

    internal abstract string Kind { get; }

    internal virtual bool InitiallyInitialized => !IsTransient;

    internal GraphicsPipelineBuilder Owner { get; }

    internal GraphicsPipelinePass? LocalPassOwner { get; set; }

    internal object? Allocation { get; }

    internal TextureState InitialState { get; }

    internal BarrierScope InitialScope { get; }

    internal object? SessionDeclaration { get; set; }

    internal virtual object SessionDescriptor => GetType();

    internal virtual long SessionBytes => 0;

    internal abstract IDisposable Create(IGraphicDevice device);

    internal abstract void Validate(TextureState state, BarrierScope scope);

    internal abstract void Barrier(IGraphicsCommandBuffer commands, object allocation, TextureState beforeState, TextureState afterState, BarrierScope before, BarrierScope after);
}

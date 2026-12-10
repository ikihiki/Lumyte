using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies a non-owning, whole-allocation resource in one graph.</summary>
public abstract class GraphicsPipelineResource
{
    private protected GraphicsPipelineResource(GraphicsPipelineBuilder owner, object? allocation, TextureState state, BarrierScope scope, string name)
    {
        Owner = owner;
        SessionAssets = owner.SessionAssets;
        RendererStorage = owner.RendererStorage;
        Name = name;
        Allocation = allocation;
        if (allocation is null && owner.SessionAssets is not null)
        {
            using var signature = new SessionSignatureBuilder("declaration/v1");
            signature.Add(owner.NextSessionDeclaration());
            SessionDeclaration = signature.Finish();
        }

        InitialState = state;
        InitialScope = scope;
    }

    /// <summary>Gets the diagnostic resource name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the compiled plan owns the allocation.</summary>
    public bool IsTransient => Allocation is null;

    internal abstract string Kind { get; }

    internal virtual bool InitiallyInitialized => !IsTransient || (RendererStorage is { RetainedMode: true, PreserveContent: true } && OwnedAllocation is { Reusing: true });

    internal GraphicsPipelineBuilder Owner { get; }

    internal GraphicsSessionAssets? SessionAssets { get; }

    internal GraphicsRendererStorage? RendererStorage { get; }

    internal GraphicsOwnedAllocation? OwnedAllocation { get; set; }

    internal GraphicsPipelinePass? LocalPassOwner { get; set; }

    internal object? Allocation { get; }

    internal TextureState InitialState { get; }

    internal BarrierScope InitialScope { get; }

    internal SessionSignature SessionDeclaration { get; set; }

    internal virtual long SessionBytes => 0;

    internal virtual void AppendSessionDescriptor(SessionSignatureBuilder signature) => signature.AddReference(GetType());

    internal virtual GraphicsOwnedAllocation? RequestOwnedAllocation(GraphicsRendererStorage storage) => null;

    internal abstract IDisposable Create(IGraphicDevice device);

    internal abstract void Validate(TextureState state, BarrierScope scope);

    internal abstract void Barrier(IGraphicsCommandBuffer commands, object allocation, TextureState beforeState, TextureState afterState, BarrierScope before, BarrierScope after);
}

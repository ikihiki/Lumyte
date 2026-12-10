using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies a whole imported or temporary texture without owning its allocation.</summary>
public sealed class GraphicsPipelineTexture : GraphicsPipelineResource
{
    private readonly TextureDesc? _desc;

    internal GraphicsPipelineTexture(GraphicsPipelineBuilder owner, IGraphicsTexture texture, TextureState state, BarrierScope scope, string name)
        : base(owner, texture, state, scope, name)
    {
    }

    internal GraphicsPipelineTexture(GraphicsPipelineBuilder owner, TextureDesc desc, string name)
        : base(owner, null, TextureState.Undefined, default, name)
    {
        _desc = desc with { };
    }

    internal TextureDesc Description => _desc ?? new TextureDesc
    {
        Width = ((IGraphicsTexture)Allocation!).Width,
        Height = ((IGraphicsTexture)Allocation!).Height,
        Format = ((IGraphicsTexture)Allocation!).Format,
        Usage = ((IGraphicsTexture)Allocation!).Usage,
        MipLevels = ((IGraphicsTexture)Allocation!).MipLevels,
        ArrayLayers = ((IGraphicsTexture)Allocation!).ArrayLayers,
    };

    internal override string Kind => "Texture";

    internal override bool InitiallyInitialized => InitialState != TextureState.Undefined;

    internal override long SessionBytes => GraphicsPipelineSession.EstimateBytes(Description);

    internal override void AppendSessionDescriptor(SessionSignatureBuilder signature) => signature.Add(Description);

    internal override GraphicsOwnedAllocation? RequestOwnedAllocation(GraphicsRendererStorage storage) => storage.Texture(_desc!);

    internal override IDisposable Create(IGraphicDevice device) => device.CreateTexture(_desc!);

    internal override void Validate(TextureState state, BarrierScope scope)
    {
        var texture = Allocation as IGraphicsTexture;
        TextureFormat format = texture?.Format ?? _desc!.Format;
        TextureUsage permittedUsage = texture?.Usage ?? _desc!.Usage;
        GraphicsPipelineValidation.ValidateTextureState(format, permittedUsage, IsTransient, state, scope);
    }

    internal override void Barrier(IGraphicsCommandBuffer commands, object allocation, TextureState beforeState, TextureState afterState, BarrierScope before, BarrierScope after)
        => commands.Barrier(new TextureBarrierDesc
        {
            Texture = (IGraphicsTexture)allocation,
            Range = new TextureSubresourceRange(0, ((IGraphicsTexture)allocation).MipLevels, 0, ((IGraphicsTexture)allocation).ArrayLayers),
            BeforeState = beforeState,
            AfterState = afterState,
            Before = before,
            After = after,
        });
}

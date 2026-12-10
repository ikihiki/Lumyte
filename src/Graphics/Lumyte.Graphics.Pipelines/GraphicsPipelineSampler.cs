using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsPipelineSampler : GraphicsPipelineResource
{
    private readonly SamplerDesc? _desc;

    internal GraphicsPipelineSampler(GraphicsPipelineBuilder owner, IGraphicsSampler sampler)
        : base(owner, sampler, TextureState.Undefined, default, "sampler")
    {
        Key = sampler;
    }

    internal GraphicsPipelineSampler(GraphicsPipelineBuilder owner, SamplerDesc desc)
        : base(owner, null, TextureState.Undefined, default, "sampler")
    {
        Key = desc;
        _desc = desc;
    }

    internal object Key { get; }

    internal override string Kind => "Sampler";

    internal override bool InitiallyInitialized => true;

    internal override void AppendSessionDescriptor(SessionSignatureBuilder signature) => signature.Add((SamplerDesc)Key);

    internal override IDisposable Create(IGraphicDevice device) => device.CreateSampler(_desc!);

    internal override void Validate(TextureState state, BarrierScope scope)
    {
        if (scope.Access != ResourceAccess.ShaderRead)
        {
            throw new ArgumentException("Samplers are immutable shader inputs.");
        }
    }

    internal override void Barrier(IGraphicsCommandBuffer commands, object allocation, TextureState beforeState, TextureState afterState, BarrierScope before, BarrierScope after)
    {
    }
}

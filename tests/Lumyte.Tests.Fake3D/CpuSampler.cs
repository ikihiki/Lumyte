using Lumyte.Graphics.Abstractions;

namespace Lumyte.Tests.Graphics;

internal sealed class CpuSampler(Fake3D owner, SamplerDesc desc) : CpuResource(owner), IGraphicsSampler
{
    public SamplerDesc Desc => desc;
}

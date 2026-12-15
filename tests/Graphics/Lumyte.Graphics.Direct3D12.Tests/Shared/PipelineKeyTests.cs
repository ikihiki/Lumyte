using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Deterministic compact Direct3D 12 cache identity and admission contracts.</summary>
[Trait("Execution", "Integration")]
public sealed partial class PipelineKeyTests
{
    private static readonly DeviceCaps _caps = new() { MaxColorAttachments = 8, Features = GraphicsFeatures.DepthBiasClamp };

    private static void CheckStateAdmission(IGraphicDevice device, IGraphicsCommandBuffer command)
    {
        using IGraphicsTexture target = device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment });
        using IGraphicsTextureView view = target.CreateView();
        IRenderEncoder render = command.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
        Assert.Throws<NotSupportedException>(() => render.SetRenderState(GraphicsRenderStateDesc.ForColorTargets(9)));
        render.SetRenderState(GraphicsRenderStateDesc.ForColorTargets(1));
        render.End();
        command.Finish();
        command.Dispose();
    }

    private static int Size<T>()
        where T : unmanaged
        => Unsafe.SizeOf<T>();

    private static IEnumerable<GraphicsRenderStateDesc> Variants(GraphicsRenderStateDesc s)
    {
        foreach (PrimitiveTopology value in Enum.GetValues<PrimitiveTopology>())
        {
            if (value != s.Topology)
            {
                yield return s with { Topology = value };
            }
        }

        foreach (IndexFormat value in Enum.GetValues<IndexFormat>())
        {
            yield return s with { StripIndexFormat = value };
        }

        foreach (CullMode value in Enum.GetValues<CullMode>())
        {
            if (value != s.Rasterization.Cull)
            {
                yield return s with { Rasterization = s.Rasterization with { Cull = value } };
            }
        }

        yield return s with { Rasterization = s.Rasterization with { FrontFace = FrontFace.Clockwise } };
        yield return s with { Rasterization = s.Rasterization with { DepthClipEnable = false } };
        foreach (int value in new[] { -16777216, 16777216, -1, 1 })
        {
            yield return s with { Rasterization = s.Rasterization with { DepthBiasConstant = value } };
        }

        foreach (float value in new[] { -0f, float.MinValue, float.MaxValue, float.Epsilon })
        {
            yield return s with { Rasterization = s.Rasterization with { DepthBiasSlope = value } };
            yield return s with { Rasterization = s.Rasterization with { DepthBiasClamp = value } };
        }

        yield return s with { SampleMask = 0 };
        yield return s with { DepthStencil = s.DepthStencil with { DepthTestEnable = true } };
        yield return s with { DepthStencil = s.DepthStencil with { DepthWriteEnable = true } };
        yield return s with { DepthStencil = s.DepthStencil with { StencilTestEnable = true } };
        yield return s with { DepthStencil = s.DepthStencil with { StencilReadMask = 0 } };
        yield return s with { DepthStencil = s.DepthStencil with { StencilWriteMask = 0 } };
        foreach (CompareFunction value in Enum.GetValues<CompareFunction>())
        {
            if (value != s.DepthStencil.DepthCompare)
            {
                yield return s with { DepthStencil = s.DepthStencil with { DepthCompare = value } };
            }

            if (value != s.DepthStencil.Front.Compare)
            {
                yield return s with { DepthStencil = s.DepthStencil with { Front = s.DepthStencil.Front with { Compare = value } } };
                yield return s with { DepthStencil = s.DepthStencil with { Back = s.DepthStencil.Back with { Compare = value } } };
            }
        }

        foreach (StencilOperation value in Enum.GetValues<StencilOperation>())
        {
            if (value == StencilOperation.Keep)
            {
                continue;
            }

            yield return s with { DepthStencil = s.DepthStencil with { Front = s.DepthStencil.Front with { Fail = value } } };
            yield return s with { DepthStencil = s.DepthStencil with { Front = s.DepthStencil.Front with { DepthFail = value } } };
            yield return s with { DepthStencil = s.DepthStencil with { Front = s.DepthStencil.Front with { Pass = value } } };
            yield return s with { DepthStencil = s.DepthStencil with { Back = s.DepthStencil.Back with { Fail = value } } };
            yield return s with { DepthStencil = s.DepthStencil with { Back = s.DepthStencil.Back with { DepthFail = value } } };
            yield return s with { DepthStencil = s.DepthStencil with { Back = s.DepthStencil.Back with { Pass = value } } };
        }

        ColorBlendStateDesc c = s.ColorTargets[0];
        yield return s with { ColorTargets = [c with { BlendEnable = true }] };
        foreach (ColorWriteMask value in Enum.GetValues<ColorWriteMask>())
        {
            if (value != c.WriteMask)
            {
                yield return s with { ColorTargets = [c with { WriteMask = value }] };
            }
        }

        foreach (BlendFactor value in Enum.GetValues<BlendFactor>())
        {
            if (value != c.Color.Source)
            {
                yield return s with { ColorTargets = [c with { Color = c.Color with { Source = value } }] };
                yield return s with { ColorTargets = [c with { Alpha = c.Alpha with { Source = value } }] };
            }

            if (value != c.Color.Destination)
            {
                yield return s with { ColorTargets = [c with { Color = c.Color with { Destination = value } }] };
                yield return s with { ColorTargets = [c with { Alpha = c.Alpha with { Destination = value } }] };
            }
        }

        foreach (BlendOperation value in Enum.GetValues<BlendOperation>())
        {
            if (value == BlendOperation.Add)
            {
                continue;
            }

            yield return s with { ColorTargets = [c with { Color = c.Color with { Operation = value } }] };
            yield return s with { ColorTargets = [c with { Alpha = c.Alpha with { Operation = value } }] };
        }
    }

    private sealed class CollisionComparer : IEqualityComparer<RenderStateKey>
    {
        public bool Equals(RenderStateKey x, RenderStateKey y) => x.Equals(y);

        public int GetHashCode(RenderStateKey obj) => 0;
    }
}

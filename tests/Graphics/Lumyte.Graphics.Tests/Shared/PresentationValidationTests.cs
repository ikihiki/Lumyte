using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;

namespace Lumyte.Graphics.Tests;

/// <summary>Tests optional presentation diagnostics without unsafe native misuse.</summary>
public sealed partial class PresentationValidationTests
{
    private static void RecordPresentTransition(GraphicsValidation validation, IGraphicsCommandBuffer command, IGraphicsTexture texture)
        => validation.TextureBarrier(command, new()
        {
            Texture = texture,
            Range = new(0, 1, 0, 1),
            BeforeState = TextureState.Undefined,
            AfterState = TextureState.Present,
            Before = default,
            After = new(PipelineStage.ColorOutput, ResourceAccess.None),
        });

    private static IGraphicsCommandBuffer CreateCommandIdentity()
    {
        // Tracker-only identity: never invoke native methods or Dispose on this uninitialized wrapper.
        Type type = typeof(Lumyte.Graphics.Vulkan.VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanCommandBuffer", throwOnError: true)!;
        return (IGraphicsCommandBuffer)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
    }

    private sealed class FakeTexture : IGraphicsTexture
    {
        public uint Width => 1;

        public uint Height => 1;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format => TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.RenderAttachment;

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => mipLevel == 0 ? (1u, 1u) : throw new ArgumentOutOfRangeException(nameof(mipLevel));

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }

    private sealed class FakeSemaphore : IGraphicsSemaphore
    {
        public void Dispose()
        {
        }
    }
}

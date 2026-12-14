using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Documentation.Drawing2D.Browser;

internal partial record struct PresentArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="PresentArguments"/> structure.</summary>
    /// <param name="image">The GPU-only drawing target.</param>
    /// <param name="sampler">The sampling policy.</param>
    /// <param name="size">The physical target size.</param>
    /// <param name="encodeSrgb">Whether the presentation attachment needs shader encoding.</param>
    public PresentArguments(IGpuRef<IGraphicsTextureView> image, IGpuRef<IGraphicsSampler> sampler, Vector2 size, uint encodeSrgb)
    {
        _data = new()
        {
            Size = size,
            EncodeSrgb = encodeSrgb,
        };

        Image = image;
        Sampler = sampler;
    }

    /// <summary>Gets or sets the shader Image value.</summary>
    public IGpuRef<IGraphicsTextureView> Image { get; set; }

    /// <summary>Gets or sets the shader Sampler value.</summary>
    public IGpuRef<IGraphicsSampler> Sampler { get; set; }

    /// <summary>Gets or sets the shader Size value.</summary>
    public partial Vector2 Size { get; set; }

    /// <summary>Gets or sets the shader EncodeSrgb value.</summary>
    public partial uint EncodeSrgb { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Image;
        public ShaderReferenceSlot Sampler;
        public Vector2 Size;
        public uint EncodeSrgb;
    }
}

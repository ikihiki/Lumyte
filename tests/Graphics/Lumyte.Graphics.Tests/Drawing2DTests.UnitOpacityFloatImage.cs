using System.Buffers.Binary;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks finite float-image values outside factory-color bounds through unit-opacity lowering.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks HDR, negative and small half-float image values with analytic expectations on wgpu.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuUnitOpacityFloatImageAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckUnitOpacityFloatImageAsync(device);
    }

    /// <summary>Checks HDR, negative and small half-float image values with analytic expectations on Vulkan.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanUnitOpacityFloatImageAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckUnitOpacityFloatImageAsync(device);
    }

    private static async Task CheckUnitOpacityFloatImageAsync(IGraphicDevice device)
    {
        float epsilon = (float)Half.Epsilon;
        foreach (Vector4 expected in new[] { new Vector4(2, 0.25f, -0.5f, 1), new Vector4(epsilon, 2 * epsilon, 4 * epsilon, 1) })
        {
            using IGraphicsTexture image = device.CreateTexture(new()
            {
                Width = 1,
                Height = 1,
                Format = TextureFormat.Rgba16Float,
                Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
            });
            byte[] texels = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(texels.AsSpan(0, 2), BitConverter.HalfToUInt16Bits((Half)expected.X));
            BinaryPrimitives.WriteUInt16LittleEndian(texels.AsSpan(2, 2), BitConverter.HalfToUInt16Bits((Half)expected.Y));
            BinaryPrimitives.WriteUInt16LittleEndian(texels.AsSpan(4, 2), BitConverter.HalfToUInt16Bits((Half)expected.Z));
            BinaryPrimitives.WriteUInt16LittleEndian(texels.AsSpan(6, 2), BitConverter.HalfToUInt16Bits((Half)expected.W));
            await UploadAsync(device, image, texels);
            using IGraphicsTextureView view = image.CreateView();
            var child = PaintGraph2D.ImagePattern(new()
            {
                View = view,
                Source = new(0, 0, 1, 1),
                Alpha = AlphaRepresentation2D.Premultiplied,
                Filter = ImageFilter2D.Nearest,
                TileX = ImageTileMode2D.Clamp,
                TileY = ImageTileMode2D.Clamp,
                PatternToLocal = Matrix3x2.Identity,
            });
            foreach (int wrappers in new[] { 1, 4 })
            {
                PaintGraph2D paint = child;
                for (int i = 0; i < wrappers; i++)
                {
                    paint = PaintGraph2D.Opacity(1, paint);
                }

                foreach (bool records in new[] { false, true })
                {
                    Vector4[] pixels = await RenderAsync(device, 1, 1, canvas => canvas.FillRect(new(0, 0, 1, 1), paint), [image], useDefaultResources: records);

                    // Binary powers are exactly representable in half and float. In particular,
                    // the small case must not pass after flushing to zero under the old 0.002 tolerance.
                    Assert.Equal(expected, Assert.Single(pixels));
                }
            }
        }
    }
}

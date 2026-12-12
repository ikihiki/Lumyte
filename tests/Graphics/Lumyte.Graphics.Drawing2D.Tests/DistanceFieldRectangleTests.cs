using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks lossless distance-field rectangle lowering independently of GPU execution.</summary>
public sealed class DistanceFieldRectangleTests
{
    /// <summary>Every offline backend uses the same compact record and nested-reference wire layout.</summary>
    /// <param name="target">The shader backend to validate.</param>
    [Theory]
    [InlineData(ShaderTarget.Dxil)]
    [InlineData(ShaderTarget.SpirV)]
    [InlineData(ShaderTarget.Wgsl)]
    public void EveryBackendMatchesCompactWire(ShaderTarget target)
    {
        foreach (string stage in new[] { "vertex", "fragment" })
        {
            var artifact = ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.distance-field-rect-batch-" + stage + ".lshader");
            DistanceFieldRectangleAbi2D.Validate(artifact, target);
        }
    }

    /// <summary>Distinct atlas rectangles share bindings without changing command order or float payloads.</summary>
    [Fact]
    public void CompilationPreservesAffinePayloadsAndSharesBindings()
    {
        DrawingPageAnalysis2D page = CreatePage();
        DistanceFieldRectanglePage2D compact = Assert.IsType<DistanceFieldRectanglePage2D>(DistanceFieldRectangleCompiler2D.Compile(page));
        Assert.Single(compact.Bindings);
        Assert.Equal(new DistanceFieldBindingSource2D(5, 3), compact.Bindings[0]);
        Assert.Equal(3, compact.Records.Length);
        Assert.Equal(144, Marshal.SizeOf<DistanceFieldRectangleRecord2D>());
        for (int index = 0; index < page.Records.Length; index++)
        {
            DrawRecord2D original = page.Records[index];
            ImagePaintData2D image = page.Images[page.Paints[original.PaintId].PayloadOffset16 / 8];
            DistanceFieldRectangleRecord2D actual = compact.Records[index];
            Assert.Equal(original.DeviceBounds, actual.DeviceBounds);
            Assert.Equal(original.InverseX with { W = 0 }, actual.InverseX with { W = 0 });
            Assert.Equal(original.InverseY with { W = 0 }, actual.InverseY with { W = 0 });
            Assert.Equal(original.Shape0, actual.Shape0);
            Assert.Equal(image.InverseX, actual.ImageInverseX);
            Assert.Equal(image.InverseY, actual.ImageInverseY);
            Assert.Equal(image.Source, actual.Source);
            Assert.Equal(image.TextureSizeAndRange, actual.TextureSizeAndRange);
            Assert.Equal(page.Numeric[0], actual.Color);
            Assert.Equal(0u, BitConverter.SingleToUInt32Bits(actual.InverseX.W));
            uint flags = BitConverter.SingleToUInt32Bits(actual.InverseY.W);
            Assert.Equal(image.TileX, flags & 3);
            Assert.Equal(image.TileY, (flags >> 2) & 3);
            Assert.Equal(image.Filter, (flags >> 4) & 1);
            Assert.Equal(image.Alpha, (flags >> 5) & 1);
            Assert.Equal(image.FieldMode, (flags >> 6) & 3);
            Assert.Equal(image.Reserved0 & 3, (flags >> 8) & 3);
        }
    }

    /// <summary>Texture and sampler identities independently separate interleaved atlas bindings.</summary>
    /// <param name="texture">The second texture index within this compilation.</param>
    /// <param name="sampler">The second sampler index, including the default-sampler sentinel.</param>
    [Theory]
    [InlineData(6, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 4)]
    [InlineData(5, -1)]
    public void DifferentResourcesKeepIndependentBindings(int texture, int sampler)
    {
        DrawingPageAnalysis2D page = CreatePage();
        page.References[1] = page.References[1] with { Texture = texture, Sampler = sampler };
        DistanceFieldRectanglePage2D compact = Assert.IsType<DistanceFieldRectanglePage2D>(DistanceFieldRectangleCompiler2D.Compile(page));
        Assert.Equal(2, compact.Bindings.Length);
        Assert.Equal(new DistanceFieldBindingSource2D(texture, sampler), compact.Bindings[1]);
        Assert.Equal(new uint[] { 0, 1, 0 }, compact.Records.Select(record => BitConverter.SingleToUInt32Bits(record.InverseX.W)).ToArray());
    }

    /// <summary>The full sampling flag domain survives packing without altering neighboring flags.</summary>
    /// <param name="tileX">The horizontal extension mode.</param>
    /// <param name="tileY">The vertical extension mode.</param>
    /// <param name="filter">The nearest or linear filter flag.</param>
    /// <param name="alpha">The straight or premultiplied alpha flag.</param>
    /// <param name="field">The MSDF or MTSDF interpretation.</param>
    /// <param name="sampling">The renderer-owned distance or coverage-channel interpretation.</param>
    [Theory]
    [InlineData(0u, 1u, 0u, 0u, 0u, 4u)]
    [InlineData(1u, 2u, 1u, 0u, 1u, 5u)]
    [InlineData(2u, 3u, 0u, 1u, 1u, 6u)]
    [InlineData(3u, 0u, 1u, 1u, 0u, 7u)]
    public void SamplingFlagsRemainIndependent(uint tileX, uint tileY, uint filter, uint alpha, uint field, uint sampling)
    {
        DrawingPageAnalysis2D page = CreatePage();
        page.Images[0] = page.Images[0] with { TileX = tileX, TileY = tileY, Filter = filter, Alpha = alpha, FieldMode = field, Reserved0 = sampling };
        DistanceFieldRectanglePage2D compact = Assert.IsType<DistanceFieldRectanglePage2D>(DistanceFieldRectangleCompiler2D.Compile(page));
        uint flags = BitConverter.SingleToUInt32Bits(compact.Records[0].InverseY.W);
        Assert.Equal(tileX, flags & 3u);
        Assert.Equal(tileY, (flags >> 2) & 3u);
        Assert.Equal(filter, (flags >> 4) & 1u);
        Assert.Equal(alpha, (flags >> 5) & 1u);
        Assert.Equal(field, (flags >> 6) & 3u);
        Assert.Equal(sampling - 4, (flags >> 8) & 3u);
        Assert.Equal(0u, flags >> 10);
    }

    /// <summary>Compact lowering preserves shared legacy arrays and every affine float bit.</summary>
    [Fact]
    public void CompilationLeavesLegacyPageIntact()
    {
        DrawingPageAnalysis2D page = CreatePage();
        Vector4 special = new(BitConverter.UInt32BitsToSingle(0x80000000), 0.125f, BitConverter.UInt32BitsToSingle(0x3eaaaab1), 0);
        page.Records[0] = page.Records[0] with { InverseX = special };
        DrawRecord2D[] records = page.Records.ToArray();
        ImagePaintData2D[] images = page.Images.ToArray();
        DrawDirectoryEntry2D[] paints = page.Paints.ToArray();
        Vector4[] numeric = page.Numeric.ToArray();
        DrawingPageReference2D[] references = page.References.ToArray();
        DistanceFieldRectanglePage2D first = Assert.IsType<DistanceFieldRectanglePage2D>(DistanceFieldRectangleCompiler2D.Compile(page));
        DistanceFieldRectanglePage2D second = Assert.IsType<DistanceFieldRectanglePage2D>(DistanceFieldRectangleCompiler2D.Compile(page));
        Assert.Equal(first.Records, second.Records);
        Assert.Equal(first.Bindings, second.Bindings);
        Assert.Equal(records, page.Records);
        Assert.Equal(images, page.Images);
        Assert.Equal(paints, page.Paints);
        Assert.Equal(numeric, page.Numeric);
        Assert.Equal(references, page.References);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(first.Records[0].InverseX.X));
        Assert.Equal(0x3eaaaab1u, BitConverter.SingleToUInt32Bits(first.Records[0].InverseX.Z));
    }

    /// <summary>Clipped pages, unsupported sampling values, and unresolved atlas resources retain the original renderer.</summary>
    [Fact]
    public void UnsupportedPagesUseOriginalRepresentation()
    {
        DrawingPageAnalysis2D clipped = CreatePage();
        clipped.Records[0] = clipped.Records[0] with { ClipId = 1 };
        Assert.Null(DistanceFieldRectangleCompiler2D.Compile(clipped));
        DrawingPageAnalysis2D unsupported = CreatePage();
        unsupported.Images[0] = unsupported.Images[0] with { TileX = 4 };
        Assert.Null(DistanceFieldRectangleCompiler2D.Compile(unsupported));
        Assert.Null(DistanceFieldRectangleCompiler2D.Compile(CreatePage() with { References = [] }));
        Assert.Null(DistanceFieldRectangleCompiler2D.Compile(CreatePage() with { Clips = [default, default] }));
        DrawingPageAnalysis2D ambiguous = CreatePage();
        ambiguous.References[1] = ambiguous.References[1] with { Descriptor = 0 };
        Assert.Null(DistanceFieldRectangleCompiler2D.Compile(ambiguous));
        DrawingPageAnalysis2D unresolved = CreatePage();
        unresolved.References[0] = unresolved.References[0] with { Image = false };
        Assert.Null(DistanceFieldRectangleCompiler2D.Compile(unresolved));
        DrawingPageAnalysis2D missingColor = CreatePage();
        missingColor.Paints[1] = missingColor.Paints[1] with { PayloadOffset16 = 1 };
        Assert.Null(DistanceFieldRectangleCompiler2D.Compile(missingColor));
    }

    private static DrawingPageAnalysis2D CreatePage()
    {
        var first = new ImagePaintData2D(new(1.25f, 0.125f, -17.375f, 0), new(-0.25f, 0.875f, 9.125f, 0), new(1, 2, 23, 31), new(128, 256, 7.5f, 0.125f), 1, 3, 3, 1, 1, 1, 4, 0, null!, null!);
        ImagePaintData2D second = first with { Source = new(28, 2, 21, 29), Reserved0 = 5 };
        var record = new DrawRecord2D(1, 0, 2, 0, new(1, 2, 42, 39), new(0.75f, 0.25f, -7.5f, 0), new(-0.125f, 0.875f, 3.25f, 0), new(4.125f, 2.75f, 22.5f, 30.25f), 0, 0, 0, 0);
        return new(
            [record, record with { PaintId = 3 }, record with { DeviceBounds = new(6, 2, 47, 39) }],
            [default, new(1, 0, 1, 0), new(9, 0, 8, 0), new(9, 8, 8, 0)],
            [default],
            [new(0.25f, 0.125f, 0.375f, 0.5f)],
            [first, second],
            [],
            [new(0, true, 5, 3), new(1, true, 5, 3)],
            false,
            2);
    }
}

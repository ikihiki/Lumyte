using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks the linear-data and transform contracts for distance-field masks.</summary>
public sealed class DistanceFieldTests
{
    /// <summary>Coverage channels and sampler bindings retain the GPU mask encoding.</summary>
    /// <param name="channel">The precomputed coverage channel.</param>
    /// <param name="bind">Whether to supply a sampler.</param>
    /// <param name="encoded">Expected shader sampling bits.</param>
    [Theory]
    [InlineData(CoverageChannel2D.Red, false, 2)]
    [InlineData(CoverageChannel2D.Green, false, 3)]
    [InlineData(CoverageChannel2D.Red, true, 6)]
    [InlineData(CoverageChannel2D.Green, true, 7)]
    public void CoverageChannelCompilesToSamplingBits(CoverageChannel2D channel, bool bind, int encoded)
    {
        using var atlas = new DispatchTexture { Format = TextureFormat.Rg8Unorm };
        using IGraphicsTextureView view = atlas.CreateView();
        using var sampler = new DispatchSampler();
        var pattern = new ImagePattern2D { View = view, Source = new(0, 0, 8, 8) };
        var ink = PaintGraph2D.Solid(new(1, 0, 0, 1));
        var paint = PaintGraph2D.CoverageMask(pattern, channel, ink, bind ? sampler : null, immutableContent: true);
        DistanceFieldPaintNode2D mask = Assert.IsType<DistanceFieldPaintNode2D>(paint.Root);
        Assert.Equal(channel, mask.CoverageChannel);
        Assert.True(mask.ImmutableSource);
        Assert.Throws<ArgumentException>(() => PaintGraph2D.DistanceField(pattern, 4, ink));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.CoverageMask(pattern, (CoverageChannel2D)22, ink));

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(pattern.Source, paint);
        var program = new DrawingProgram2D(null, new()
        {
            Description = new TextureDesc { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
            PixelScale = 1,
        });
        program.Compile(Assert.Single(canvas.End().Commands));
        DrawingInstruction instruction = Assert.Single(program.Instructions, item => item.Kind == 15);
        Assert.Equal(encoded, instruction.D.W);
        Assert.Equal(bind, program.Samplers.Contains(sampler));
    }

    /// <summary>Distance fields snapshot source geometry and force raw linear atlas sampling.</summary>
    [Fact]
    public void DistanceFieldSnapshotsAtlasGeometryAndPreservesPaintSharing()
    {
        using var atlas = new DispatchTexture { Format = TextureFormat.Rgba16Float };
        using IGraphicsTextureView view = atlas.CreateView();
        Matrix3x2 transform = Matrix3x2.CreateScale(2, 3) * Matrix3x2.CreateTranslation(5, 7);
        var pattern = new ImagePattern2D { View = view, Source = new Rect2D(2, 3, 7, 8), PatternToLocal = transform };
        var ink = PaintGraph2D.Solid(new SRgba<float>(0.1f, 0.2f, 0.3f, 0.5f));
        DistanceFieldPaintNode2D node = Assert.IsType<DistanceFieldPaintNode2D>(PaintGraph2D.DistanceField(pattern, 4, ink).Root);
        Assert.NotSame(pattern, node.Pattern);
        Assert.Same(view, node.Pattern.View);
        Assert.Equal(pattern.Source, node.Pattern.Source);
        Assert.Equal(transform, node.Pattern.PatternToLocal);
        Assert.Equal(4, node.DistanceRange);
        Assert.Equal(0.5f, node.Contour);
        Assert.Equal(0, node.Feather);
        Assert.Equal(DistanceFieldMode2D.Msdf, node.Mode);
        Assert.Same(ink.Root, node.Child);
        Assert.Equal(AlphaRepresentation2D.Premultiplied, node.Pattern.Alpha);
        Assert.Equal(ImageTileMode2D.Decal, node.Pattern.TileX);
        Assert.Equal(ImageTileMode2D.Decal, node.Pattern.TileY);
        Assert.Equal(ImageFilter2D.Linear, node.Pattern.Filter);
    }

    /// <summary>Single-channel alpha fields declare their contour without changing existing MSDF defaults.</summary>
    [Fact]
    public void AlphaFieldsAndContours()
    {
        using var atlas = new DispatchTexture { Format = TextureFormat.Rgba8Unorm };
        using IGraphicsTextureView view = atlas.CreateView();
        var pattern = new ImagePattern2D { View = view, Source = new(0, 0, 2, 2) };
        var ink = PaintGraph2D.Solid(new SRgba<float>(0, 1, 0, 0.5f));
        DistanceFieldPaintNode2D node = Assert.IsType<DistanceFieldPaintNode2D>(PaintGraph2D.DistanceField(pattern, 8, ink, DistanceFieldMode2D.Alpha, 0.75f, 0.5f).Root);
        Assert.Equal(DistanceFieldMode2D.Alpha, node.Mode);
        Assert.Equal(0.75f, node.Contour);
        Assert.Equal(0.5f, node.Feather);
        Assert.Same(ink.Root, node.Child);
        foreach (float feather in new[] { -1f, 257f, float.NaN, float.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern, 8, ink, DistanceFieldMode2D.Alpha, 0.75f, feather));
        }

        foreach (float contour in new[] { 0f, 1f, -1f, float.NaN, float.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern, 8, ink, DistanceFieldMode2D.Alpha, contour));
        }
    }

    /// <summary>Distance channels remain linear data and cannot use a color-decoding or invalid source.</summary>
    [Fact]
    public void DistanceFieldRejectsColorTexturesAndInvalidSamplingGeometry()
    {
        using var linear = new DispatchTexture { Format = TextureFormat.Rgba8Unorm };
        using var srgb = new DispatchTexture { Format = TextureFormat.Rgba8Srgb };
        using var unsampled = new DispatchTexture { Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };
        using IGraphicsTextureView linearView = linear.CreateView();
        using IGraphicsTextureView srgbView = srgb.CreateView();
        using IGraphicsTextureView unsampledView = unsampled.CreateView();
        var pattern = new ImagePattern2D { View = linearView, Source = new Rect2D(2, 3, 7, 8) };
        var ink = PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 0.5f));

        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern, 0, ink));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern, -1, ink));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern, float.NaN, ink));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern, float.PositiveInfinity, ink));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern, 4, ink, (DistanceFieldMode2D)42));
        Assert.Throws<ArgumentException>(() => PaintGraph2D.DistanceField(pattern with { PatternToLocal = default }, 4, ink));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern with { Source = new Rect2D(15, 0, 2, 1) }, 4, ink));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.DistanceField(pattern with { Source = new Rect2D(0.5f, 0, 2, 1) }, 4, ink));
        Assert.Throws<ArgumentException>(() => PaintGraph2D.DistanceField(pattern with { View = srgbView }, 4, ink));
        Assert.Throws<ArgumentException>(() => PaintGraph2D.DistanceField(pattern with { View = unsampledView }, 4, ink));
        Assert.Throws<ArgumentNullException>(() => PaintGraph2D.DistanceField(null!, 4, ink));
        Assert.Throws<ArgumentNullException>(() => PaintGraph2D.DistanceField(pattern, 4, null!));
    }

    /// <summary>Atlas sampling transforms affect the mask while the paint stays in the canvas coordinate system.</summary>
    /// <param name="mode">Distance channel interpretation.</param>
    /// <param name="contour">Encoded zero-distance value.</param>
    /// <param name="feather">Explicit source-texel transition half-width.</param>
    [Theory]
    [InlineData(DistanceFieldMode2D.Mtsdf, 0.5f, 0f)]
    [InlineData(DistanceFieldMode2D.Alpha, 0.75f, 0.5f)]
    public void CompiledMaskRegistersAtlasAndKeepsPaintCoordinatesIndependent(DistanceFieldMode2D mode, float contour, float feather)
    {
        using var atlas = new DispatchTexture { Width = 64, Height = 32, Format = TextureFormat.Rgba8Unorm };
        using IGraphicsTextureView view = atlas.CreateView();
        var patternTransform = new Matrix3x2(2, 0, 0, 3, 5, 7);
        var pattern = new ImagePattern2D { View = view, Source = new Rect2D(8, 4, 16, 12), PatternToLocal = patternTransform };
        var ink = PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(40, 0), [new(0, new SRgba<float>(1, 0, 0, 1)), new(1, new SRgba<float>(0, 0, 1, 1))]);
        var paint = PaintGraph2D.DistanceField(pattern, 6, ink, mode, contour, feather);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Translate(new Vector2(11, 13));
        canvas.Scale(new Vector2(2, 4));
        canvas.FillRect(new Rect2D(0, 0, 40, 40), paint);
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        var target = new DrawingTargetInfo2D
        {
            Description = new TextureDesc { Width = 300, Height = 200, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
            PixelScale = 2,
            PixelOrigin = new Vector2(3, 4),
        };
        using var table = new RecordingTable();
        using var registrations = new ArgumentTablePlan(new ProfilingDevice { TableFactory = _ => table });
        var program = new DrawingProgram2D(registrations.CreateShaderResources(), target);
        program.Compile(command);
        registrations.Materialize();
        program.ResolveReferences(null!, new ResourceReference<IGraphicsSampler>());
        program.ValidateFiniteData();

        Assert.Same(view, Assert.Single(table.Views));
        Assert.Same(atlas, Assert.Single(program.Textures));
        DrawingInstruction mask = Assert.Single(program.Instructions, instruction => instruction.Kind == 15);
        DrawingInstruction gradient = Assert.Single(program.Instructions, instruction => instruction.Kind == 6);
        Assert.Equal(6, mask.D.X);
        Assert.Equal(contour, mask.D.Z);
        Assert.Equal(0, mask.D.W);
        Assert.Equal(feather, mask.C.Z);
        Assert.Equal((float)mode, mask.D.Y);
        Assert.Equal(new Vector4(8, 4, 16, 12), mask.A);
        Assert.Equal(new Vector4(64, 32, 3, 3), mask.B);
        Assert.Equal(new Vector4(1, 1, feather, 0), mask.C);
        Assert.Equal((uint)program.Instructions.IndexOf(gradient), mask.First);
        Matrix3x2 canvasToPixel = command.State.Transform * Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
        Assert.True(Matrix3x2.Invert(canvasToPixel, out Matrix3x2 paintInverse));
        Assert.True(Matrix3x2.Invert(patternTransform * canvasToPixel, out Matrix3x2 maskInverse));
        Assert.Equal(new Vector4(paintInverse.M11, paintInverse.M21, paintInverse.M31, 0), gradient.T0);
        Assert.Equal(new Vector4(paintInverse.M12, paintInverse.M22, paintInverse.M32, 0), gradient.T1);
        Assert.Equal(new Vector4(maskInverse.M11, maskInverse.M21, maskInverse.M31, 0), mask.T0);
        Assert.Equal(new Vector4(maskInverse.M12, maskInverse.M22, maskInverse.M32, 0), mask.T1);
        Assert.True(program.Instructions.IndexOf(gradient) < program.Instructions.IndexOf(mask));
    }

    /// <summary>Compact records retain contour and feather independently of sampler flags.</summary>
    [Fact]
    public void CompactFieldsPreserveMergedMetadata()
    {
        using var atlas = new DispatchTexture { Format = TextureFormat.Rgba8Unorm };
        using IGraphicsTextureView view = atlas.CreateView();
        var pattern = new ImagePattern2D { View = view, Source = new(0, 0, 8, 8) };
        var ink = PaintGraph2D.Solid(new(1, 0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(pattern.Source, PaintGraph2D.DistanceField(pattern, 8, ink, DistanceFieldMode2D.Alpha, 0.75f, 0.625f));
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        var program = new DrawingProgram2D(null, new()
        {
            Description = new TextureDesc { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
            PixelScale = 1,
        });
        uint root = program.Compile(command);
        var page = new DrawRecordPage2D();
        page.Add(command, program, root, new(0, 0, 16, 16), NormalizedClip2D.Create([], new() { Description = new TextureDesc { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment }, PixelScale = 1 }));
        ImagePaintData2D image = Assert.Single(page.Images);
        Assert.Equal(0.75f, image.TextureSizeAndRange.W);
        Assert.Equal(0.625f, BitConverter.UInt32BitsToSingle(image.Reserved1));
        Assert.Equal(0u, image.Reserved0);
        Assert.Equal((uint)DistanceFieldMode2D.Alpha, image.FieldMode);
    }

    private sealed class RecordingTable : IArgumentTable
    {
        public uint TextureCapacity => 256;

        public uint SamplerCapacity => 256;

        public uint BufferCapacity => 2;

        internal List<IGraphicsTextureView> Views { get; } = [];

        public IGpuRef<IGraphicsTextureView> WriteTexture(uint slot, IGraphicsTextureView view)
        {
            Views.Add(view);
            return new ResourceReference<IGraphicsTextureView>();
        }

        public IGpuRef<IGraphicsSampler> WriteSampler(uint slot, IGraphicsSampler sampler) => new ResourceReference<IGraphicsSampler>();

        public IGpuRef<T> WriteBuffer<T>(uint slot, BufferSlice<T> range, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
            where T : unmanaged => throw new NotSupportedException();

        public IGpuRef<T> WriteBuffer<T>(uint slot, ShaderDataSlice<T> range)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        public void ReleaseTexture(uint slot)
        {
        }

        public void ReleaseSampler(uint slot)
        {
        }

        public void ReleaseBuffer(uint slot)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class ResourceReference<T> : IGpuRef<T>
    {
        public ulong Count => 1;

        public IGpuRef<T> GetElement(ulong index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    }
}

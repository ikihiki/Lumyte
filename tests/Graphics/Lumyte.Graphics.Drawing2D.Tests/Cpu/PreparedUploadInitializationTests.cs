using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Reference-bearing staging starts with a complete semantic write.</summary>
public sealed partial class PreparedUploadInitializationTests
{
    /// <summary>Every staging allocation is initialized once, including shared native-address storage.</summary>
    /// <param name="target">The compiled shader format, independent of device capabilities.</param>
    /// <param name="addressed">Whether the device binds slices by address.</param>
    /// <param name="alignment">The required range offset alignment.</param>
    /// <param name="partitioned">Whether each draw needs its own admitted native table.</param>
    /// <returns>The preparation completion.</returns>
    [Theory]
    [InlineData(ShaderTarget.SpirV, true, 1u, false)]
    [InlineData(ShaderTarget.Wgsl, false, 1u, false)]
    [InlineData(ShaderTarget.SpirV, true, 1u, true)]
    [InlineData(ShaderTarget.Wgsl, false, 1u, true)]
    [InlineData(ShaderTarget.Wgsl, true, 1u, false)]
    [InlineData(ShaderTarget.SpirV, false, 1u, false)]
    [InlineData(ShaderTarget.SpirV, true, 256u, false)]
    public async Task InitialInstructionWritesCoverWholeAllocationAsync(ShaderTarget target, bool addressed, uint alignment, bool partitioned)
    {
        var device = new ProfilingDevice
        {
            Caps = new()
            {
                ShaderTarget = target,
                PreferDrawLocalArgumentTables = !addressed,
                MaxBufferSize = 1UL << 30,
                ArgumentTableBindingLimits = new() { UsesBufferDeviceAddresses = addressed, BufferRangeAlignment = alignment, BuffersPerDraw = partitioned ? 2u : uint.MaxValue },
            },
        };
        using var renderer = new Renderer2D(device, LegacyDrawRenderers2D.Create());
        using var image = new DispatchTexture();
        using IGraphicsTextureView view = image.CreateView();
        using var targetImage = new DispatchTexture();
        using IGraphicsTextureView targetView = targetImage.CreateView();
        using var sampler = new DispatchSampler();
        var source = new Image2D(view, sampler);
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int i = 0; i < 3; i++)
        {
            canvas.DrawImage(source, new(0, 0, 8, 8), new(i, 0, 8, 8));
        }

        using PreparedDraw2D prepared = await renderer.PrepareAsync(canvas.End(), new() { View = targetView });
        Assert.Equal(addressed && alignment == 1 && !partitioned ? 1 : 3, device.InstructionUploads.Count);
        Assert.Equal(partitioned || !addressed ? 3 : 1, device.Tables.Count);
        Assert.All(device.InstructionUploads, upload =>
        {
            Assert.Equal(0ul, upload.Offset);
            Assert.Equal(upload.Count, (ulong)upload.Written);
        });

        int offset = 0;
        foreach ((ulong Count, ulong Offset, int Written) upload in device.InstructionUploads)
        {
            DrawingInstruction[] instructions = device.Instructions.Skip(offset).Take(upload.Written).ToArray();
            IArgumentTable table = ProfilingDevice.Owner(instructions[0].Texture);
            Assert.All(instructions, instruction =>
            {
                Assert.Same(table, ProfilingDevice.Owner(instruction.Texture));
                Assert.Same(table, ProfilingDevice.Owner(instruction.Sampler));
            });
            offset += upload.Written;
        }
    }

    /// <summary>Fixed pages initialize every typed stream while registering the whole table within its native budget.</summary>
    /// <param name="target">The compiled shader format, independent of device capabilities.</param>
    /// <param name="ordered">Whether instances blend in draw order.</param>
    /// <param name="indexed">Whether texture references can vary within one draw.</param>
    /// <returns>The preparation completion.</returns>
    [Theory]
    [InlineData(ShaderTarget.SpirV, true, true)]
    [InlineData(ShaderTarget.Wgsl, false, false)]
    [InlineData(ShaderTarget.Wgsl, true, true)]
    [InlineData(ShaderTarget.SpirV, true, false)]
    [InlineData(ShaderTarget.Dxil, false, true)]
    public async Task FixedStreamsInitializeWholeAllocationsAsync(ShaderTarget target, bool ordered, bool indexed)
    {
        var device = new ProfilingDevice
        {
            Caps = new()
            {
                ShaderTarget = target,
                SupportsOrderedInstanceBlending = ordered,
                SupportsNonUniformTextureIndexing = indexed,
                MaxBufferSize = 1UL << 30,
                ArgumentTableBindingLimits = new() { BuffersPerDraw = 7 },
            },
        };
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using var image = new DispatchTexture();
        using IGraphicsTextureView view = image.CreateView();
        using var targetImage = new DispatchTexture();
        using IGraphicsTextureView targetView = targetImage.CreateView();
        using var sampler = new DispatchSampler();
        var source = new Image2D(view, sampler);
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int i = 0; i < 24; i++)
        {
            canvas.DrawImage(source, new(0, 0, 8, 8), new(i % 8, i % 8, 8, 8));
        }

        using PreparedDraw2D prepared = await renderer.PrepareAsync(canvas.End(), new() { View = targetView });
        Assert.Equal(24, device.Records.Count);
        Assert.Equal(4, device.ShaderUploads.Count);
        Assert.All(device.ShaderUploads, upload =>
        {
            Assert.Equal(0ul, upload.Offset);
            Assert.Equal(upload.Count, (ulong)upload.Written);
        });
        ArgumentTableDesc table = Assert.Single(device.Tables);
        Assert.Equal(5u, table.BufferCapacity);
        Assert.Equal(1u, table.TextureCapacity);
        Assert.Equal(1u, table.SamplerCapacity);
        Assert.True(table.BufferCapacity <= device.Caps.ArgumentTableBindingLimits.BuffersPerDraw);
        using var commands = new ProfilingCommands();
        prepared.Record(commands);
        IArgumentTable owner = Assert.Single(commands.Events.OfType<IArgumentTable>().Distinct());
        Assert.All(device.ShaderValues.SelectMany(value => value.Values), value => Assert.Same(owner, ((IShaderReference)value.Reference!).Table));
        RecordedDrawRange[] ranges = commands.Events.OfType<RecordedDrawRange>().ToArray();
        Assert.Equal(ordered && indexed ? 1 : 24, ranges.Length);
        Assert.All(ranges, range =>
        {
            Assert.Same(owner, ProfilingDevice.Owner(range.Records));
            Assert.Same(owner, ProfilingDevice.Owner(range.PageMetadata));
        });
    }
}

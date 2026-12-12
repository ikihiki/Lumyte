using System.Diagnostics.Tracing;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Validation;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Compares retained packet optimizations with independent legacy scalar and page draws.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Cross-label batches preserve texture order, alpha, clips and transforms through shrink, growth and replacement.</summary>
    /// <returns>The exact device readbacks and warm resource-reuse checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task OrderedPacketBatchesMatchLegacyPagesThroughMutationsAsync()
    {
        using var modes = new PacketParityModes();
        using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var device = new ValidationDevice(raw);
        await using var text = new TextDrawingContext2D(device, new() { MaxCellSize = 64 });
        DrawList2D[] contents = await PacketParityContentsAsync(text);
        Assert.True(text.Statistics.Pages >= 3, "The scene must cross independently owned atlas textures.");
        using var allocations = new PacketEvents();
        await using var oracle = new PacketParityOracle(device);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D group = scene.AddGroup(scene.Root, 0);
        DrawingViewport2D viewport = scene.AddViewport(group, 0, new(7.25f, 5.5f, 111.25f, 81.75f));
        DrawingNodeId2D[] nodes = Enumerable.Range(0, 24).Select(index => viewport.Insert(index, contents[index % 3], new(-4, -4, 32, 32))).ToArray();
        for (int index = 0; index < nodes.Length; index++)
        {
            viewport.SetWorldOffset(nodes[index], new(2.5 + ((index % 6) * 13.25), 3.75 + ((index / 6) * 15.125)));
        }

        PacketParityResult first = await oracle.CompareAsync(scene, "cold ordered textures");
        Assert.True(first.BatchDraws > 0 && first.BatchDraws < first.PageDraws, "Consecutive labels must actually use the cross-page batch.");
        Assert.True(first.LegacyBatchDraws > 0 && first.LegacyBatchDraws < first.PageDraws, "The legacy batch oracle must also batch consecutive labels.");
        Assert.True(first.CompactBuilds > 0, "The optimized oracle must actually create a compact cohort.");
        Assert.True(first.AabbCompactBuilds > 0, "The AABB oracle must use the compact representation with the original vertex geometry.");
        Assert.True(first.PageDraws <= first.ScalarDraws);
        Assert.Equal(first.PageDraws, first.BudgetDraws);
        int prepared = allocations.Prepared, pages = allocations.Pages;
        await oracle.CompareAsync(scene, "warm unchanged");
        viewport.SetCamera(new(2.375, -1.125, 1));
        await oracle.CompareAsync(scene, "warm fractional pan");
        Assert.Equal(prepared, allocations.Prepared);
        Assert.Equal(pages, allocations.Pages);

        for (int index = 0; index < nodes.Length; index++)
        {
            scene.Move(nodes[index], viewport.Node, nodes.Length - index - 1);
        }

        await oracle.CompareAsync(scene, "reversed translucent painter order");
        for (int index = 1; index < nodes.Length; index++)
        {
            scene.SetVisible(nodes[index], false);
        }

        PacketParityResult small = await oracle.CompareAsync(scene, "large to one active record");
        Assert.NotEqual(first.Pixels, small.Pixels);
        scene.SetVisible(nodes[0], false);
        PacketParityResult empty = await oracle.CompareAsync(scene, "zero active records");
        Assert.All(empty.Pixels, value => Assert.Equal(0, value));
        foreach (DrawingNodeId2D node in nodes)
        {
            scene.SetVisible(node, true);
        }

        await oracle.CompareAsync(scene, "regrow active tail");
        viewport.ReplaceContent(nodes[0], contents[3], new(-4, -4, 104, 32));
        await oracle.CompareAsync(scene, "replace one with mixed-texture run");
        viewport.ReplaceContent(nodes[0], contents[1], new(-4, -4, 32, 32));
        await oracle.CompareAsync(scene, "replace run with one glyph");

        var separator = new Canvas2D();
        separator.Begin();
        separator.FillPath(CoverageBox(16.125f, 12.375f, 78.625f, 48.875f), new SRgba<float>(0.9f, 0.1f, 0.8f, 0.3f));
        DrawingNodeId2D split = viewport.Insert(9, separator.End(), new(0, 0, 100, 64));
        await oracle.CompareAsync(scene, "shape between packet runs");

        // The preceding run already references the old shared cohort when the
        // later node changes. Its replacement must not retire live draw resources.
        viewport.ReplaceContent(nodes[0], contents[3], new(-4, -4, 104, 32));
        await oracle.CompareAsync(scene, "replace later node after earlier cohort run");
        viewport.ReplaceContent(nodes[0], contents[1], new(-4, -4, 32, 32));
        await oracle.CompareAsync(scene, "shrink later node after earlier cohort run");
        viewport.Remove(split);

        foreach (Matrix3x2 transform in new[]
        {
            Matrix3x2.CreateRotation(0.19f, new(64, 48)),
            new Matrix3x2(1, 0.13f, -0.21f, 0.91f, 10.25f, -3.375f),
            Matrix3x2.CreateScale(-0.85f, 1.15f) * Matrix3x2.CreateTranslation(121.375f, -4.125f),
        })
        {
            scene.SetTransform(group, transform);
            await oracle.CompareAsync(scene, "affine placement and transformed clip");
        }

        scene.SetTransform(group, Matrix3x2.Identity);
        viewport.SetCamera(new(1.375, -2.125, 0.43));
        await oracle.CompareAsync(scene, "distance-field minification");
        viewport.SetCamera(new(0, 0, 1.75));
        await oracle.CompareAsync(scene, "distance-field magnification");
        scene.SetClip(nodes[4], PacketParityTriangle());
        await oracle.CompareAsync(scene, "nonrectangular clip fallback");
        viewport.SetCamera(new(10000, 10000, 1));
        Assert.All((await oracle.CompareAsync(scene, "offscreen")).Pixels, value => Assert.Equal(0, value));
        viewport.SetCamera(new(0, 0, 1));
        await oracle.CompareAsync(scene, "revisit after fallback");
    }

    /// <summary>A rejected admission and later owner disposal preserve frozen packets and their external images.</summary>
    /// <returns>The failure retry, snapshot lifetime and exact legacy comparisons.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task PacketBatchesRetryAndRetainCapturedImagesAsync()
    {
        using var modes = new PacketParityModes();
        using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var device = new ValidationDevice(raw);
        await using var text = new TextDrawingContext2D(device, new() { MaxCellSize = 64 });
        DrawList2D[] contents = await PacketParityContentsAsync(text);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 129, 97));
        DrawingNodeId2D[] nodes = Enumerable.Range(0, 12).Select(index => viewport.Insert(index, contents[index % 3], new(-4, -4, 32, 32))).ToArray();
        for (int index = 0; index < nodes.Length; index++)
        {
            viewport.SetWorldOffset(nodes[index], new(6.25 + ((index % 6) * 15.5), 9.125 + ((index / 6) * 18.25)));
        }

        using DrawingSnapshot2D frozen = scene.CaptureSnapshot();
        PacketParityResult original;
        await using (var oracle = new PacketParityOracle(device))
        {
            await oracle.RejectAsync(scene);
            original = await oracle.CompareAsync(scene, "retry after late preparation failure");
            Assert.Contains(original.Pixels, value => value != 0);
            Assert.True(original.BatchDraws > 0 && original.BatchDraws < original.PageDraws);
            viewport.ReplaceContent(nodes[0], contents[3], new(-4, -4, 104, 32));
            viewport.Remove(nodes[1]);
            await oracle.RejectAsync(scene);
            PacketParityResult replaced = await oracle.CompareAsync(scene, "retry after replacement and removal");
            Assert.True(replaced.BatchDraws > 0 && replaced.BatchDraws < replaced.PageDraws);
        }

        scene.Dispose();
        await text.DisposeAsync();

        // The retained pipeline accepts live scene leases. Reinsert the frozen
        // entries after both original owners are gone, while the snapshot pins images.
        using var replay = new DrawingScene2D();
        DrawingViewport2D replayViewport = replay.AddViewport(replay.Root, 0, new(0, 0, 129, 97));
        int order = 0;
        foreach (DrawingSceneEntry2D entry in ((IDrawingSceneSource2D)frozen).Entries)
        {
            Assert.True(entry.LocalGeometryBounds.HasValue);
            Assert.True(entry.WorldOffset.HasValue);
            DrawingNodeId2D node = replayViewport.Insert(order++, entry.Content, entry.LocalGeometryBounds.Value);

            // Both viewports have origin zero and an identity camera. Restore only
            // the world placement, without applying the already resolved Transform.
            replayViewport.SetWorldOffset(node, entry.WorldOffset.Value);
        }

        await using (var replayOracle = new PacketParityOracle(device))
        {
            PacketParityResult captured = await replayOracle.CompareAsync(replay, "snapshot after scene, Text and session disposal");
            Assert.True(captured.BatchDraws > 0 && captured.BatchDraws < captured.PageDraws);
            Assert.Equal(original.Pixels, captured.Pixels);
        }

        frozen.Dispose();
        await using (var replayOracle = new PacketParityOracle(device))
        {
            PacketParityResult retained = await replayOracle.CompareAsync(replay, "replayed scene owns images after snapshot disposal");
            Assert.True(retained.BatchDraws > 0 && retained.BatchDraws < retained.PageDraws);
            Assert.Equal(original.Pixels, retained.Pixels);
        }
    }

    /// <summary>A clip crossing only a pixel corner retains single-sample paint when every coverage sample is inside.</summary>
    /// <returns>The compact, legacy batch, page and scalar readback comparisons.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task PacketClipCornerOutsideCoverageSamplesMatchesLegacyAsync()
    {
        using var modes = new PacketParityModes();
        using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var device = new ValidationDevice(raw);
        await using var text = new TextDrawingContext2D(device, new() { MaxCellSize = 64 });
        DrawList2D[] contents = await PacketParityContentsAsync(text);
        await using var oracle = new PacketParityOracle(device);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D group = scene.AddGroup(scene.Root, 0);
        var bounds = new Rect2D(7.25f, 5.5f, 111.25f, 81.75f);
        var transform = Matrix3x2.CreateRotation(0.19f, new(64, 48));
        scene.SetTransform(group, transform);
        DrawingViewport2D viewport = scene.AddViewport(group, 0, bounds);
        DrawingNodeId2D edge = viewport.Insert(0, contents[1], new(-4, -4, 32, 32));
        DrawingNodeId2D distant = viewport.Insert(1, contents[0], new(-4, -4, 32, 32));
        viewport.SetWorldOffset(edge, new(0.125, 0));
        viewport.SetWorldOffset(distant, new(50, 40));
        Assert.True(Matrix3x2.Invert(transform, out Matrix3x2 inverse));
        var pixel = new Vector2(15, 2);
        Assert.False(Inside(Vector2.Transform(pixel, inverse)));
        FillRectCommand2D rectangle = Assert.IsType<FillRectCommand2D>(Assert.Single(contents[1].Commands));
        Matrix3x2 shapeToDevice = rectangle.State.Transform * Matrix3x2.CreateTranslation(bounds.X + 0.125f, bounds.Y) * transform;
        Assert.True(Matrix3x2.Invert(shapeToDevice, out Matrix3x2 shapeInverse));
        foreach (Vector2 corner in new Vector2[] { new(0, 0), new(1, 0), new(0, 1), new(1, 1) })
        {
            var point = Vector2.Transform(pixel + corner, shapeInverse);
            Assert.True(
                point.X >= rectangle.Rect.X && point.Y >= rectangle.Rect.Y
                && point.X <= rectangle.Rect.X + rectangle.Rect.Width && point.Y <= rectangle.Rect.Y + rectangle.Rect.Height,
                "The complete pixel footprint must be inside the drawing rectangle, independently of the glyph contour.");
        }

        for (int sample = 0; sample < 16; sample++)
        {
            Vector2 point = pixel + new Vector2(((sample % 4) + 0.5f) / 4, ((sample / 4) + 0.5f) / 4);
            Assert.True(Inside(Vector2.Transform(point, inverse)), "All sixteen coverage sample centers must be inside the rotated viewport.");
        }

        PacketParityResult result = await oracle.CompareAsync(scene, "clip corner outside but all coverage samples inside");
        Assert.True(result.CompactBuilds > 0);
        Assert.True(result.BatchDraws > 0 && result.BatchDraws < result.PageDraws);
        Assert.InRange(result.Pixels[(((2 * 129) + 15) * 4) + 3], 1, 254);

        bool Inside(Vector2 point) => point.X >= bounds.X && point.Y >= bounds.Y && point.X < bounds.X + bounds.Width && point.Y < bounds.Y + bounds.Height;
    }

    private static async Task<DrawList2D[]> PacketParityContentsAsync(TextDrawingContext2D text)
    {
        var shape = new GlyphShape2D(CoverageBox(0, 0, 24, 24));
        var hole = new PathBuilder2D();
        hole.MoveTo(new(0, 0));
        hole.LineTo(new(24, 0));
        hole.LineTo(new(24, 24));
        hole.LineTo(new(0, 24));
        hole.Close();
        hole.MoveTo(new(6, 6));
        hole.LineTo(new(6, 18));
        hole.LineTo(new(18, 18));
        hole.LineTo(new(18, 6));
        hole.Close();
        var cutout = new GlyphShape2D(hole.Build());
        UnicodeGlyphSource2D[] sources = [new UnicodeSource(shape, cutout), new UnicodeSource(shape, cutout), new UnicodeSource(shape, cutout)];
        SRgba<float>[] colors = [new(1, 0.1f, 0.05f, 1), new(0.05f, 0.2f, 1, 0.55f), new(0.15f, 0.9f, 0.2f, 1)];
        var style = new GlyphRunStyle2D { HaloWidth = 1.5f, HaloColor = new(0.8f, 0.2f, 0.9f, 0.4f) };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var result = new DrawList2D[4];
        for (int index = 0; index < 3; index++)
        {
            var glyph = new GlyphPlacement2D(cutout, Matrix3x2.Identity) { Unicode = new(sources[index], 0x42) };
            result[index] = await text.GetDrawingAsync(new([glyph], PaintGraph2D.Solid(colors[index])), style: index == 1 ? null : style, cancellationToken: deadline.Token);
        }

        GlyphPlacement2D[] glyphs = Enumerable.Range(0, 7).Select(index => new GlyphPlacement2D(index % 2 == 0 ? shape : cutout, Matrix3x2.CreateTranslation(index * 12.25f, 0)) { Unicode = new(sources[index % 3], index % 2 == 0 ? 0x41 : 0x42) }).ToArray();
        result[3] = await text.GetDrawingAsync(new(glyphs, PaintGraph2D.Solid(colors[0])), style: style, cancellationToken: deadline.Token);
        Assert.All(result, content => Assert.All(content.Commands, command => Assert.IsType<DistanceFieldPaintNode2D>(Assert.IsType<FillRectCommand2D>(command).Paint.Root)));
        return result;
    }

    private static Path2D PacketParityTriangle()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(1.125f, -2.375f));
        path.LineTo(new(26.875f, 4.125f));
        path.LineTo(new(10.375f, 26.625f));
        path.Close();
        return path.Build();
    }

    private readonly record struct PacketParityResult(byte[] Pixels, int ScalarDraws, int PageDraws, int BatchDraws, int BudgetDraws, int LegacyBatchDraws, int CompactBuilds, int AabbCompactBuilds);

    private sealed class PacketParityModes : IDisposable
    {
        private static readonly string[] _variables = ["LUMYTE_PACKET_DRAW_MODE", "LUMYTE_PACKET_BATCH_BYTES", "LUMYTE_DRAWING2D_DISABLE_COMPACT_DISTANCE_FIELDS", "LUMYTE_PACKET_QUAD_MODE"];
        private readonly string?[] _original = _variables.Select(Environment.GetEnvironmentVariable).ToArray();

        public void Dispose()
        {
            for (int index = 0; index < _variables.Length; index++)
            {
                Environment.SetEnvironmentVariable(_variables[index], _original[index]);
            }
        }

        internal static void Set(int mode)
        {
            Environment.SetEnvironmentVariable(_variables[0], mode switch { 0 => "Scalar", 1 => "Page", 6 => null, _ => "Batch" });
            Environment.SetEnvironmentVariable(_variables[1], mode == 3 ? "0" : null);
            Environment.SetEnvironmentVariable(_variables[2], mode < 2 || mode == 4 ? "1" : null);
            Environment.SetEnvironmentVariable(_variables[3], mode == 5 ? "Aabb" : null);
        }
    }

    private sealed class PacketParityOracle : IAsyncDisposable
    {
        private readonly IGraphicDevice _device;
        private readonly DrawingPipelineResources2D _resources;
        private readonly GraphicsPipelineSession[] _sessions = new GraphicsPipelineSession[7];
        private readonly DrawingRenderer2D[] _renderers = new DrawingRenderer2D[7];
        private readonly IGraphicsTexture[] _targets = new IGraphicsTexture[7];
        private readonly bool[] _readBack = new bool[7];
        private readonly PacketDrawEvents _events = new();
        private readonly PacketCompactEvents _compactEvents = new();
        private readonly TextureDesc _description = new() { Width = 129, Height = 97, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };

        internal PacketParityOracle(IGraphicDevice device)
        {
            _device = device;
            _resources = new(device);
            for (int index = 0; index < _sessions.Length; index++)
            {
                PacketParityModes.Set(index);
                _targets[index] = device.CreateTexture(_description);
                _sessions[index] = new(device, new GraphicsSessionLayoutBuilder().Build(), new());
                _renderers[index] = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline)
                    .Select(commands => commands.Any(command => command.State.PreparationGroup is DrawingPacketId2D || command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D }), DrawingPipelineComponents2D.PreparedContent).Build(_sessions[index]);
            }
        }

        public async ValueTask DisposeAsync()
        {
            foreach (DrawingRenderer2D renderer in _renderers)
            {
                renderer.Dispose();
            }

            foreach (GraphicsPipelineSession session in _sessions)
            {
                await session.DisposeAsync();
            }

            foreach (IGraphicsTexture target in _targets)
            {
                target.Dispose();
            }

            _resources.Dispose();
            _events.Dispose();
            _compactEvents.Dispose();
        }

        internal async Task<PacketParityResult> CompareAsync(DrawingScene2D scene, string stage)
        {
            byte[]? expected = null, actual = null;
            int[] draws = new int[7];
            int[] compactBuilds = new int[7];
            foreach (int mode in new[] { 0, 1, 4, 5, 2, 3, 6 })
            {
                PacketParityModes.Set(mode);
                _events.Reset();
                _compactEvents.Reset();
                IGraphicsTexture texture = _targets[mode];
                using (DrawingSceneReadLease2D read = scene.Borrow())
                {
                    var target = new DrawingTarget2D { Description = _description, Image = new(texture, _readBack[mode] ? TextureState.CopySource : TextureState.Undefined, _readBack[mode] ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default), LoadOp = AttachmentLoadOp.Clear };
                    await _sessions[mode].ExecuteAsync(new Definition(_renderers[mode], _resources), (read, target));
                }

                byte[] pixels = await PixelsAsync(_device, texture);
                _readBack[mode] = true;
                draws[mode] = _events.Draws;
                if (mode is 2 or 5)
                {
                    compactBuilds[mode] = _compactEvents.Created;
                }
                else
                {
                    Assert.Equal(0, _compactEvents.Created);
                }

                if (mode is 0 or 1 or 3 or 6)
                {
                    Assert.Equal(0, _compactEvents.BatchCreated);
                }

                if (expected is null)
                {
                    expected = pixels;
                }
                else
                {
                    int first = -1, maximum = 0, different = 0;
                    double squared = 0;
                    for (int index = 0; index < pixels.Length; index++)
                    {
                        int delta = Math.Abs(pixels[index] - expected[index]);
                        if (delta != 0)
                        {
                            first = first < 0 ? index : first;
                            different++;
                        }

                        maximum = Math.Max(maximum, delta);
                        squared += delta * delta;
                    }

                    double rms = Math.Sqrt(squared / pixels.Length);
                    if (first >= 0)
                    {
                        int x = (first / 4) % (int)_description.Width, y = first / 4 / (int)_description.Width;
                        string dump = SaveDifference(expected, pixels, stage, mode, x, y, first % 4, different, maximum, rms);
                        Assert.Fail($"Packet parity: {stage}, mode {mode}, first pixel ({x},{y}) channel {first % 4}, different bytes {different}, maximum delta {maximum}, RMS {rms:F6}. Dump: {dump}");
                    }
                }

                if (mode == 2)
                {
                    actual = pixels;
                }
            }

            Assert.Equal(draws[1], draws[6]);
            return new(actual!, draws[0], draws[1], draws[2], draws[3], draws[4], compactBuilds[2], compactBuilds[5]);
        }

        internal async Task RejectAsync(DrawingScene2D scene)
        {
            PacketParityModes.Set(2);
            IGraphicsTexture texture = _targets[2];
            using DrawingSceneReadLease2D read = scene.Borrow();
            var target = new DrawingTarget2D { Description = _description, Image = new(texture, _readBack[2] ? TextureState.CopySource : TextureState.Undefined, _readBack[2] ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default), LoadOp = AttachmentLoadOp.Clear };
            InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await _sessions[2].ExecuteAsync(new PacketRejectedDefinition(_renderers[2], _resources), (read, target)));
            Assert.Equal("Injected packet preparation rejection.", failure.Message);
            await _sessions[2].ResetAsync();
        }

        private string SaveDifference(byte[] expected, byte[] actual, string stage, int mode, int x, int y, int channel, int differentBytes, int maximumDelta, double rms)
        {
            string root = Environment.GetEnvironmentVariable("LUMYTE_PACKET_PARITY_DIAGNOSTICS") ?? Path.Combine(Path.GetTempPath(), "Lumyte.PacketParity");
            string directory = Path.Combine(root, Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, "scalar.rgba"), expected);
                File.WriteAllBytes(Path.Combine(directory, "actual.rgba"), actual);
                File.WriteAllText(Path.Combine(directory, "difference.json"), JsonSerializer.Serialize(new
                {
                    stage,
                    mode,
                    modeName = mode switch { 0 => "Scalar", 1 => "Page", 2 => "ActualQuadBatch", 3 => "ZeroBudget", 4 => "LegacyBatch", 5 => "CompactAabbBatch", _ => "DefaultPage" },
                    width = _description.Width,
                    height = _description.Height,
                    format = "RGBA8 sRGB",
                    x,
                    y,
                    channel,
                    differentBytes,
                    maximumDelta,
                    rms,
                }));
                return directory;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                return "unavailable: " + failure.Message;
            }
        }
    }

    private sealed class PacketCompactEvents : EventListener
    {
        internal int Created { get; private set; }

        internal int BatchCreated { get; private set; }

        internal void Reset()
        {
            Created = 0;
            BatchCreated = 0;
        }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Lumyte-Graphics-Allocation-Profiling")
            {
                EnableEvents(source, EventLevel.Informational, EventKeywords.All);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs data)
        {
            if (data.EventName == "PacketCompactBatchCreated")
            {
                Created++;
            }
            else if (data.EventName == "PacketBatchCreated")
            {
                BatchCreated++;
            }
        }
    }

    private sealed class PacketRejectedDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            builder.Retain(new PacketRejectedPreparation());
        }
    }

    private sealed class PacketRejectedPreparation : IGraphicsPipelineAsyncPreparation
    {
        public bool RequiresAsyncPreparation => true;

        public void Validate()
        {
        }

        public void Prepare(GraphicsPipelinePreparationContext context) => throw new InvalidOperationException("Injected packet preparation rejection.");

        public ValueTask PrepareAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken) => throw new InvalidOperationException("Injected packet preparation rejection.");

        public void Dispose()
        {
        }
    }
}

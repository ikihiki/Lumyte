using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks stable selection caching and dynamic predicate compatibility without native rendering.</summary>
public sealed partial class DrawingSceneSelectionTests
{
    /// <summary>Stable command routing survives placement changes, hiding and reentry while replacement retires its cache.</summary>
    [Fact]
    public void StableSelectionPreservesPainterOrderAndLifetime()
    {
        using var fixture = new Fixture(true);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, Content());
        fixture.Append(scene);
        Assert.Equal(new[] { "A0", "B1", "A2" }, fixture.Draws);
        int selected = fixture.Selected;
        long retained = fixture.Retained;
        scene.SetTransform(node, Matrix3x2.CreateTranslation(2, 3));
        fixture.Append(scene);
        Assert.Equal(selected, fixture.Selected);
        Assert.Equal(retained, fixture.Retained);
        Assert.Equal(new[] { "A0", "B1", "A2" }, fixture.Draws);
        scene.SetVisible(node, false);
        fixture.Append(scene);
        Assert.Empty(fixture.Draws);
        Assert.Equal(selected, fixture.Selected);
        Assert.Equal(retained, fixture.Retained);
        scene.SetVisible(node, true);
        fixture.Append(scene);
        Assert.Equal(selected, fixture.Selected);
        Assert.Equal(new[] { "A0", "B1", "A2" }, fixture.Draws);
        scene.ReplaceContent(node, Content());
        Assert.True(fixture.Retained < retained);
        fixture.Append(scene);
        Assert.Equal(selected * 2, fixture.Selected);
        Assert.Equal(retained, fixture.Retained);
        scene.Remove(node);
        fixture.Append(scene);
        Assert.Empty(fixture.Draws);
        Assert.True(fixture.Retained < retained);
        fixture.Dispose();
        Assert.Equal(0, fixture.Retained);
    }

    /// <summary>Uncached predicates still observe captured mutable state on every admission.</summary>
    [Fact]
    public void DynamicPredicatesAreReevaluatedByDefault()
    {
        using var fixture = new Fixture(false);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, Content());
        fixture.Append(scene);
        Assert.Equal(new[] { "A0", "B1", "A2" }, fixture.Draws);
        int selected = fixture.Selected;
        fixture.Match = false;
        fixture.Append(scene);
        Assert.True(fixture.Selected > selected);
        Assert.Equal(new[] { "B0", "B1", "B2" }, fixture.Draws);
        fixture.Match = true;
        fixture.Append(scene);
        Assert.Equal(new[] { "A0", "B1", "A2" }, fixture.Draws);
    }

    /// <summary>Scene switches and whole-record rules cannot reuse selection across owners or changed content.</summary>
    [Fact]
    public void WholeRecordingSelectionIsSceneScoped()
    {
        using var fixture = new Fixture(true, true);
        using var first = new DrawingScene2D();
        using var second = new DrawingScene2D();
        DrawList2D content = Content();
        first.Insert(first.Root, 0, content);
        second.Insert(second.Root, 0, content);
        fixture.Append(first);
        Assert.Equal(1, fixture.Selected);
        fixture.Append(first);
        Assert.Equal(1, fixture.Selected);
        fixture.Append(second);
        Assert.Equal(2, fixture.Selected);
        fixture.Append(first);
        Assert.Equal(3, fixture.Selected);
        Assert.Equal(new[] { "A0", "A1", "A2" }, fixture.Draws);
    }

    /// <summary>Selection shares existing run reservations and repeated replacement cannot accumulate metadata.</summary>
    [Fact]
    public void CachedSelectionFitsExistingRunBudget()
    {
        using var baseline = new Fixture(false);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, Content());
        baseline.Append(scene);
        long budget = baseline.Retained;
        using var cached = new Fixture(true) { Maximum = budget };
        for (int iteration = 0; iteration < 32; iteration++)
        {
            scene.ReplaceContent(node, Content());
            cached.Append(scene);
            Assert.Equal(budget, cached.Retained);
            Assert.Equal(new[] { "A0", "B1", "A2" }, cached.Draws);
        }
    }

    /// <summary>A failed partial admission cannot leave a complete selection pointing at missing runs.</summary>
    [Fact]
    public void PartialBudgetFailureRetriesSelection()
    {
        using var baseline = new Fixture(false);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, Content());
        baseline.Append(scene);
        using var cached = new Fixture(true) { Maximum = baseline.Retained - 1 };
        Assert.Throws<InvalidOperationException>(() => cached.Append(scene));
        int selected = cached.Selected;
        cached.Maximum = baseline.Retained;
        cached.Append(scene);
        Assert.True(cached.Selected > selected);
        Assert.Equal(new[] { "A0", "B1", "A2" }, cached.Draws);
        Assert.Equal(baseline.Retained, cached.Retained);
    }

    private static DrawList2D Content()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int i = 0; i < 3; i++)
        {
            canvas.FillRect(new(i, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        }

        return canvas.End();
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CpuGraphicsDevice _device = new();
        private readonly DrawingPipelineResources2D _resources;
        private readonly IGraphicsTexture _target;
        private readonly DrawingTarget2D _description;
        private readonly GraphicsRendererStorage _owner;
        private readonly DrawingComponentSceneState2D _state;
        private bool _disposed;

        internal Fixture(bool cache, bool whole = false)
        {
            _resources = new(_device);
            var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
            _target = _device.CreateTexture(description);
            _description = new() { Description = description, Image = new(_target, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Load };
            _owner = new(Reserve, bytes => Retained -= bytes);
            var a = new DrawingPipelineComponent2D(_ => new Capture("A", Draws, Entries));
            var b = new DrawingPipelineComponent2D(_ => new Capture("B", Draws, Entries));
            DrawingComponentPolicy2D policy = whole
                ? new DrawingComponentPolicy2D(b, [(MatchWhole, a)], [], cache)
                : new DrawingComponentPolicy2D(b, [], [(MatchCommand, a)], cache);
            _state = new(_owner, policy);
        }

        internal List<string> Draws { get; } = [];

        internal List<DrawingSceneEntry2D> Entries { get; } = [];

        internal long RoutingBuilds => _state.RoutingBuildCount;

        internal int Selected { get; private set; }

        internal long Retained { get; private set; }

        internal bool Match { get; set; } = true;

        internal long Maximum { get; set; } = long.MaxValue;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _state.Dispose();
            _owner.Release();
            _resources.Dispose();
            _target.Dispose();
            _device.Dispose();
        }

        internal void Append(DrawingScene2D scene, Predicate<DrawingSceneEntry2D>? select = null)
        {
            Draws.Clear();
            Entries.Clear();
            using DrawingSceneReadLease2D read = scene.Borrow();
            using var builder = new GraphicsPipelineBuilder(_device);
            _state.Append(builder, new(scene, ((IDrawingSceneSource2D)read).Entries), _description, _resources, _device.Caps, default, select);
        }

        private void Reserve(long bytes)
        {
            if (Retained + bytes > Maximum)
            {
                throw GraphicsResidentBudget.Exceeded();
            }

            Retained += bytes;
        }

        private bool MatchWhole(IReadOnlyList<DrawingCommand2D> commands)
        {
            Selected++;
            return Match;
        }

        private bool MatchCommand(DrawingCommand2D command)
        {
            Selected++;
            return Match && ((FillRectCommand2D)command).Rect.X % 2 == 0;
        }
    }

    private sealed class Capture(string name, List<string> draws, List<DrawingSceneEntry2D> entries) : IDrawingSceneComponentState2D
    {
        public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
        {
            foreach (DrawingSceneEntry2D entry in source.Entries.Where(entry => entry.Visible && (select is null || select(entry))))
            {
                entries.Add(entry);
                foreach (FillRectCommand2D command in entry.Content.Commands.Cast<FillRectCommand2D>())
                {
                    draws.Add(name + command.Rect.X);
                }
            }
        }

        public void Recorded(IGraphicsCommandBuffer commands)
        {
        }

        public bool Complete(IGraphicsCommandBuffer commands) => true;

        public void Dispose()
        {
        }
    }
}

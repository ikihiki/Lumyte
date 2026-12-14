using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks reference recording, precision validity and shared CPU ownership.</summary>
public sealed class ContentPrecomputationTests
{
    /// <summary>Optional host analysis preserves all commands while input-budget and cancellation checks remain strict.</summary>
    [Fact]
    public void DeferredGeometryRetainsCompleteInputsWithinBudget()
    {
        DrawList2D drawing = Drawing();
        var options = new DrawingContentPrecomputationOptions2D { MaxCpuBytes = 4096, ExpectedMaximumPhysicalScale = 4 };
        Assert.Throws<NotSupportedException>(() => DrawingContentCompiler2D.Precompute(drawing, options));
        PrecomputedDrawingContent2D prepared = DrawingContentCompiler2D.Precompute(drawing, options with { AllowDeferredGeometry = true });
        Assert.Same(drawing, prepared.Content);
        Assert.Equal(1, prepared.DeferredPathCount);
        Assert.Empty(prepared.Paths);
        Assert.InRange(prepared.EstimatedCpuBytes, 1, options.MaxCpuBytes);
        Assert.Throws<NotSupportedException>(() => DrawingContentCompiler2D.Precompute(drawing, options with { AllowDeferredGeometry = true, MaxCpuBytes = 128 }));
        Assert.Throws<OperationCanceledException>(() => DrawingContentCompiler2D.Precompute(drawing, options with { AllowDeferredGeometry = true }, new CancellationToken(true)));
    }

    /// <summary>Conservative bounds preserve control points rather than changing collision geometry.</summary>
    [Fact]
    public void ControlBoundsIncludeCurveControlsAndHandleEmptyPaths()
    {
        var path = new PathBuilder2D();
        Assert.Equal(default, path.Build().ControlBounds);
        path.MoveTo(new(-2, 3));
        path.QuadraticTo(new(100, -30), new(6, 8));
        path.Close();
        Assert.Equal(new Rect2D(-2, -30, 102, 38), path.Build().ControlBounds);
    }

    /// <summary>Incremental accounting equals a full union after duplicate and shared-owner changes.</summary>
    [Fact]
    public void MemoryTrackerCountsSharedOwnersAndRejectsUnbalancedRelease()
    {
        PrecomputedDrawingContent2D first = DrawingContentCompiler2D.Precompute(Drawing(), new());
        FillPathCommand2D fill = Assert.IsType<FillPathCommand2D>(Assert.Single(first.Content.Commands));
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(fill.Path, new SRgba<float>(0, 1, 0, 1));
        PrecomputedDrawingContent2D second = DrawingContentCompiler2D.Precompute(canvas.End(), new(), first);
        var tracker = new DrawingContentMemoryTracker2D();
        tracker.Add(first);
        tracker.Add(first);
        tracker.Add(second);
        long union = DrawingContentCompiler2D.EstimateRetainedCpuBytes(new[] { first, second });
        Assert.Equal(union, tracker.EstimatedCpuBytes);
        tracker.Remove(first);
        Assert.Equal(union, tracker.EstimatedCpuBytes);
        tracker.Remove(first);
        Assert.Equal(second.EstimatedCpuBytes, tracker.EstimatedCpuBytes);
        Assert.Throws<ArgumentException>(() => tracker.Remove(first));
        Assert.Equal(second.EstimatedCpuBytes, tracker.EstimatedCpuBytes);
        tracker.Clear();
        Assert.Equal(0, tracker.EstimatedCpuBytes);
    }

    /// <summary>Empty parents may be rerecorded while their children's resolved properties still invalidate.</summary>
    [Fact]
    public void PlacementCacheIgnoresEmptyContentButTracksDescendants()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        using var scene = new DrawingScene2D();
        DrawingNodeId2D parent = scene.Insert(scene.Root, 0, canvas.End());
        DrawingNodeId2D child = scene.Insert(parent, 0, Drawing());
        var cache = new DrawingScenePlacementCache2D();
        DrawList2D first = Read();
        canvas.Begin();
        scene.ReplaceContent(parent, canvas.End());
        Assert.Same(first, Read());
        Assert.False(cache.Changed);
        scene.SetTransform(parent, Matrix3x2.CreateTranslation(10, 20));
        Assert.NotSame(first, Read());
        Assert.True(cache.Changed);
        Assert.Equal(new Vector2(10, 20), Read().Commands[0].State.Transform.Translation);
        scene.Remove(child);
        Assert.Equal(0, Read().Count);
        Assert.Equal(0, Read().Count);
        Assert.False(cache.Changed);

        DrawList2D Read()
        {
            using DrawingSceneReadLease2D lease = scene.Borrow();
            return cache.Get(((IDrawingSceneSource2D)lease).Entries);
        }
    }

    /// <summary>Image ownership traverses nested shared content rather than just the root commands.</summary>
    [Fact]
    public void NestedImagesRemainPinnedBySceneContent()
    {
        using var texture = new DispatchTexture();
        var image = new Image2D(texture.CreateView(), new DispatchSampler());
        ImageResourceRegistry2D.Resource resource = ImageResourceRegistry2D.Register(image);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawImage(image, new(0, 0, 1, 1), new(0, 0, 1, 1));
        DrawList2D child = canvas.End();
        canvas.Begin();
        canvas.DrawContent(child);
        canvas.DrawContent(child);
        DrawList2D parent = canvas.End();
        canvas.Begin();
        canvas.DrawContent(parent);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, canvas.End());
        Assert.True(resource.IsReferenced);
        Assert.Null(resource.TryAcquireWrite());
        scene.Dispose();
        Assert.False(resource.IsReferenced);
        using ImageResourceRegistry2D.Resource.WriteLease writer = resource.TryAcquireWrite()!;
        Assert.NotNull(writer);
    }

    /// <summary>Reference recording keeps one immutable payload and snapshots instance arrays.</summary>
    [Fact]
    public void ReferencesPreserveIdentityOrderAndSnapshotInstances()
    {
        DrawList2D content = Drawing();
        DrawingContentInstance2D[] instances = { new DrawingContentInstance2D(content, Matrix3x2.CreateTranslation(7, 3)), new DrawingContentInstance2D(content, Matrix3x2.CreateTranslation(20, 4)) };
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(2, 1, 80, 70));
        canvas.DrawContentInstances(instances);
        DrawList2D drawing = canvas.End();
        instances[0] = default;
        Assert.Equal(1, drawing.Count);
        Assert.Equal(2, drawing.Commands.Count);
        ContentReferenceCommand2D reference = Assert.IsType<ContentReferenceCommand2D>(Assert.Single(drawing.DirectCommands));
        Assert.Same(content, reference.Instances[0].Content);
        FillPathCommand2D first = Assert.IsType<FillPathCommand2D>(drawing.Commands[0]);
        Assert.Same(((FillPathCommand2D)content.Commands[0]).Path, first.Path);
        Assert.Equal(new Vector2(7, 3), first.State.Transform.Translation);
        Assert.Equal(new Vector2(20, 4), drawing.Commands[1].State.Transform.Translation);
        Assert.Equal(Matrix3x2.Identity, Assert.Single(first.State.Clip.Elements).Transform);
    }

    /// <summary>Invalid instances fail atomically and empty reference graphs cannot expand exponentially.</summary>
    [Fact]
    public void InvalidReferencesDoNotMutateAndWorkIsBounded()
    {
        DrawList2D content = Drawing();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 1, 1), new SRgba<float>(1, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => canvas.DrawContentInstances(new[] { new DrawingContentInstance2D(content, Matrix3x2.Identity), new DrawingContentInstance2D(content, Matrix3x2.CreateScale(float.NaN)) }));
        Assert.Equal(1, canvas.End().Count);
        var empty = new Canvas2D();
        empty.Begin();
        DrawList2D graph = empty.End();
        bool rejected = false;
        for (int depth = 0; depth < 64; depth++)
        {
            canvas.Begin();
            try
            {
                canvas.DrawContentInstances(new[] { new DrawingContentInstance2D(graph, Matrix3x2.Identity), new DrawingContentInstance2D(graph, Matrix3x2.Identity) });
                graph = canvas.End();
            }
            catch (NotSupportedException)
            {
                rejected = true;
                Assert.Equal(0, canvas.End().Count);
                break;
            }
        }

        Assert.True(rejected);
    }

    /// <summary>Paint replacement shares shape analysis; approximation validity excludes excessive scale.</summary>
    [Fact]
    public void PrecomputationSharesOwnersAndChecksPhysicalPrecision()
    {
        DrawList2D content = Drawing();
        var options = new DrawingContentPrecomputationOptions2D { ExpectedMaximumPhysicalScale = 2 };
        PrecomputedDrawingContent2D first = DrawingContentCompiler2D.Precompute(content, options);
        var fill = (FillPathCommand2D)content.Commands[0];
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(fill.Path, new SRgba<float>(0, 1, 0, 1));
        PrecomputedDrawingContent2D second = DrawingContentCompiler2D.Precompute(canvas.End(), options, first);
        Assert.Same(first.Paths[fill.Path], second.Paths[fill.Path]);
        Assert.NotNull(second.Find(fill.Path, Matrix3x2.CreateScale(2)));
        Assert.Null(second.Find(fill.Path, Matrix3x2.CreateScale(1, 3)));
        Assert.True(DrawingContentCompiler2D.EstimateRetainedCpuBytes(new[] { first, second }) < first.EstimatedCpuBytes + second.EstimatedCpuBytes);
        Assert.Throws<NotSupportedException>(() => DrawingContentCompiler2D.Precompute(content, options with { MaxCpuBytes = 128 }));
        Assert.Throws<OperationCanceledException>(() => DrawingContentCompiler2D.Precompute(content, options, new CancellationToken(true)));
        Assert.Throws<ArgumentOutOfRangeException>(() => DrawingContentCompiler2D.Precompute(content, options with { ExpectedMaximumPhysicalScale = float.PositiveInfinity }));
        Assert.Equal(first.EstimatedCpuBytes, DrawingContentCompiler2D.EstimateRetainedCpuBytes(new[] { first, first }));
    }

    /// <summary>Content-parent metrics cancel placement scale while preserving the parent transform.</summary>
    [Fact]
    public void StrokeMetricsKeepPlacementAndParentSeparate()
    {
        var child = new Canvas2D();
        child.Begin();
        child.DrawLine(new(1, 3), new(20, 3), new SRgba<float>(1, 1, 1, 1), new() { Width = 6, MetricSpace = StrokeMetricSpace2D.ContentParent });
        DrawList2D content = child.End();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Scale(new(3));
        canvas.DrawContent(content, Matrix3x2.CreateScale(2));
        DrawLineCommand2D command = Assert.IsType<DrawLineCommand2D>(Assert.Single(canvas.End().Commands));
        Assert.Equal(3, command.Style.Width);
        Assert.Equal(6, command.State.Transform.M11);
        Assert.Equal(StrokeMetricSpace2D.Local, command.Style.MetricSpace);
        canvas.Begin();
        canvas.Scale(new(3));
        canvas.DrawContent(content, Matrix3x2.CreateScale(2, 4));
        DrawLineCommand2D stretched = Assert.IsType<DrawLineCommand2D>(Assert.Single(canvas.End().Commands));
        Assert.Equal(new Vector2(2, 12), stretched.Start);
        Assert.Equal(6, stretched.Style.Width);
        Assert.Equal(3, stretched.State.Transform.M11);
    }

    /// <summary>Shared placement plans safely support concurrent CPU readers.</summary>
    [Fact]
    public void ConcurrentReadersDoNotMutateTheRecording()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawContent(Drawing(), Matrix3x2.CreateTranslation(12, 7));
        DrawList2D drawing = canvas.End();
        Parallel.For(0, 256, _ => Assert.Equal(new Vector2(12, 7), drawing.Commands[0].State.Transform.Translation));
        Assert.Equal(1, drawing.Count);
    }

    /// <summary>First and additional projected states are shared by source identity across concurrent readers.</summary>
    [Fact]
    public void ProjectedStatesPreserveIdentityAndClipOrderForMixedRuns()
    {
        var canvas = new Canvas2D();
        var color = new SRgba<float>(1, 1, 1, 1);
        var rect = new Rect2D(0, 0, 4, 4);
        canvas.Begin();
        canvas.FillRect(rect, color);
        canvas.Save();
        canvas.Translate(new(2, 3));
        canvas.ClipRect(rect);
        canvas.FillRect(rect, color);
        canvas.FillRect(rect, color);
        canvas.Translate(Vector2.Zero);
        canvas.FillRect(rect, color);
        canvas.Restore();
        canvas.FillRect(rect, color);
        DrawList2D child = canvas.End();
        canvas.Begin();
        canvas.ClipRect(new(0, 0, 40, 40));
        canvas.DrawContent(child, Matrix3x2.CreateTranslation(10, 20));
        DrawList2D drawing = canvas.End();

        var states = new DrawingState2D[256];
        Parallel.For(0, states.Length, i => states[i] = drawing.Commands[i % 5].State);
        for (int i = 0; i < states.Length; i++)
        {
            Assert.Same(states[i % 5], states[i]);
        }

        Assert.Same(states[0], states[4]);
        Assert.Same(states[1], states[2]);
        Assert.NotSame(states[1], states[3]);
        Assert.Equal(new Vector2(10, 20), states[0].Transform.Translation);
        Assert.Equal(new Vector2(12, 23), states[1].Transform.Translation);
        Assert.Single(states[0].Clip.Elements);
        Assert.Equal(2, states[1].Clip.Elements.Count);
        Assert.Equal(Matrix3x2.Identity, states[1].Clip.Elements[0].Transform);
        Assert.Equal(states[1].Transform, states[1].Clip.Elements[1].Transform);
    }

    private static DrawList2D Drawing()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(1, 1));
        path.CubicTo(new(50, 1), new(1, 50), new(50, 50));
        path.LineTo(new(1, 50));
        path.Close();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(1, 0, 0, 0.5f));
        return canvas.End();
    }
}

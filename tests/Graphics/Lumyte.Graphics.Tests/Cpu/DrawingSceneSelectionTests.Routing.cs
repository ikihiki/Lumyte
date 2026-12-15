using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks retained routing independently of mutable frame placement and selection.</summary>
public sealed partial class DrawingSceneSelectionTests
{
    /// <summary>Camera and clip changes update projected values without rebuilding the ordered route.</summary>
    [Fact]
    public void RoutingReusesStructureButSnapshotsCurrentPlacement()
    {
        using var fixture = new Fixture(true);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 100, 100));
        DrawingNodeId2D node = viewport.Insert(0, Content(), new(0, 0, 10, 10));
        fixture.Append(scene);
        DrawingSceneEntry2D original = fixture.Entries[0];
        long builds = fixture.RoutingBuilds;
        viewport.SetCamera(new(1, 2, 1));
        viewport.SetBounds(new(2, 3, 98, 97));
        fixture.Append(scene);
        Assert.Equal(builds, fixture.RoutingBuilds);
        Assert.NotEqual(original.Transform, fixture.Entries[0].Transform);
        Assert.Equal(new Rect2D(2, 3, 98, 97), fixture.Entries[0].ViewportBounds);
        Assert.Equal(new Rect2D(0, 0, 100, 100), original.ViewportBounds);
        Assert.Equal(Matrix3x2.Identity, original.Transform);
        scene.SetVisible(node, false);
        fixture.Append(scene);
        Assert.Empty(fixture.Entries);
        Assert.Equal(builds, fixture.RoutingBuilds);
        scene.SetVisible(node, true);
        fixture.Append(scene);
        Assert.Equal(new[] { "A0", "B1", "A2" }, fixture.Draws);
        Assert.Equal(builds, fixture.RoutingBuilds);
    }

    /// <summary>Reordering or adding nodes rebuilds routing while preserving selected content and painter order.</summary>
    [Fact]
    public void RoutingRefreshesForOrderAndMembership()
    {
        using var fixture = new Fixture(true);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D first = scene.Insert(scene.Root, 0, Content());
        DrawingNodeId2D second = scene.Insert(scene.Root, 1, Content());
        fixture.Append(scene);
        int selected = fixture.Selected;
        long builds = fixture.RoutingBuilds;
        Assert.Equal(new[] { first, first, first, second, second, second }, fixture.Entries.Select(entry => entry.Node));
        scene.Move(second, scene.Root, 0);
        fixture.Append(scene);
        Assert.Equal(builds + 1, fixture.RoutingBuilds);
        Assert.Equal(selected, fixture.Selected);
        Assert.Equal(new[] { second, second, second, first, first, first }, fixture.Entries.Select(entry => entry.Node));
        DrawingNodeId2D third = scene.Insert(scene.Root, 1, Content());
        fixture.Append(scene);
        Assert.Equal(builds + 2, fixture.RoutingBuilds);
        Assert.Equal(new[] { second, second, second, third, third, third, first, first, first }, fixture.Entries.Select(entry => entry.Node));
        scene.Remove(second);
        fixture.Append(scene);
        Assert.Equal(new[] { third, third, third, first, first, first }, fixture.Entries.Select(entry => entry.Node));
    }

    /// <summary>Invocation predicates remain dynamic even when immutable content selection is cached.</summary>
    [Fact]
    public void RoutingDoesNotCacheInvocationSelection()
    {
        using var fixture = new Fixture(true);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D first = scene.Insert(scene.Root, 0, Content());
        DrawingNodeId2D second = scene.Insert(scene.Root, 1, Content());
        DrawingNodeId2D selected = first;
        Predicate<DrawingSceneEntry2D> predicate = entry => entry.Node == selected;
        fixture.Append(scene, predicate);
        Assert.All(fixture.Entries, entry => Assert.Equal(first, entry.Node));
        long builds = fixture.RoutingBuilds;
        selected = second;
        fixture.Append(scene, predicate);
        Assert.Equal(builds, fixture.RoutingBuilds);
        Assert.Equal(3, fixture.Entries.Count);
        Assert.All(fixture.Entries, entry => Assert.Equal(second, entry.Node));
        Assert.Equal(new[] { "A0", "B1", "A2" }, fixture.Draws);
    }
}

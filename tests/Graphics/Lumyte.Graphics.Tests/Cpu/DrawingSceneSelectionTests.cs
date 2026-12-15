using System.Numerics;
using Lumyte.Graphics.Drawing2D;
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
}

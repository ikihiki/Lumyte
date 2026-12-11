using System.Numerics;
using Lumyte.Documentation.Examples;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Verifies host-independent factories, isolated state and deterministic cleanup.</summary>
public sealed class DrawingHostTests
{
    private const string Document = "features/graphics/drawing2d/shapes.md#";

    /// <summary>Two factories never share pointer state and recreation restores the initial state.</summary>
    [Fact]
    public void IndependentFactoriesAndRecreation()
    {
        using DrawingExample2D first = DrawingExampleCatalog.Create(Document + "rectangle");
        using DrawingExample2D second = DrawingExampleCatalog.Create(Document + "rectangle");
        first.MovePointer(new Vector2(120, 80));
        Assert.Equal(new Vector2(120, 80), first.Snapshot.Position);
        Assert.Equal(new Vector2(20, 20), second.Snapshot.Position);
        Assert.Equal(1, first.Record().Count);
        first.Dispose();
        using DrawingExample2D replacement = DrawingExampleCatalog.Create(Document + "rectangle");
        Assert.Equal(new Vector2(20, 20), replacement.Snapshot.Position);
        Assert.Equal(0, replacement.Snapshot.Revision);
    }

    /// <summary>Activation changes only its own model, never another example.</summary>
    [Fact]
    public void CircleActivationDoesNotChangeRectangle()
    {
        using DrawingExample2D circle = DrawingExampleCatalog.Create(Document + "circle");
        using DrawingExample2D rectangle = DrawingExampleCatalog.Create(Document + "rectangle");
        circle.Click();
        Assert.Equal(SRgba<float>.Red, circle.Snapshot.Color);
        Assert.Equal(1, circle.Snapshot.Revision);
        Assert.Equal(SRgba<float>.Blue, rectangle.Snapshot.Color);
        Assert.Equal(0, rectangle.Snapshot.Revision);
    }

    /// <summary>Disposal is idempotent and disposed input/recording is rejected.</summary>
    [Fact]
    public void CleanupRunsOnceAndStopsInput()
    {
        int disposed = 0;
        using var example = new DrawingExample2D(_ => { }, () => default, dispose: () => disposed++);
        example.Dispose();
        example.Dispose();
        Assert.Equal(1, disposed);
        Assert.Throws<ObjectDisposedException>(() => example.Record());
        Assert.Throws<ObjectDisposedException>(() => example.Click());
        Assert.Throws<ObjectDisposedException>(() => example.MovePointer(Vector2.Zero));
        Assert.Throws<ObjectDisposedException>(() => example.Snapshot);
    }
}

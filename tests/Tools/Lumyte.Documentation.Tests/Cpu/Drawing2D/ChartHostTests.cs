using System.Numerics;
using Lumyte.Documentation.Examples;
using Xunit;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Checks the chart factories consumed by the existing drawing host.</summary>
public sealed class ChartHostTests
{
    private const string Document = "features/ui/charts/line-chart.md#";

    /// <summary>Every documented chart is available through the shared catalog.</summary>
    /// <param name="id">Documented example key.</param>
    [Theory]
    [InlineData("first-line")]
    [InlineData("gaps-and-order")]
    [InlineData("shared-dashboard")]
    public void CatalogRecordsAndDisposesCharts(string id)
    {
        using DrawingExample2D example = DrawingExampleCatalog.Create(Document + id);
        Assert.True(example.Record().Count > 0);
        example.Dispose();
        Assert.Throws<ObjectDisposedException>(() => example.Record());
    }

    /// <summary>Range and layout changes stay local, and restart restores the initial state.</summary>
    [Fact]
    public void DashboardFactoriesDoNotShareState()
    {
        using DrawingExample2D first = DrawingExampleCatalog.Create(Document + "shared-dashboard");
        using DrawingExample2D second = DrawingExampleCatalog.Create(Document + "shared-dashboard");
        first.MovePointer(new Vector2(320, 0));
        first.Click();
        Assert.Equal(new Vector2(30, 90), first.Snapshot.Position);
        Assert.Equal(Vector2.Zero, second.Snapshot.Position);
        Assert.True(first.Record().Count > 0);
        first.Dispose();
        using DrawingExample2D replacement = DrawingExampleCatalog.Create(Document + "shared-dashboard");
        Assert.Equal(Vector2.Zero, replacement.Snapshot.Position);
        Assert.Equal(0, replacement.Snapshot.Revision);
    }
}

using Lumyte.Documentation.Examples;
using Lumyte.Documentation.Examples.Observatory;
using Xunit;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Checks the real documentation catalog and sample resource ownership.</summary>
public sealed class ObservatoryDashboardTests
{
    /// <summary>Each catalog factory owns independent state and can be stopped repeatedly.</summary>
    [Fact]
    public void CatalogRecordsIndependentDashboardAndDisposes()
    {
        using DrawingExample2D first = DrawingExampleCatalog.Create("features/ui/charts/observatory.md#shop-observatory");
        using DrawingExample2D second = ObservatoryDashboard.Create();
        Assert.InRange(first.Record().Count, 1, 10_000);
        Assert.Equal(first.Snapshot, second.Snapshot);
        Assert.Contains("DEMO", first.Caption);
        first.Dispose();
        first.Dispose();
        Assert.Throws<ObjectDisposedException>(() => first.Record());
        Assert.True(second.Record().Count > 0);
    }
}

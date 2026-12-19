using System.Numerics;
using Lumyte.Documentation.Examples;
using Lumyte.Documentation.Examples.Observatory;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Checks the real documentation catalog and sample resource ownership.</summary>
public sealed class ObservatoryDashboardTests
{
    /// <summary>Viewport changes retain replay state while rebuilding wide and narrow layouts.</summary>
    [Fact]
    public void ResponsiveViewportPreservesStateAcrossResize()
    {
        using DrawingExample2D example = ObservatoryDashboard.Create();
        Assert.False(example.HasCustomViewport);
        example.SetViewport(new(320, 180));
        Assert.True(example.HasCustomViewport);
        example.Timeline!.Seek(720);
        foreach (Vector2 size in new Vector2[] { new(1280, 720), new(390, 850), new(900, 600) })
        {
            example.SetViewport(size);
            Assert.Equal(size, example.Viewport);
            Assert.InRange(example.Record().Count, 1, 10_000);
            Assert.Equal(720, example.Snapshot.Position.X);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => example.SetViewport(new(float.NaN, 720)));
    }

    /// <summary>Streaming emits only the reached prefix and removes future samples on rewind.</summary>
    [Fact]
    public void StreamingDataGrowsPausesAndRewinds()
    {
        var data = new ShopReplayData();
        data.Update(0);
        Assert.Single(data.Samples);
        data.Update(10.9);
        Assert.Equal(11, data.Samples.Count);
        Assert.Equal(10, data.Samples[^1].Second);
        data.Update(2);
        Assert.Equal(3, data.Samples.Count);
        data.Update(900);
        Assert.Equal(901, data.Samples.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => data.Update(double.NaN));
        using DrawingExample2D example = ObservatoryDashboard.Create(streaming: true);
        Assert.True(example.IsPlaying);
        Assert.Equal(0, example.Snapshot.Position.X);
        Assert.True(example.Record().Count > 0);
        Assert.Contains("Samples=1", example.Caption);
        for (int i = 0; i < 30; i++)
        {
            example.Advance(Vector2.Zero, 0.05f);
        }

        Assert.True(example.Record().Count > 0);
        Assert.Contains("Samples=2", example.Caption);
        example.Click();
        float paused = example.Snapshot.Position.X;
        example.Advance(Vector2.Zero, 0.05f);
        Assert.Equal(paused, example.Snapshot.Position.X);
        example.Timeline!.Seek(0);
        Assert.True(example.Record().Count > 0);
        Assert.Contains("Samples=1", example.Caption);
    }

    /// <summary>Each catalog factory owns independent state and can be stopped repeatedly.</summary>
    [Fact]
    public void CatalogRecordsIndependentDashboardAndDisposes()
    {
        using DrawingExample2D first = DrawingExampleCatalog.Create("features/ui/charts/observatory.md#shop-observatory");
        using DrawingExample2D second = ObservatoryDashboard.Create(streaming: true);
        Assert.InRange(first.Record().Count, 1, 10_000);
        Assert.Equal(first.Snapshot, second.Snapshot);
        Assert.Contains("DEMO", first.Caption);
        first.Dispose();
        first.Dispose();
        Assert.Throws<ObjectDisposedException>(() => first.Record());
        Assert.True(second.Record().Count > 0);
    }

    /// <summary>Replay, range and cursor are isolated, finite, and controlled through the host bridge.</summary>
    [Fact]
    public void TransportAndCommonRangeRemainIndependent()
    {
        using DrawingExample2D first = ObservatoryDashboard.Create();
        using DrawingExample2D second = ObservatoryDashboard.Create();
        first.Timeline!.Seek(360);
        Assert.False(first.IsPlaying);
        first.Timeline.SetSpeed(2);
        first.Click();
        for (int i = 0; i < 20; i++)
        {
            first.Advance(Vector2.Zero, 0.05f);
        }

        Assert.InRange(first.Snapshot.Position.X, 361.9f, 362.1f);
        Assert.Equal(480, second.Snapshot.Position.X);
        first.Timeline.SetOption!(true);
        Assert.Equal(180, first.Snapshot.Position.Y);
        Assert.Contains("Range=272..452", first.Caption);
        Assert.True(first.Record().Count > 0);
        first.Timeline.SetOption(false);
        Assert.Equal(900, first.Snapshot.Position.Y);
        first.Dispatch(new UiWheelInput(new(100, 65), new(0, -120)));
        Assert.True(first.Snapshot.Position.Y < 900);
        Assert.True(first.Record().Count > 0);
        first.Timeline.Seek(900);
        Assert.False(first.IsPlaying);
        Assert.Contains("Cursor=900s", first.Caption);
        first.Timeline.SetOption!(true);
        Assert.Equal(180, first.Snapshot.Position.Y);
        first.Click();
        Assert.True(first.IsPlaying);
        Assert.Equal(0, first.Snapshot.Position.X);
        Assert.True(first.Record().Count > 0);
    }

    /// <summary>Status columns batch into three fills and coalesced state intervals.</summary>
    [Fact]
    public void StatusPanelsUseBoundedBatchedGeometry()
    {
        using DrawingExample2D example = UiPreview.WithText(font => new ObservatoryPanels(new ShopScenario(), font, 0, 900, () => 480));
        Assert.InRange(example.Record().Count, 1, 200);
    }
}

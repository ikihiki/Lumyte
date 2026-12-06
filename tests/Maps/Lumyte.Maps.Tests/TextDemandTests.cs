using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Finite text selection demand shares importer token semantics and bounds whole-plan work before backend preparation.</summary>
public sealed class TextDemandTests
{
    /// <summary>Tokens, transforms and zoom fields collect exact sorted keys while retaining no mutable demand inputs.</summary>
    [Fact]
    public void SharedTokensTransformsAndSnapshots()
    {
        var features = new List<MapTileFeature> { Feature("beta"), Feature("alpha"), Feature("beta") };
        var zooms = new List<double> { 2, 0, 2 };
        MapStyleExpression selector = MapLibreStyle.CompileTextField("\"{name}-{rank}\"", "uppercase");
        var demand = MapLibreTextDemand.Collect(selector, features, zooms);
        features.Clear();
        zooms.Clear();
        Assert.Equal(new[] { "ALPHA-2", "BETA-2" }, demand.Texts);
        Assert.Equal(6, demand.Evaluations);
        Assert.True(demand.NodeEvaluations > demand.Evaluations);
        Assert.True(demand.StringCharacters > 20);
        Assert.True(demand.PeakPreparationBytes > demand.RetainedBytes + 65536);
        var split = MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("[\"case\",[\">=\",[\"zoom\"],1],\"Detail\",\"Overview\"]"), [Feature("x")], [0, 2]);
        Assert.Equal(new[] { "Detail", "Overview" }, split.Texts);
        Assert.Empty(MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("\"{absent}\""), [Feature("x")], [0]).Texts);
    }

    /// <summary>Selection failure, enumeration, cumulative nodes/strings, input type and stop are atomic without backend work.</summary>
    /// <param name="mode">Invalid work/capacity/data contract.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void DemandBoundaries(int mode)
    {
        MapStyleExpression selector = MapLibreStyle.CompileTextField(mode == 4 ? "[\"get\",\"rank\"]" : "\"{name}\"");
        using var stopped = new CancellationTokenSource();
        if (mode == 6)
        {
            stopped.Cancel();
        }

        IEnumerable<double> zooms = mode == 3 ? Enumerable.Repeat(0d, 33) : [0];
        IEnumerable<MapTileFeature> features = mode == 5 ? Enumerable.Repeat(Feature(new string('a', 1024)), 200) : [Feature("first"), Feature("second")];
        Exception? error = Record.Exception(() => MapLibreTextDemand.Collect(selector, features, zooms, maxEvaluations: mode == 0 ? 1 : 8192, maxNodeEvaluations: mode == 1 ? 2 : 1048576, maxPreparationBytes: mode is 2 or 5 ? 70000 : 8388608, cancellationToken: stopped.Token));
        Assert.True(error is InvalidOperationException or ArgumentException or OperationCanceledException);
    }

    /// <summary>Only unique finite keys reach the backend and combined retention is admitted before invoking it.</summary>
    [Fact]
    public void CatalogPreparationAndCombinedBudget()
    {
        var demand = MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("\"{name}\""), [Feature("One"), Feature("Two"), Feature("One")], [0]);
        int calls = 0;
        TextLayout2D Shape(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken stop)
        {
            calls++;
            Assert.Equal(new[] { "Test" }, fonts);
            Assert.Equal(16, size);
            Assert.Equal("center", options.Justify);
            stop.ThrowIfCancellationRequested();
            return TextLayout2D.FromDrawings(text, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, []);
        }

        Assert.Throws<InvalidOperationException>(() => demand.PrepareCatalog(["Test"], Shape, maxCombinedBytes: demand.RetainedBytes));
        Assert.Equal(0, calls);
        MapLibreTextCatalog catalog = demand.PrepareCatalog(["Test"], Shape);
        Assert.Equal(2, calls);
        Assert.Equal(demand.Texts, catalog.Layouts.Keys);
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => demand.PrepareCatalog(["Test"], Shape, cancellationToken: stopped.Token));
        Assert.Equal(2, calls);
    }

    /// <summary>String-array copies and traversals share whole-demand limits before any backend work.</summary>
    [Fact]
    public void SplitJoinDemandAccounting()
    {
        MapStyleExpression field = MapLibreStyle.CompileTextField("""["join",["split",["get","name"],";"],""]""");
        var demand = MapLibreTextDemand.Collect(field, [Feature("a;b"), Feature("a;b")], [0]);
        Assert.Equal(new[] { "ab" }, demand.Texts);
        Assert.True(demand.StringCharacters >= 16);
        Assert.True(demand.NodeEvaluations > 10);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.Collect(field, [Feature(new string(';', 100))], [0], maxNodeEvaluations: 100));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.Collect(field, Enumerable.Repeat(Feature(new string('a', 1024)), 200), [0], maxPreparationBytes: 70000));
    }

    /// <summary>Feature-object copying counts all property characters and attribute scans in cumulative preparation work.</summary>
    [Fact]
    public void FeaturePropertiesDemandAccounting()
    {
        MapStyleExpression field = MapLibreStyle.CompileTextField("""["get","name",["properties"]]""");
        var demand = MapLibreTextDemand.Collect(field, [Feature("Road"), Feature("Road")], [0]);
        Assert.Equal(new[] { "Road" }, demand.Texts);
        Assert.True(demand.StringCharacters >= 24);
        Assert.True(demand.NodeEvaluations >= 8);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.Collect(field, [Feature("Road")], [0], maxNodeEvaluations: 3));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.Collect(field, Enumerable.Repeat(Feature(new string('a', 1024)), 200), [0], maxPreparationBytes: 70000));
    }

    /// <summary>Camera/feature format options participate in demand collection and share output keys with the importer.</summary>
    [Fact]
    public void NumberFormatDemandOptions()
    {
        MapStyleExpression field = MapLibreStyle.CompileTextField("""["number-format",12.5,{"locale":["step",["zoom"],"en-US",1,"de-DE"],"min-fraction-digits":["get","rank"]}]""");
        var demand = MapLibreTextDemand.Collect(field, [Feature("Road")], [0, 1]);
        Assert.Equal(new[] { "12,50", "12.50" }, demand.Texts);
        Assert.True(demand.StringCharacters > 8);
        Assert.False(field.IsFeatureConstant);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.Collect(field, [Feature("Road")], [0, 1], maxNodeEvaluations: 3));
        const string Number = """["number-format",1,{}]""";
        string repeated = "[\"concat\"," + string.Join(",", Enumerable.Repeat(Number, 17)) + "]";
        var ordinary = MapStyleExpression.Parse(repeated);
        Assert.Equal(new string('1', 17), ordinary.Evaluate(Feature("Road"), 0));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.Collect(ordinary, [Feature("Road")], [0]));
    }

    /// <summary>Locale-specific grouping and fractional option coercion select exact finite catalog keys.</summary>
    [Fact]
    public void GroupingProfilesDemand()
    {
        MapStyleExpression field = MapLibreStyle.CompileTextField("""["number-format",12345678.25,{"locale":["step",["zoom"],"hi-IN",1,"es-ES"],"min-fraction-digits":1.9}]""");
        var demand = MapLibreTextDemand.Collect(field, [Feature("Road")], [0, 1]);
        Assert.Equal(new[] { "1,23,45,678.25", "12.345.678,25" }, demand.Texts);
    }

    /// <summary>Currency option expressions choose exact minor-digit catalog keys before shaping.</summary>
    [Fact]
    public void CurrencyDemandOptions()
    {
        MapStyleExpression field = MapLibreStyle.CompileTextField("""["number-format",12.5,{"currency":["step",["zoom"],"USD",1,"JPY"]}]""");
        var demand = MapLibreTextDemand.Collect(field, [Feature("Road")], [0, 1]);
        Assert.Equal(new[] { "$12.50", "¥13" }, demand.Texts);
    }

    /// <summary>Unit option expressions produce exact finite preparation keys.</summary>
    [Fact]
    public void UnitDemandOptions()
    {
        MapStyleExpression field = MapLibreStyle.CompileTextField("""["number-format",12.5,{"unit":["step",["zoom"],"meter",1,"celsius"]}]""");
        var demand = MapLibreTextDemand.Collect(field, [Feature("Road")], [0, 1]);
        Assert.Equal(new[] { "12.5 m", "12.5°C" }, demand.Texts);
        Assert.True(field.IsFeatureConstant);
    }

    /// <summary>Plural selection follows visible rounded precision in finite text demand.</summary>
    [Fact]
    public void DurationDemandPrecision()
    {
        MapStyleExpression field = MapLibreStyle.CompileTextField("""["number-format",1,{"unit":"day","min-fraction-digits":["step",["zoom"],0,1,1]}]""");
        var demand = MapLibreTextDemand.Collect(field, [Feature("Road")], [0, 1]);
        Assert.Equal(new[] { "1 day", "1.0 days" }, demand.Texts);
    }

    /// <summary>Stopped preparation never enumerates caller input or invokes a backend.</summary>
    [Fact]
    public void StoppedCatalogRejectsBeforeEnumeration()
    {
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        IEnumerable<string> Unreadable() => Enumerable.Range(0, 1).Select<int, string>(_ => throw new InvalidOperationException("Input must not be touched after stop."));

        Assert.Throws<OperationCanceledException>(() => MapLibreTextCatalog.Prepare(Unreadable(), ["Test"], (_, _, _, _, _) => throw new InvalidOperationException(), cancellationToken: stopped.Token));
    }

    /// <summary>Backend cancellation and failure stop the batch without poisoning reusable immutable demand.</summary>
    /// <param name="cancel">Whether the backend stops instead of throwing.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedShapingCanRetry(bool cancel)
    {
        var demand = MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("\"{name}\""), [Feature("One"), Feature("Two")], [0]);
        using var stopped = new CancellationTokenSource();
        int calls = 0;
        TextLayout2D Shape(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken stop)
        {
            calls++;
            if (calls == 2)
            {
                if (cancel)
                {
                    stopped.Cancel();
                }
                else
                {
                    throw new InvalidOperationException("Backend failure.");
                }
            }

            return TextLayout2D.FromDrawings(text, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, []);
        }

        Exception? error = Record.Exception(() => demand.PrepareCatalog(["Test"], Shape, cancellationToken: stopped.Token));
        Assert.Equal(2, calls);
        Assert.True(cancel ? error is OperationCanceledException : error is InvalidOperationException);
        MapLibreTextCatalog retry = demand.PrepareCatalog(["Test"], Shape);
        Assert.Equal(4, calls);
        Assert.Equal(demand.Texts, retry.Layouts.Keys);
    }

    private static MapTileFeature Feature(string name) => new(1, MapGeometryType.Point, [], [new("name", name), new("rank", 2)]);
}

using System.Text;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Atomic inline style/source binding without fake caller-side source layers or implicit fetching.</summary>
public sealed class GeoJsonLineStyleTests
{
    /// <summary>Inline data, native layers, exact source revision and schema bind coherently through the actual manager.</summary>
    /// <returns>Imported style and decoded source checks.</returns>
    [Fact]
    public async Task InlineBindingAndPipelineAsync()
    {
        string json = Style();
        GeoJsonLineStylePreparation prepared = Prepare(json);
        Assert.Equal(GeoJsonLineRegistration.SchemaId, prepared.Style.SchemaId);
        Assert.Equal(prepared.Tiles.SchemaId, prepared.Style.SchemaId);
        Assert.Equal("Provided credit", prepared.Tiles.Attribution);
        Assert.Contains("/", prepared.Style.Version, StringComparison.Ordinal);
        Assert.Equal(prepared.Registration.LayerName, prepared.Style.Layers[0].SourceLayer);
        Assert.Equal(1, prepared.Style.Layers[0].Stroke!.Width);
        Assert.True(prepared.PeakPreparationBytes > Encoding.UTF8.GetByteCount(json));
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("style-geo", new GeoJsonLineSource(prepared.Registration), [new GeoJsonLineResourceStage(prepared.Registration)], memory, new InlineRuntime());
        using ResourceReference<MapTileContent> reference = await manager.RetainAsync(prepared.Tiles.GetKey(new(0, 0, 0)));
        using ResourceLease<MapTileContent> lease = reference.Pin();
        Assert.Equal(prepared.Registration.SourceRevision, lease.Value.SourceRevision);
        Assert.Equal(prepared.Style.Layers[0].SourceLayer, lease.Value.Layers[0].Name);
        Assert.Equal(new double[] { 0, 0.5, 1 }, lease.Value.Layers[0].Features[0].Paths[0].LineMetrics!.Progress);
    }

    /// <summary>Style identity includes exact input while source identity depends only on its original inline payload.</summary>
    [Fact]
    public void IndependentStyleAndDataRevisions()
    {
        GeoJsonLineStylePreparation first = Prepare(Style());
        GeoJsonLineStylePreparation second = Prepare(Style().Replace("\"line-width\":1", "\"line-width\":2", StringComparison.Ordinal));
        Assert.NotEqual(first.Style.Version, second.Style.Version);
        Assert.Equal(first.Registration.GetKey(new(0, 0, 0)), second.Registration.GetKey(new(0, 0, 0)));
        Assert.Equal(2, second.Style.Layers[0].Stroke!.Width);
        GeoJsonLineStylePreparation fallback = Prepare(Style().Replace(",\"attribution\":\"Provided credit\"", string.Empty, StringComparison.Ordinal));
        Assert.Equal("Fallback credit", fallback.Tiles.Attribution);
    }

    /// <summary>Metric-free/vector/URL/unsupported source declarations are rejected, never fetched or reinterpreted.</summary>
    /// <param name="change">Restricted source or layer setting to inject.</param>
    [Theory]
    [InlineData("false")]
    [InlineData("missing")]
    [InlineData("url")]
    [InlineData("vector")]
    [InlineData("option")]
    [InlineData("layer")]
    [InlineData("other")]
    public void UnsupportedSourceContracts(string change)
    {
        string json = Style();
        json = change switch
        {
            "false" => json.Replace("\"lineMetrics\":true", "\"lineMetrics\":false", StringComparison.Ordinal),
            "missing" => json.Replace("\"lineMetrics\":true,", string.Empty, StringComparison.Ordinal),
            "url" => json.Replace(Data(), "\"https://invalid.example/source.geojson\"", StringComparison.Ordinal),
            "vector" => json.Replace("\"type\":\"geojson\"", "\"type\":\"vector\"", StringComparison.Ordinal),
            "option" => json.Replace("\"lineMetrics\":true", "\"lineMetrics\":true,\"generateId\":true", StringComparison.Ordinal),
            "layer" => json.Replace("\"source\":\"route\"", "\"source\":\"route\",\"source-layer\":\"wrong\"", StringComparison.Ordinal),
            _ => json.Replace("\"source\":\"route\"", "\"source\":\"other\"", StringComparison.Ordinal),
        };
        Assert.Throws<NotSupportedException>(() => Prepare(json));
    }

    /// <summary>Duplicate members, invalid source geometry, unsupported visible paint and capacities cannot return a partial bundle.</summary>
    [Fact]
    public void AtomicValidationAndCapacity()
    {
        string json = Style();
        Assert.Throws<InvalidDataException>(() => Prepare(json.Replace("\"lineMetrics\":true", "\"lineMetrics\":true,\"lineMetrics\":true", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => Prepare(json.Replace("\"LineString\"", "\"Point\"", StringComparison.Ordinal)));
        Assert.Throws<NotSupportedException>(() => Prepare(json.Replace("\"line-width\":1", "\"line-gradient\":[\"literal\",\"red\"],\"line-dasharray\":[1,1]", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => GeoJsonLineStylePreparation.Create(json, "route", "style", "v1", new("small", maxDecodedBytes: 4096), "Fallback credit"));
        GeoJsonLineStylePreparation prepared = Prepare(json);
        Assert.Throws<InvalidDataException>(() => GeoJsonLineStylePreparation.Create(json, "route", "style", "v1", new("peak", maxReservationBytesPerTile: prepared.PeakPreparationBytes - 1), "Fallback credit"));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => GeoJsonLineStylePreparation.Create(json, "route", "style", "v1", new("cancel"), "Fallback credit", cancelled.Token));
    }

    /// <summary>Validated inline lineMetrics sources opt into cached gradients with explicit sampler reservation.</summary>
    [Fact]
    public void PreparedGradientBindingAndCapacity()
    {
        string json = Style().Replace("\"line-width\":1", "\"line-gradient\":[\"literal\",\"red\"]", StringComparison.Ordinal);
        GeoJsonLineStylePreparation prepared = Prepare(json);
        Assert.NotNull(prepared.Style.Layers[0].LineGradient);
        Assert.Equal(1, prepared.Style.Layers[0].LineGradient!.Stops[0].Color.R);
        Assert.True(prepared.PeakPreparationBytes >= 4194304);
        Assert.Throws<InvalidDataException>(() => GeoJsonLineStylePreparation.Create(json, "route", "style", "v1", new("sampler", maxDecodedBytes: 1048576), "Fallback credit"));
    }

    private static GeoJsonLineStylePreparation Prepare(string json) => GeoJsonLineStylePreparation.Create(json, "route", "style", "v1", new("style"), "Fallback credit");

    private static string Data() => """{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}""";

    private static string Style() => "{\"version\":8,\"sources\":{\"route\":{\"type\":\"geojson\",\"lineMetrics\":true,\"attribution\":\"Provided credit\",\"data\":" + Data() + "}},\"layers\":[{\"id\":\"road\",\"type\":\"line\",\"source\":\"route\",\"paint\":{\"line-width\":1,\"line-color\":\"blue\"}}]}";

    private sealed class InlineRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }
}

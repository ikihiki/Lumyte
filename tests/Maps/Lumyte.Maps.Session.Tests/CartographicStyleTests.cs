using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Bounded cartographic paint selection, line work, symbols and text placement.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Literal/camera coverage controls apply to dynamic fill paint and suppress outlines only while disabled.</summary>
    /// <param name="expression">Select the coverage flag through a camera expression.</param>
    /// <param name="zoom">Camera state.</param>
    /// <returns>Captured path state, outline count and caller-state restoration.</returns>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task FillAntialiasRecordingAsync(bool expression, int zoom)
    {
        string flag = expression ? "[\"step\",[\"zoom\"],true,1,false]" : "false";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"fill\",\"type\":\"fill\",\"source\":\"osm\",\"source-layer\":\"parks\",\"paint\":{\"fill-antialias\":" + flag + ",\"fill-color\":[\"case\",[\"has\",\"name\"],\"green\",\"red\"],\"fill-outline-color\":\"blue\"}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "v1", "osm");
        bool enabled = expression && zoom == 0;
        Assert.Equal(enabled, style.Layers[0].ResolveFillAntialias(zoom));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        scene.Map.SetCamera(new(0, 0, zoom));
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.SetPathAntialias(false);
        scene.Map.Record(canvas);
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(1, 0));
        path.LineTo(new(0, 1));
        canvas.FillPath(path.Build(), new Lumyte.Mathematics.Colors.SRgba<float>(1, 1, 1, 1));
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!;
        FillPathCommand2D[] fills = commands.OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(enabled, fills[0].State.PathAntialias);
        Assert.False(fills[^1].State.PathAntialias);
        Assert.Equal(enabled ? 1 : 0, commands.OfType<StrokePathCommand2D>().Count());
    }

    /// <summary>Malformed camera flags fail before any writes even on an empty source layer.</summary>
    /// <param name="value">Nonboolean camera result.</param>
    /// <returns>Whole-record preflight rejection.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("1")]
    [InlineData("\"true\"")]
    public async Task InvalidFillAntialiasAsync(string value)
    {
        MapStyleLayer style = new MapStyleLayer("absent", new(0, 1, 0, 1)).WithFillAntialias(MapStyleExpression.Parse("[\"literal\"," + value + "]"));
        await using Scene scene = await Scene.CreateAsync([style]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Static defaults, immutable reset, dependency and target validation retain explicit coverage contracts.</summary>
    [Fact]
    public void FillAntialiasSnapshots()
    {
        var original = new MapStyleLayer("parks", new(1, 0, 0, 1));
        MapStyleLayer camera = original.WithFillAntialias(MapStyleExpression.Parse("false"));
        MapStyleLayer reset = camera.WithFillAntialias(true);
        Assert.True(original.FillAntialias);
        Assert.False(camera.ResolveFillAntialias(0));
        Assert.True(reset.ResolveFillAntialias(0));
        Assert.Null(reset.FillAntialiasExpression);
        Assert.Throws<NotSupportedException>(() => original.WithFillAntialias(MapStyleExpression.Parse("[\"get\",\"flag\"]")));
        Assert.Throws<NotSupportedException>(() => new MapStyleLayer("roads", new(1, 0, 0, 1), new()).WithFillAntialias(false));
        Assert.Throws<ArgumentOutOfRangeException>(() => camera.ResolveFillAntialias(double.NaN));
    }

    /// <summary>Composed sources retain borrowed raster commands, original text ids and interleaved patterns.</summary>
    /// <param name="pattern">Whether a middle background uses the shared image catalog.</param>
    /// <returns>Namespace, snapshot, command order and resource identity checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompositePreparedResourcesAsync(bool pattern)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"marker\":{\"x\":0,\"y\":0,\"width\":8,\"height\":4}}", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["marker"]);
        var rasters = new Dictionary<string, MapPreparedSprite> { ["marker"] = sprite };
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["combo"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main") }, ["Test Font"]) };
        var composition = new MapLibreSourceComposition(["a", "ab"]);
        string background = pattern ? "{\"background-pattern\":\"marker\",\"background-opacity\":0.5}" : "{\"background-color\":\"black\"}";
        string json = "{\"version\":8,\"sources\":{\"a\":{\"type\":\"vector\"},\"ab\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"first\",\"type\":\"symbol\",\"source\":\"ab\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-allow-overlap\":true}},{\"id\":\"middle\",\"type\":\"background\",\"paint\":" + background + "},{\"id\":\"combo\",\"type\":\"symbol\",\"source\":\"a\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-allow-overlap\":true,\"text-font\":[\"Test Font\"],\"text-field\":\"Main\",\"text-allow-overlap\":true}}]}";
        MapStyle style = composition.ParseStyleWithRasterIcons(json, "cartographic", "v1", rasters, texts);
        rasters.Clear();
        texts.Clear();
        Assert.Equal(3, style.Layers.Count);
        Assert.Equal(pattern, style.Layers[1].HasBackgroundPattern);
        Assert.NotEqual(style.Layers[0].SourceLayer, style.Layers[2].SourceLayer);
        MapTileContent Tile(int x) => new([new("poi", 1024, [new(1, MapGeometryType.Point, [new([new(x, 512)], false)], [])])], "v1", 4096, 4096);
        MapTileContent content = composition.ComposeTile(new Dictionary<string, MapTileContent> { ["a"] = Tile(512), ["ab"] = Tile(640) }, 65536, 131072);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawImageCommand2D[] images = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<DrawImageCommand2D>().ToArray();
        Assert.Equal(2, images.Length);
        Assert.Equal(192, Vector2.Transform(new(4, 2), images[0].State.Transform).X);
        Assert.Equal(128, Vector2.Transform(new(4, 2), images[1].State.Transform).X);
        Assert.All(images, command => Assert.Same(view, command.Image.View));
        Assert.Throws<ArgumentOutOfRangeException>(() => composition.ParseStyleWithRasterIcons(json, "schema", "v1", Enumerable.Range(0, 4097).ToDictionary(index => index.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => sprite), texts));
    }

    /// <summary>Displaced line ink remains subject to source tile edge policy.</summary>
    /// <param name="edges">Whether symbols must fit inside the original source tile.</param>
    /// <returns>Placement count before viewport clipping.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LineOffsetEdgesAsync(bool edges)
    {
        MapLabelStyle label = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, placement: MapLabelPlacement.AlongLine).WithLineOffset(new Vector2(0, 256));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", label, new(avoidSymbolEdges: edges))]);
        scene.Map.SetViewport(new(600, 600));
        Assert.Equal(edges ? 1 : 3, Record(scene.Map).Count);
    }

    /// <summary>Line offsets move along the sampled path and its normal, not screen axes.</summary>
    /// <param name="source">Horizontal, reversed or vertical geometry.</param>
    /// <param name="upright">Whether reversed paths normalize text direction.</param>
    /// <param name="expression">Whether a feature pair supplies the em offset.</param>
    /// <param name="x">Expected first glyph center X.</param>
    /// <param name="y">Expected first glyph center Y.</param>
    /// <returns>Actual native transformed glyph center checks.</returns>
    [Theory]
    [InlineData(0, true, false, 132, 144)]
    [InlineData(0, true, true, 132, 144)]
    [InlineData(1, true, true, 132, 144)]
    [InlineData(1, false, true, 124, 112)]
    [InlineData(2, true, true, 112, 132)]
    public async Task TangentLineOffsetAsync(int source, bool upright, bool expression, float x, float y)
    {
        string offset = expression ? "[\"case\",[\"has\",\"name\"],[\"literal\",[1,0.5]],[\"literal\",[0,0]]]" : "[1,0.5]";
        MapStyle style = ScaledLineStyle("line-center", "32", "0", offset, upright);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), lineCase: source);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().First();
        var center = Vector2.Transform(new(10, 5), first.State.Transform);
        Assert.InRange(Vector2.Distance(new(x, y), center), 0, 0.001f);
        Assert.Null(style.Layers[0].Label!.PointOffsetExpression);
    }

    /// <summary>Tangent displacement rejects labels that no longer fit the source path.</summary>
    /// <param name="offset">Em displacement beyond either end.</param>
    /// <returns>No clipped or extrapolated glyph commands.</returns>
    [Theory]
    [InlineData("[32,0]")]
    [InlineData("[-32,0]")]
    public async Task LineOffsetPathCapacityAsync(string offset)
    {
        MapStyle style = ScaledLineStyle("line-center", "16", "0", offset);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(1, Record(scene.Map).Count);
    }

    /// <summary>Line pair expressions validate strict types and converted bounds before any writes.</summary>
    /// <param name="offset">Malformed or out-of-range pair expression.</param>
    /// <param name="size">Display size, including hidden labels.</param>
    /// <returns>Atomic camera or feature validation failure.</returns>
    [Theory]
    [InlineData("[\"literal\",null]", "16")]
    [InlineData("[\"literal\",[1]]", "16")]
    [InlineData("[\"literal\",[1,2,3]]", "16")]
    [InlineData("[\"literal\",[\"1\",2]]", "16")]
    [InlineData("[\"literal\",[33,0]]", "16")]
    [InlineData("[\"get\",\"name\"]", "16")]
    [InlineData("[\"get\",\"name\"]", "0")]
    public async Task InvalidLineOffsetAsync(string offset, string size)
    {
        MapStyle style = ScaledLineStyle("line-center", size, "0", offset);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera line offsets validate even without matching features; clones do not accumulate mutable state.</summary>
    /// <returns>Public configuration and empty-source preflight checks.</returns>
    [Fact]
    public async Task LineOffsetSnapshotsAsync()
    {
        var original = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), placement: MapLabelPlacement.AlongLine);
        MapLabelStyle expression = original.WithLineOffset(MapStyleExpression.Parse("[\"literal\",[1,2]]"), 16);
        MapLabelStyle literal = expression.WithLineOffset(new Vector2(3, 4));
        Assert.Null(original.LineOffsetExpression);
        Assert.Equal(new Vector2(16, 32), expression.ResolveLineOffset(0));
        Assert.Equal(new Vector2(3, 4), literal.ResolveLineOffset(0));
        Assert.Null(literal.LineOffsetExpression);
        System.Reflection.MethodInfo margin = typeof(MapLabelStyle).GetMethod("VisibilityMarginAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Assert.Equal(1024d, (double)margin.Invoke(original.WithLineOffset(new Vector2(512, 512)), [0d])!);
        Assert.Equal(1024d, (double)margin.Invoke(expression, [0d])!);
        var huge = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), placement: MapLabelPlacement.AlongLine, pointScale: float.MaxValue);
        Assert.Throws<InvalidOperationException>(() => huge.WithLineOffset(new Vector2(512, 512)).ResolveLineOffset(0));
        Assert.Throws<ArgumentException>(() => original.WithLineOffset(new Vector2(513, 0)));
        Assert.Throws<ArgumentException>(() => original.WithLineOffset(MapStyleExpression.Parse("0"), 0));
        Assert.Throws<ArgumentException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>()).WithLineOffset(Vector2.Zero));
        MapLabelStyle invalid = original.WithLineOffset(MapStyleExpression.Parse("[\"step\",[\"zoom\"],[\"literal\",[0,0]],1,[\"literal\",[0,33]]]"), 16);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", invalid)]);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Native curved-line offsets scale consistently with visibility reservations.</summary>
    /// <param name="scale">Static uniform prepared-outline scale.</param>
    /// <returns>Recorded glyph center and scale checks.</returns>
    [Theory]
    [InlineData(0.5f)]
    [InlineData(2f)]
    public async Task NativeScaledLineOffsetAsync(float scale)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, offset: new(20, 10), placement: MapLabelPlacement.AlongLine, pointScale: scale);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", label)]);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().First();
        var center = Vector2.Transform(new(10, 5), first.State.Transform);
        Assert.InRange(Vector2.Distance(new(128 + (6 * scale), 128 + (10 * scale)), center), 0, 0.001f);
        Assert.Equal(scale, first.State.Transform.M11);
    }

    /// <summary>Prepared line text scales glyph geometry and spacing while halos retain logical width.</summary>
    /// <param name="placement">Repeated or centered source-line anchors.</param>
    /// <param name="size">Prepared-outline display size.</param>
    /// <param name="feature">Whether attributes select both scale and halo.</param>
    /// <returns>Actual transform, local stroke and snapshot identity checks.</returns>
    [Theory]
    [InlineData("line", 0, false)]
    [InlineData("line", 8, false)]
    [InlineData("line", 32, true)]
    [InlineData("line", 128, false)]
    [InlineData("line-center", 0, true)]
    [InlineData("line-center", 8, true)]
    [InlineData("line-center", 16, false)]
    [InlineData("line-center", 32, false)]
    [InlineData("line-center", 128, true)]
    public async Task ScaledLineTextHaloAsync(string placement, int size, bool feature)
    {
        string selected = feature ? "[\"case\",[\"has\",\"name\"]," + size + ",16]" : "[\"step\",[\"zoom\"]," + size + ",2,16]";
        string halo = feature ? "[\"case\",[\"has\",\"name\"],3,1]" : "[\"step\",[\"zoom\"],3,2,1]";
        MapStyle style = ScaledLineStyle(placement, selected, halo);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawList2D recorded = Record(scene.Map);
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(recorded)!;
        bool hidden = size is 0 or 128;
        int copies = placement == "line" ? 2 : 1;
        Assert.Equal(hidden ? 1 : 1 + (copies * 4), recorded.Count);
        foreach (StrokePathCommand2D stroke in commands.OfType<StrokePathCommand2D>())
        {
            Assert.Equal(size / 16f, stroke.State.Transform.M11);
            Assert.Equal(6, stroke.Style.Width * stroke.State.Transform.M11);
            Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 1, 0.5f), Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color);
        }

        foreach (FillPathCommand2D fill in commands.OfType<FillPathCommand2D>())
        {
            Assert.Equal(size / 16f, fill.State.Transform.M11);
            Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), Assert.IsType<SolidPaintNode2D>(fill.Paint.Root).Color);
        }
    }

    /// <summary>Literal scaling and expression scaling retain identical prepared paths and placements.</summary>
    /// <returns>Whole recorded glyph transforms at a bend and both source directions.</returns>
    [Fact]
    public async Task LiteralLineScaleAsync()
    {
        foreach (int lineCase in new[] { 0, 1, 3 })
        {
            MapStyle literal = ScaledLineStyle("line-center", "32", "3");
            MapStyle expression = ScaledLineStyle("line-center", "[\"literal\",32]", "[\"literal\",3]");
            await using Scene first = await Scene.CreateAsync(literal.Layers.ToArray(), lineCase: lineCase);
            await using Scene second = await Scene.CreateAsync(expression.Layers.ToArray(), lineCase: lineCase);
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D[] a = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(first.Map))!).OfType<FillPathCommand2D>().ToArray();
            FillPathCommand2D[] b = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(second.Map))!).OfType<FillPathCommand2D>().ToArray();
            Assert.Equal(2, a.Length);
            Assert.Equal(a.Select(command => command.State.Transform), b.Select(command => command.State.Transform));
        }
    }

    /// <summary>Feature-dependent scale and halo errors precede canvas writes, including hidden-size paint validation.</summary>
    /// <param name="size">Display-size expression.</param>
    /// <param name="halo">Outward halo radius expression.</param>
    /// <returns>Whole-record atomic rejection.</returns>
    [Theory]
    [InlineData("[\"get\",\"name\"]", "0")]
    [InlineData("[\"case\",[\"has\",\"name\"],2048,16]", "0")]
    [InlineData("[\"literal\",-1]", "0")]
    [InlineData("[\"literal\",null]", "0")]
    [InlineData("16", "[\"get\",\"name\"]")]
    [InlineData("16", "[\"case\",[\"has\",\"name\"],300,0]")]
    [InlineData("0", "[\"get\",\"name\"]")]
    public async Task InvalidScaledLineAsync(string size, string halo)
    {
        MapStyle style = ScaledLineStyle("line-center", size, halo);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Scaled line halo geometry keeps doubled recording reservations.</summary>
    /// <returns>Failure before writes under a constrained CPU budget.</returns>
    [Fact]
    public async Task ScaledLineCpuBudgetAsync()
    {
        MapStyle style = ScaledLineStyle("line", "[\"literal\",32]", "[\"literal\",3]");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxRecordingCpuBytes = 4096 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera spacing and bend controls drive actual repetition and outline rejection.</summary>
    /// <param name="bend">Whether a bent centered line replaces straight repetition.</param>
    /// <param name="zoom">Camera selection input.</param>
    /// <param name="commands">Expected bounded command count.</param>
    /// <returns>Recorded command and resolved policy checks.</returns>
    [Theory]
    [InlineData(false, 0, 9)]
    [InlineData(false, 1, 3)]
    [InlineData(true, 0, 1)]
    [InlineData(true, 1, 3)]
    public async Task CameraLineNumbersAsync(bool bend, int zoom, int commands)
    {
        string property = bend ? "text-max-angle" : "symbol-spacing";
        string expression = bend ? "[\"step\",[\"zoom\"],0,1,180]" : "[\"step\",[\"zoom\"],64,1,512]";
        MapStyle style = CameraLineStyle(property, expression, bend ? "line-center" : "line");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), lineCase: bend ? 3 : 0);
        scene.Map.SetCamera(new(0, 0, zoom));
        Assert.Equal(zoom, scene.Map.Camera.Zoom);
        Assert.Equal(commands, Record(scene.Map).Count);
    }

    /// <summary>Camera upright selection reverses actual glyph direction without changing the source.</summary>
    /// <returns>Signed recorded transform and immutable clone checks.</returns>
    [Fact]
    public async Task CameraLineDirectionAsync()
    {
        MapStyle style = CameraLineStyle("text-keep-upright", "[\"step\",[\"zoom\"],true,1,false]", "line-center");
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.True(label.ResolveKeepUpright(0));
        Assert.False(label.ResolveKeepUpright(1));
        MapLabelStyle clone = label.WithMaxAngle(MapStyleExpression.Parse("180"));
        Assert.Null(label.MaxAngleExpression);
        Assert.Equal(180, clone.ResolveMaxAngle(0));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), lineCase: 1);
        foreach (int zoom in new[] { 0, 1 })
        {
            scene.Map.SetCamera(new(0, 0, zoom));
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().First();
            Assert.Equal(zoom == 0, first.State.Transform.M11 > 0);
        }
    }

    /// <summary>Invalid camera results fail before any writes, even without matching features.</summary>
    /// <param name="name">Line policy property.</param>
    /// <param name="expression">Invalid result or range.</param>
    /// <returns>Atomic empty-content rejection.</returns>
    [Theory]
    [InlineData("symbol-spacing", "[\"literal\",0]")]
    [InlineData("symbol-spacing", "[\"literal\",\"64\"]")]
    [InlineData("text-max-angle", "[\"literal\",181]")]
    [InlineData("text-max-angle", "[\"literal\",-1]")]
    [InlineData("text-max-angle", "[\"literal\",null]")]
    [InlineData("text-keep-upright", "[\"literal\",1]")]
    [InlineData("text-keep-upright", "[\"literal\",\"true\"]")]
    public async Task CameraLineInvalidAsync(string name, string expression)
    {
        MapStyle style = CameraLineStyle(name, expression);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: new MapTileContent([], "v1", 64, 64));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Line policy expressions reject feature data and incompatible placement during preparation.</summary>
    /// <param name="name">Line policy property.</param>
    [Theory]
    [InlineData("symbol-spacing")]
    [InlineData("text-max-angle")]
    [InlineData("text-keep-upright")]
    public void CameraLineDependency(string name)
    {
        Assert.Throws<NotSupportedException>(() => CameraLineStyle(name, "[\"get\",\"name\"]"));
        Assert.Throws<NotSupportedException>(() => CameraLineStyle(name, "[\"literal\",1]", "point"));
        MapLabelStyle label = CameraLineStyle("symbol-spacing", "64").Layers[0].Label!;
        Assert.Throws<NotSupportedException>(() => label.WithRepeatDistance(MapStyleExpression.Parse("[\"get\",\"name\"]")));
        Assert.Throws<NotSupportedException>(() => label.WithMaxAngle(MapStyleExpression.Parse("[\"get\",\"name\"]")));
        Assert.Throws<NotSupportedException>(() => label.WithKeepUpright(MapStyleExpression.Parse("[\"get\",\"name\"]")));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.ResolveRepeatDistance(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.ResolveMaxAngle(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.ResolveKeepUpright(double.NaN));
    }

    /// <summary>Resolved spacing participates in whole-record candidate reservation.</summary>
    /// <returns>Zoom-selected over-budget rejection before drawing.</returns>
    [Fact]
    public async Task CameraLineBudgetAsync()
    {
        MapStyle style = CameraLineStyle("symbol-spacing", "[\"step\",[\"zoom\"],512,1,1]");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxLabels = 2, MaxLabelCandidates = 2 });
        Assert.Equal(3, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Fixed-anchor auto justification resolves concrete prepared alignment and signed tracking stays part of the contract.</summary>
    /// <param name="anchor">Fixed anchor.</param>
    /// <param name="justify">Matching concrete paragraph alignment.</param>
    [Theory]
    [InlineData("left", "left")]
    [InlineData("top-left", "left")]
    [InlineData("right", "right")]
    [InlineData("bottom-right", "right")]
    [InlineData("center", "center")]
    [InlineData("top", "center")]
    public void FixedAutoJustification(string anchor, string justify)
    {
        string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"x","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-justify":"auto","text-letter-spacing":-0.1,"text-anchor":"ANCHOR"}}]}""".Replace("ANCHOR", anchor, StringComparison.Ordinal);
        using var document = System.Text.Json.JsonDocument.Parse(json);
        MapLibreTextLayoutOptions preparedOptions = MapLibreStyle.ReadTextLayoutOptions(document.RootElement.GetProperty("layers")[0].GetRawText());
        Assert.Equal(justify, preparedOptions.Justify);
        Assert.Equal(-0.1f, preparedOptions.LetterSpacing);
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"], layoutOptions: preparedOptions) };
        Assert.NotNull(Assert.Single(MapLibreStyle.Parse(json, "schema", "v1", "osm", null, catalogs).Layers).Label);
        string variable = json.Replace("\"text-anchor\":", "\"text-variable-anchor\":[\"left\",\"right\"],\"text-anchor\":", StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(variable, "schema", "v1", "osm", null, catalogs));
        string mismatched = json.Replace("-0.1", "0", StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(mismatched, "schema", "v1", "osm", null, catalogs));
    }

    /// <summary>Line paragraph alignment follows tangent versus viewport orientation in preparation and import.</summary>
    /// <param name="placement">Repeated or center line placement.</param>
    /// <param name="alignment">Rotation plane.</param>
    /// <param name="justify">Requested paragraph preference.</param>
    /// <param name="expected">Concrete preparation alignment.</param>
    [Theory]
    [InlineData("line", "auto", "auto", "center")]
    [InlineData("line", "map", "left", "center")]
    [InlineData("line", "map", "right", "center")]
    [InlineData("line", "viewport", "auto", "center")]
    [InlineData("line", "viewport", "right", "right")]
    [InlineData("line-center", "auto", "auto", "center")]
    [InlineData("line-center", "map", "left", "center")]
    [InlineData("line-center", "map", "right", "center")]
    [InlineData("line-center", "viewport", "auto", "center")]
    [InlineData("line-center", "viewport", "right", "right")]
    public void LineParagraphJustification(string placement, string alignment, string justify, string expected)
    {
        string layer = """{"id":"x","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","symbol-placement":"PLACEMENT","text-rotation-alignment":"ALIGNMENT","text-justify":"JUSTIFY","text-anchor":"center"}}"""
            .Replace("PLACEMENT", placement, StringComparison.Ordinal)
            .Replace("ALIGNMENT", alignment, StringComparison.Ordinal)
            .Replace("JUSTIFY", justify, StringComparison.Ordinal);
        MapLibreTextLayoutOptions options = MapLibreStyle.ReadTextLayoutOptions(layer);
        Assert.Equal(expected, options.Justify);
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"], layoutOptions: options) };
        string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[""" + layer + "]}";
        Assert.NotNull(Assert.Single(MapLibreStyle.Parse(json, "schema", "v1", "osm", null, catalogs).Layers).Label);
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.ReadTextLayoutOptions(layer.Replace(justify == "auto" ? "\"text-justify\":\"auto\"" : "\"text-justify\":\"" + justify + "\"", "\"text-justify\":\"invalid\"", StringComparison.Ordinal)));
    }

    /// <summary>All accepted pitch planes and scale policies retain strict metadata for the flat camera.</summary>
    /// <param name="property">MapLibre policy name.</param>
    /// <param name="mode">Supported zero-pitch mode.</param>
    /// <param name="policy">Own typed policy.</param>
    [Theory]
    [InlineData("circle-pitch-alignment", "map", MapFlatPitchProperty.CircleAlignment)]
    [InlineData("circle-pitch-alignment", "viewport", MapFlatPitchProperty.CircleAlignment)]
    [InlineData("circle-pitch-scale", "map", MapFlatPitchProperty.CircleScale)]
    [InlineData("circle-pitch-scale", "viewport", MapFlatPitchProperty.CircleScale)]
    [InlineData("icon-pitch-alignment", "map", MapFlatPitchProperty.IconAlignment)]
    [InlineData("icon-pitch-alignment", "viewport", MapFlatPitchProperty.IconAlignment)]
    [InlineData("icon-pitch-alignment", "auto", MapFlatPitchProperty.IconAlignment)]
    [InlineData("text-pitch-alignment", "map", MapFlatPitchProperty.TextAlignment)]
    [InlineData("text-pitch-alignment", "viewport", MapFlatPitchProperty.TextAlignment)]
    [InlineData("text-pitch-alignment", "auto", MapFlatPitchProperty.TextAlignment)]
    public void FlatPitchPolicies(string property, string mode, MapFlatPitchProperty policy)
    {
        bool circle = property.StartsWith("circle", StringComparison.Ordinal);
        string setting = "\"" + property + "\":\"" + mode + "\"";
        string json = circle
            ? "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"c\",\"type\":\"circle\",\"source\":\"osm\",\"source-layer\":\"poi\",\"paint\":{" + setting + "}}]}"
            : "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"fit\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\"," + setting + "}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle style = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        MapStyleLayer literal = Assert.Single(style.Layers);
        Assert.Equal(mode, literal.ResolveFlatPitchPolicy(policy, 0));
        MapStyleLayer camera = literal.WithFlatPitchPolicy(policy, MapStyleExpression.Parse("""["step",["zoom"],"map",1,"viewport"]"""));
        Assert.Equal("map", camera.ResolveFlatPitchPolicy(policy, 0));
        Assert.Equal("viewport", camera.ResolveFlatPitchPolicy(policy, 1));
        Assert.Equal(mode, literal.ResolveFlatPitchPolicy(policy, 1));
        Assert.Throws<ArgumentException>(() => literal.WithFlatPitchPolicy(policy, MapStyleExpression.Parse("""["get","mode"]""")));
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(json.Replace(setting, "\"" + property + "\":\"bad\"", StringComparison.Ordinal), "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts));
    }

    /// <summary>Invalid camera policy results fail before any background or geometry command is written.</summary>
    /// <param name="value">Invalid policy expression result.</param>
    /// <returns>Atomic preflight failure.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("1")]
    [InlineData("\"auto\"")]
    [InlineData("\"bad\"")]
    public async Task FlatPitchPreflightAsync(string value)
    {
        var circle = new MapStyleLayer("poi", new(1, 0, 0, 1), pointRadius: 5);
        MapStyleLayer dynamic = circle.WithFlatPitchPolicy(MapFlatPitchProperty.CircleScale, MapStyleExpression.Parse("[\"literal\"," + value + "]"));
        await using Scene scene = await Scene.CreateAsync([dynamic]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Literal width/height/both fitting uses prepared advance bounds and asymmetric logical padding.</summary>
    /// <param name="mode">MapLibre fit mode.</param>
    /// <param name="sx">Expected icon horizontal scale.</param>
    /// <param name="sy">Expected icon vertical scale.</param>
    /// <param name="left">Expected horizontal screen-space origin.</param>
    /// <param name="top">Expected vertical screen-space origin.</param>
    /// <returns>Actual recorded paired transforms.</returns>
    [Theory]
    [InlineData("both", 56f / 24, 1.6f, 99, 121)]
    [InlineData("width", 56f / 24, 1, 99, 123)]
    [InlineData("height", 1, 1.6f, 116, 121)]
    [InlineData("none", 1, 1, 116, 123)]
    public async Task IconTextFitRecordingAsync(string mode, float sx, float sy, float left, float top)
    {
        string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"fit","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"marker","icon-text-fit":"MODE","icon-text-fit-padding":[2,3,4,5],"icon-allow-overlap":true,"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true},"paint":{"icon-color":"blue","text-color":"red"}}]}""".Replace("MODE", mode, StringComparison.Ordinal);
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe", 2) }, ["Test Font"]) };
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(6, fills.Length);
        Assert.Equal(sx, fills[0].State.Transform.M11, 5);
        Assert.Equal(sy, fills[0].State.Transform.M22, 5);
        Assert.Equal(left, fills[0].State.Transform.M31, 5);
        Assert.Equal(top, fills[0].State.Transform.M32, 5);
        Assert.Equal(1, fills[1].State.Transform.M11);
    }

    /// <summary>Paint translations move fitted icons and text independently after layout fitting, without scaling the translation.</summary>
    /// <param name="fit">Fitting mode.</param>
    /// <param name="camera">Use a camera expression for the icon translation.</param>
    /// <returns>Recorded transform deltas relative to identical unshifted fitting.</returns>
    [Theory]
    [InlineData("both", false)]
    [InlineData("width", false)]
    [InlineData("height", false)]
    [InlineData("both", true)]
    public async Task TranslatedIconTextFitAsync(string fit, bool camera)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"fit\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-size\":2,\"icon-text-fit\":\"" + fit + "\",\"icon-allow-overlap\":true,\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-allow-overlap\":true},\"paint\":{\"icon-color\":\"blue\",\"text-color\":\"red\"}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe", 2) }, ["Test Font"]) };
        var icons = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        string translate = camera ? """["step",["zoom"],["literal",[20,-10]],1,["literal",[40,10]]]""" : "[20,-10]";
        string shifted = json.Replace("\"text-color\":\"red\"", "\"text-color\":\"red\",\"icon-translate\":" + translate + ",\"text-translate\":[-30,8]", StringComparison.Ordinal);
        string localOffset = camera ? """["case",["has","name"],["literal",[3,-2]],["literal",[3,-2]]]""" : "[3,-2]";
        shifted = shifted.Replace("\"icon-size\":2", "\"icon-size\":2,\"icon-anchor\":\"bottom-right\",\"icon-offset\":" + localOffset, StringComparison.Ordinal);
        MapStyle baseline = MapLibreStyle.Parse(json, "schema", "v1", "osm", icons, texts);
        MapStyle translated = MapLibreStyle.Parse(shifted, "schema", "v1", "osm", icons, texts);
        await using Scene first = await Scene.CreateAsync(baseline.Layers.ToArray());
        await using Scene second = await Scene.CreateAsync(translated.Layers.ToArray());
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] before = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(first.Map))!).OfType<FillPathCommand2D>().ToArray();
        FillPathCommand2D[] after = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(second.Map))!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(6, after.Length);
        for (int index = 0; index < after.Length; index++)
        {
            Assert.Equal(before[index].State.Transform.M11, after[index].State.Transform.M11);
            Assert.Equal(before[index].State.Transform.M22, after[index].State.Transform.M22);
            Assert.Equal(before[index].State.Transform.M31 + (index % 3 == 0 ? 26 : -30), after[index].State.Transform.M31, 5);
            Assert.Equal(before[index].State.Transform.M32 + (index % 3 == 0 ? -14 : 8), after[index].State.Transform.M32, 5);
        }
    }

    /// <summary>Fit preparation refuses unsupported transforms and validates literal modes/padding before recording.</summary>
    /// <param name="setting">Malformed or unsupported fit setting.</param>
    [Theory]
    [InlineData("\"icon-text-fit\":\"unknown\"")]
    [InlineData("\"icon-text-fit\":[\"get\",\"fit\"]")]
    [InlineData("\"icon-text-fit\":\"both\",\"icon-text-fit-padding\":[\"get\",\"padding\"]")]
    [InlineData("\"icon-text-fit\":\"both\",\"icon-text-fit-padding\":[1,2]")]
    [InlineData("\"icon-text-fit\":\"both\",\"icon-text-fit-padding\":[0,-1,0,0]")]
    public void InvalidIconTextFitImport(string setting)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"fit\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\"," + setting + "}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts));
    }

    /// <summary>Oversized fitted output fails before background writes and optional missing text keeps the intrinsic icon.</summary>
    /// <returns>Fit preflight and optional-member assertions.</returns>
    [Fact]
    public async Task IconTextFitPreflightAsync()
    {
        var icon = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), pointScale: 4096);
        MapStyleLayer huge = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both);
        await using Scene failed = await Scene.CreateAsync([huge]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => failed.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        var absent = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"absent\""));
        MapStyleLayer optional = MapStyleLayer.PairedSymbols("poi", icon, absent, textOptional: true).WithIconTextFit(MapIconTextFit.Both, new(4, 4, 4, 4));
        await using Scene fallback = await Scene.CreateAsync([optional]);
        Assert.True(Record(fallback.Map).Count > 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => optional.WithIconTextFit(MapIconTextFit.Both, new(0, 513, 0, 0)));
    }

    /// <summary>Fitted icon axes follow the actual text anchor and local literal/feature offsets at scaled text size.</summary>
    /// <param name="anchor">One of the nine prepared text anchors.</param>
    /// <param name="mode">Fit axes to test.</param>
    /// <returns>Recorded icon/text bound alignment checks.</returns>
    [Theory]
    [InlineData("center", "both")]
    [InlineData("top", "both")]
    [InlineData("bottom", "both")]
    [InlineData("left", "both")]
    [InlineData("right", "both")]
    [InlineData("top-left", "both")]
    [InlineData("top-right", "both")]
    [InlineData("bottom-left", "both")]
    [InlineData("bottom-right", "both")]
    [InlineData("top-left", "width")]
    [InlineData("bottom-right", "height")]
    public async Task AnchoredIconTextFitAsync(string anchor, string mode)
    {
        foreach (string offset in new[] { "\"text-offset\":[1,0.5]", "\"text-offset\":[\"case\",[\"has\",\"name\"],[\"literal\",[1,0.5]],[\"literal\",[0,0]]]", "\"text-radial-offset\":[\"case\",[\"has\",\"name\"],1,0]" })
        {
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"fit\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-text-fit\":\"" + mode + "\",\"icon-text-fit-padding\":[2,3,4,5],\"icon-allow-overlap\":true,\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-size\":32,\"text-anchor\":\"" + anchor + "\",\"text-allow-overlap\":true," + offset + "}}]}";
            var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe", 2) }, ["Test Font"]) };
            MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
            await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
            Assert.Equal(6, fills.Length);
            Matrix3x2 icon = fills[0].State.Transform;
            Matrix3x2 text = fills[1].State.Transform;
            Assert.Equal(mode is "both" or "width" ? text.M31 - 5 : text.M31 + 36, icon.M31, 4);
            Assert.Equal(mode is "both" or "height" ? text.M32 - 2 : text.M32 + 5, icon.M32, 4);
            Assert.Equal(mode is "both" or "width" ? 104f / 24 : 1, icon.M11, 4);
            Assert.Equal(mode is "both" or "height" ? 2.6f : 1, icon.M22, 4);
            Assert.Equal(2, text.M11);
        }
    }

    /// <summary>Fitted icon geometry retries with text rather than rejecting a blocked initial icon or taking an optional shortcut.</summary>
    /// <param name="offsetPairs">Use explicit candidate em offsets instead of radial offsets.</param>
    /// <param name="optional">Permit both single-member fallbacks, but prefer the complete later pair.</param>
    /// <returns>Atomic retry and no duplicate-member assertions.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task VariableFittedPairRetriesAsync(bool offsetPairs, bool optional)
    {
        string variable = offsetPairs ? "\"text-variable-anchor-offset\":[\"center\",[0,0],\"right\",[-1,0]]" : "\"text-variable-anchor\":[\"center\",\"right\"],\"text-radial-offset\":1";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"fit\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-text-fit\":\"both\",\"icon-text-fit-padding\":[2,2,2,2],\"icon-padding\":0,\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-padding\":0,\"icon-optional\":" + (optional ? "true" : "false") + ",\"text-optional\":" + (optional ? "true" : "false") + "," + variable + "},\"paint\":{\"icon-color\":\"blue\",\"text-color\":\"red\"}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        var blocker = MapStyleLayer.Symbols("poi", Layout("blocker"), scale: 0.1f);
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([blocker, .. imported.Layers], content: content);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(3, fills.Length);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[1].Paint.Root).Color.B);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[2].Paint.Root).Color.R);
        Assert.Equal(86, fills[1].State.Transform.M31, 4);
        Assert.Equal(88, fills[2].State.Transform.M31, 4);
        Assert.Equal(28f / 24, fills[1].State.Transform.M11, 4);
    }

    /// <summary>After exhausting fitted retries, only explicitly optional members may survive, with one accepted box.</summary>
    /// <param name="iconOptional">Permit text-only fallback when padded icons collide.</param>
    /// <param name="textOptional">Permit icon-only fallback when text collides.</param>
    /// <returns>Fallback draw counts and candidate-budget zero-write assertions.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task VariableFittedPairFallbackAsync(bool iconOptional, bool textOptional)
    {
        var catalog = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        var icon = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"marker\""), avoidCollisions: iconOptional, collisionPadding: 0, colorExpression: MapStyleExpression.Parse("\"blue\""));
        MapLabelStyle text = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"marker\""), collisionPadding: 0, colorExpression: MapStyleExpression.Parse("\"red\""))
            .WithVariableAnchors([new(0.5f, 0.5f), new(1, 0.5f)], [Vector2.Zero, new(-16, 0)]);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text, iconOptional: iconOptional, textOptional: textOptional).WithIconTextFit(MapIconTextFit.Both, iconOptional ? new(32, 32, 32, 32) : new(2, 2, 2, 2));
        MapStyleLayer blocker = iconOptional ? MapStyleLayer.Symbols("poi", Layout("blocker"), scale: 0.1f) : MapStyleLayer.Symbols("poi", Layout("blocker"), offset: new(-12.5f, -5), scale: 4);
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([blocker, pair], content: content);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(iconOptional || textOptional ? 2 : 1, fills.Length);
        if (iconOptional || textOptional)
        {
            SolidPaintNode2D fallback = Assert.IsType<SolidPaintNode2D>(fills[1].Paint.Root);
            Assert.Equal(iconOptional ? 1 : 0, fallback.Color.R);
            Assert.Equal(iconOptional ? 0 : 1, fallback.Color.B);
        }

        await using Scene budget = await Scene.CreateAsync([pair], new() { MaxLabels = 3, MaxLabelCandidates = 3 }, content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => budget.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Explicit single stretch bands preserve scaled border widths while sharing one source atlas.</summary>
    /// <param name="ratio">Source texels per logical pixel.</param>
    /// <param name="scale">Intrinsic icon border scale.</param>
    /// <param name="mode">Axes fitted around text.</param>
    /// <param name="width">Expected target width.</param>
    /// <param name="height">Expected target height.</param>
    /// <returns>Nine independent ownership clips and unchanged source resource assertions.</returns>
    [Theory]
    [InlineData(1, 1, MapIconTextFit.Both, 28, 14)]
    [InlineData(2, 1, MapIconTextFit.Both, 28, 14)]
    [InlineData(2, 2, MapIconTextFit.Both, 28, 14)]
    [InlineData(1, 1, MapIconTextFit.Width, 28, 8)]
    [InlineData(1, 1, MapIconTextFit.Height, 8, 14)]
    public async Task NinePatchFitRecordingAsync(int ratio, int scale, MapIconTextFit mode, float width, float height)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var image = new Image2D(view, sampler);
        string metadata = "{\"panel\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8,\"pixelRatio\":" + ratio + ",\"stretchX\":[[2,6]],\"stretchY\":[[2,6]]}}";
        var manifest = MapLibreSpriteManifest.Parse(metadata, 16, 16);
        var sprite = new MapPreparedSprite(image, manifest.Entries["panel"]);
        var icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""), pointScale: scale, avoidCollisions: false);
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), avoidCollisions: false);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(mode, new(2, 2, 2, 2));
        await using Scene scene = await Scene.CreateAsync([pair]);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawImageCommand2D[] images = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<DrawImageCommand2D>().ToArray();
        Assert.Equal(18, images.Length);
        Assert.All(images, command => Assert.Same(image, command.Image));
        Assert.All(images, command => Assert.True(command.State.Clip.Elements[^1].IsOwnership));
        Assert.Equal(scale, images[0].State.Transform.M11, 4);
        Assert.Equal(scale, images[0].State.Transform.M22, 4);
        Assert.Equal((width - (4f * scale / ratio)) / (4f / ratio), images[4].State.Transform.M11, 4);
        Assert.Equal((height - (4f * scale / ratio)) / (4f / ratio), images[4].State.Transform.M22, 4);
        Assert.Equal(128 - (width / 2), images[0].State.Transform.M31, 4);
        Assert.Equal(128 - (height / 2), images[0].State.Transform.M32, 4);
        Assert.False(texture.Disposed);
    }

    /// <summary>Sprite content coordinates enclose the desired padded text while outer pixels remain visible.</summary>
    /// <param name="stretch">Preserve declared fixed regions instead of scaling the whole image.</param>
    /// <param name="ratio">Sprite density.</param>
    /// <returns>Content mapping, source identity and demand-margin assertions.</returns>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(false, 3)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    public async Task SpriteContentFitAsync(bool stretch, int ratio)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        string bands = stretch ? ",\"stretchX\":[[2,6]],\"stretchY\":[[2,6]]" : string.Empty;
        var manifest = MapLibreSpriteManifest.Parse("{\"panel\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8,\"content\":[1,2,7,6],\"pixelRatio\":" + ratio + bands + "}}", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["panel"]);
        var icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""), avoidCollisions: false);
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), avoidCollisions: false);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both, new(2, 2, 2, 2));
        await using Scene scene = await Scene.CreateAsync([pair]);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawImageCommand2D[] images = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<DrawImageCommand2D>().ToArray();
        int patches = stretch ? 9 : 1;
        Assert.Equal(2 * patches, images.Length);
        var first = Vector2.Transform(new(1f / ratio, 2f / ratio), images[0].State.Transform);
        var last = Vector2.Transform(new(7f / ratio, 6f / ratio), images[patches - 1].State.Transform);
        Assert.Equal(114, first.X, 4);
        Assert.Equal(121, first.Y, 4);
        Assert.Equal(142, last.X, 4);
        Assert.Equal(135, last.Y, 4);
        Assert.All(images, command => Assert.Same(sprite.Image, command.Image));
        System.Reflection.PropertyInfo margin = typeof(MapSession).GetProperty("LabelVisibilityMargin", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Assert.True((double)margin.GetValue(scene.Map)! > 40);
    }

    /// <summary>Content outside all stretch bands cannot change size; expanded image capacity is checked before writes.</summary>
    /// <param name="oversized">Expand an affine content box beyond the whole-image output cap.</param>
    /// <returns>Content constraint zero-write failure.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SpriteContentFitCapacityAsync(bool oversized)
    {
        using var texture = new RasterTexture { Width = 128, Height = 128 };
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        string metadata = oversized ? "{\"panel\":{\"x\":0,\"y\":0,\"width\":128,\"height\":128,\"content\":[0,0,1,1]}}" : "{\"panel\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8,\"content\":[0,0,1,1],\"stretchX\":[[4,6]],\"stretchY\":[[4,6]]}}";
        var manifest = MapLibreSpriteManifest.Parse(metadata, 128, 128);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["panel"]);
        var icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""));
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), pointScale: oversized ? 32 : 1);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both);
        await using Scene scene = await Scene.CreateAsync([pair]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Multiple stretches share expansion in proportion to source lengths and preserve internal fixed regions.</summary>
    /// <param name="ratio">Source density.</param>
    /// <returns>Recorded patch counts, scales and shared output clipping assertions.</returns>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task MultiBandFitRecordingAsync(int ratio)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        string metadata = "{\"panel\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8,\"pixelRatio\":" + ratio + ",\"stretchX\":[[1,2],[4,6]],\"stretchY\":[[1,2],[4,6]]}}";
        var manifest = MapLibreSpriteManifest.Parse(metadata, 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["panel"]);
        var icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""), avoidCollisions: false);
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), avoidCollisions: false);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both, new(2, 2, 2, 2));
        await using Scene scene = await Scene.CreateAsync([pair]);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawImageCommand2D[] images = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<DrawImageCommand2D>().ToArray();
        Assert.Equal(50, images.Length);
        Assert.Equal(1, images[0].State.Transform.M11, 4);
        Assert.Equal(1, images[2].State.Transform.M11, 4);
        Assert.Equal((28 - (5f / ratio)) / (3f / ratio), images[1].State.Transform.M11, 4);
        Assert.Equal(images[1].State.Transform.M11, images[3].State.Transform.M11, 4);
        Assert.All(images, command => Assert.Same(sprite.Image, command.Image));
        Assert.All(images, command => Assert.Equal(Matrix3x2.Identity, command.State.Clip.Elements[^1].Transform));
    }

    /// <summary>All fitted slices share a rotation frame while retaining intrinsic border scales and shared endpoints.</summary>
    /// <param name="rotation">Clockwise degrees.</param>
    /// <param name="expression">Use a feature/camera expression instead of a literal.</param>
    /// <returns>Captured image and ownership transforms.</returns>
    [Theory]
    [InlineData(90, false)]
    [InlineData(-37, false)]
    [InlineData(213, false)]
    [InlineData(90, true)]
    [InlineData(-37, true)]
    [InlineData(213, true)]
    public async Task RotatedMultiBandFitAsync(float rotation, bool expression)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"panel":{"x":0,"y":0,"width":8,"height":8,"pixelRatio":2,"content":[1,1,7,7],"stretchX":[[1,2],[4,6]],"stretchY":[[1,2],[4,6]]}}""", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["panel"]);
        string angle = rotation.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var icon = MapLabelStyle.RasterIcons(
            new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite },
            MapStyleExpression.Parse("\"panel\""),
            avoidCollisions: false,
            pointRotation: expression ? 0 : rotation,
            screenTranslation: new(7, -3),
            pointRotationExpression: expression ? MapStyleExpression.Parse("[\"case\",[\"has\",\"name\"]," + angle + "," + angle + "]") : null);
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), avoidCollisions: false);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both, new(2, 2, 2, 2));
        await using Scene scene = await Scene.CreateAsync([pair]);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawImageCommand2D[] images = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<DrawImageCommand2D>().ToArray();
        Assert.Equal(50, images.Length);
        float radians = rotation * MathF.PI / 180;
        foreach (DrawImageCommand2D image in images)
        {
            Matrix3x2 frame = image.State.Clip.Elements[^1].Transform;
            Assert.Equal(MathF.Cos(radians), frame.M11, 4);
            Assert.Equal(MathF.Sin(radians), frame.M12, 4);
            Assert.Equal(-frame.M12, frame.M21, 4);
            Assert.Equal(frame.M11, frame.M22, 4);
            Assert.True(Matrix3x2.Invert(frame, out Matrix3x2 inverse));
            Matrix3x2 local = image.State.Transform * inverse;
            Assert.Equal(0, local.M12, 4);
            Assert.Equal(0, local.M21, 4);
            Assert.True(local.M11 > 0 && local.M22 > 0);
        }

        Assert.Equal(1, images[0].State.Transform.GetDeterminant(), 4);
        Assert.Equal(images[0].State.Clip.Elements[^1].Transform, images[24].State.Clip.Elements[^1].Transform);
    }

    /// <summary>Rotated ownership corners determine pair collision, rather than the unrotated fit rectangle.</summary>
    /// <param name="rotation">Clockwise degrees.</param>
    /// <param name="vertical">Separate anchors along Y instead of X.</param>
    /// <param name="expected">Number of accepted nine-patch icons.</param>
    /// <returns>Actual recorded slice counts under collision filtering.</returns>
    [Theory]
    [InlineData(0, false, 1)]
    [InlineData(90, false, 2)]
    [InlineData(0, true, 2)]
    [InlineData(90, true, 1)]
    public async Task RotatedFitCollisionAsync(float rotation, bool vertical, int expected)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"panel":{"x":0,"y":0,"width":8,"height":8,"stretchX":[[2,6]],"stretchY":[[2,6]]}}""", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["panel"]);
        var icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""), collisionPadding: 0, pointRotation: rotation);
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), avoidCollisions: false, ignorePlacement: true);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both, new(2, 2, 2, 2));
        var feature = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512), vertical ? new(512, 556) : new(556, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([pair], content: content);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!;
        Assert.Equal(expected * 9, commands.OfType<DrawImageCommand2D>().Count());
    }

    /// <summary>Later invalid string-array selectors fail before any earlier valid symbol writes.</summary>
    /// <param name="oversized">Exceed element capacity rather than producing a wrong input type.</param>
    /// <returns>Whole-record atomicity assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SplitJoinSelectorPreflightAsync(bool oversized)
    {
        var selector = MapStyleExpression.Parse("""["join",["split",["get","name"],""],""]""");
        var icons = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["panel"] = Layout("panel") }, selector, avoidCollisions: false);
        object invalid = oversized ? new string('a', 4097) : 1;
        var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(320, 512)], false)], [new("name", "panel")]);
        var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(704, 512)], false)], [new("name", invalid)]);
        var content = new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", icons)], content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Invalid later feature-object data is rejected before earlier valid symbol writes.</summary>
    /// <param name="oversized">Exceed scalar string capacity rather than accepting a nonfinite scalar.</param>
    /// <returns>Whole-record atomicity for explicit feature-object selectors.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FeaturePropertiesSelectorPreflightAsync(bool oversized)
    {
        var selector = MapStyleExpression.Parse("""["get","name",["properties"]]""");
        var icons = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["panel"] = Layout("panel") }, selector, avoidCollisions: false);
        object invalid = oversized ? new string('a', 16385) : double.NaN;
        var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(320, 512)], false)], [new("name", "panel")]);
        var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(704, 512)], false)], [new("name", "panel"), new("bad", invalid)]);
        var content = new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", icons)], content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Feature-dependent format options are preflighted even after an earlier valid symbol.</summary>
    /// <param name="wrongType">Produce a wrong locale type rather than an unsupported locale profile.</param>
    /// <returns>Zero-write failure for later invalid options.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NumberFormatSelectorPreflightAsync(bool wrongType)
    {
        var selector = MapStyleExpression.Parse("""["number-format",12,{"locale":["get","locale"]}]""");
        Assert.False(selector.IsFeatureConstant);
        var icons = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["12"] = Layout("12") }, selector, avoidCollisions: false);
        object invalid = wrongType ? 1 : "zz-ZZ";
        var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(320, 512)], false)], [new("locale", "en-US")]);
        var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(704, 512)], false)], [new("locale", invalid)]);
        var content = new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", icons)], content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Declared interval products are capped before allocating placements or writing commands.</summary>
    /// <returns>Patch-cap zero-write rejection.</returns>
    [Fact]
    public async Task MultiBandPatchCapacityAsync()
    {
        using var texture = new RasterTexture { Width = 128, Height = 128 };
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        string bands = System.Text.Json.JsonSerializer.Serialize(Enumerable.Range(0, 32).Select(index => new[] { (index * 2) + 1, (index * 2) + 2 }));
        var manifest = MapLibreSpriteManifest.Parse("{\"panel\":{\"x\":0,\"y\":0,\"width\":128,\"height\":128,\"stretchX\":" + bands + ",\"stretchY\":" + bands + "}}", 128, 128);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["panel"]);
        var icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""), pointScale: 0.01f);
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""));
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both);
        await using Scene scene = await Scene.CreateAsync([pair]);
        var canvas = new Canvas2D();
        canvas.Begin();
        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Contains("1024", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Fixed-border capacity and recording budgets reject before writes, including empty feature paths.</summary>
    /// <param name="empty">Use no source paths to exercise the base preflight reservation.</param>
    /// <returns>Zero-write capacity and CPU budget assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NinePatchFitPreflightAsync(bool empty)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"panel":{"x":0,"y":0,"width":8,"height":8,"stretchX":[[2,6]],"stretchY":[[2,6]]}}""", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["panel"]);
        var icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""));
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""));
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both);
        MapTileContent? content = empty ? new([new("poi", 1024, [new(1, MapGeometryType.Point, [], [])])], "v1", 65536, 65536) : null;
        await using Scene budget = await Scene.CreateAsync([pair], new() { MaxRecordingCpuBytes = 8192 }, content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => budget.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        var largeIcon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["panel"] = sprite }, MapStyleExpression.Parse("\"panel\""), pointScale: 4);
        MapStyleLayer tooSmall = MapStyleLayer.PairedSymbols("poi", largeIcon, text).WithIconTextFit(MapIconTextFit.Both);
        await using Scene capacity = await Scene.CreateAsync([tooSmall], content: content);
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => capacity.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera fit selection and interpolated padding match literal styles at each camera, without mutating prototypes.</summary>
    /// <param name="zoom">Continuous camera zoom.</param>
    /// <param name="mode">Expected discrete fit mode.</param>
    /// <returns>Recorded geometry and immutable style assertions.</returns>
    [Theory]
    [InlineData(0, "none")]
    [InlineData(1, "width")]
    [InlineData(1.5, "width")]
    [InlineData(2, "height")]
    [InlineData(3, "both")]
    public async Task CameraIconTextFitAsync(double zoom, string mode)
    {
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"fit","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"marker","icon-text-fit":MODE,"icon-text-fit-padding":PADDING,"icon-allow-overlap":true,"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true}}]}""";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe", 2) }, ["Test Font"]) };
        var icons = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        string dynamicJson = Json.Replace("MODE", "[\"step\",[\"zoom\"],\"none\",1,\"width\",2,\"height\",3,\"both\"]", StringComparison.Ordinal)
            .Replace("PADDING", "[\"interpolate\",[\"linear\"],[\"zoom\"],0,[\"literal\",[0,0,0,0]],4,[\"literal\",[4,8,12,16]]]", StringComparison.Ordinal);
        string literalJson = Json.Replace("MODE", "\"" + mode + "\"", StringComparison.Ordinal)
            .Replace("PADDING", System.Text.Json.JsonSerializer.Serialize(new[] { zoom, zoom * 2, zoom * 3, zoom * 4 }), StringComparison.Ordinal);
        MapStyle dynamicStyle = MapLibreStyle.Parse(dynamicJson, "schema", "v1", "osm", icons, texts);
        MapStyle literalStyle = MapLibreStyle.Parse(literalJson, "schema", "v1", "osm", icons, texts);
        await using Scene actual = await Scene.CreateAsync(dynamicStyle.Layers.ToArray());
        await using Scene expected = await Scene.CreateAsync(literalStyle.Layers.ToArray());
        actual.Map.SetCamera(new(0, 0, zoom));
        expected.Map.SetCamera(new(0, 0, zoom));
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] actualFills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(actual.Map))!).OfType<FillPathCommand2D>().ToArray();
        FillPathCommand2D[] expectedFills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(expected.Map))!).OfType<FillPathCommand2D>().ToArray();
        Assert.NotEmpty(actualFills);
        Assert.Equal(expectedFills.Select(fill => fill.State.Transform), actualFills.Select(fill => fill.State.Transform));
        Assert.Equal(MapIconTextFit.None, dynamicStyle.Layers[0].IconTextFit);
        Assert.NotNull(dynamicStyle.Layers[0].IconTextFitExpression);
        Assert.Equal(Vector4.Zero, dynamicStyle.Layers[0].IconTextFitPadding);
    }

    /// <summary>Invalid camera outputs fail before any canvas write, including padding while fitting is disabled.</summary>
    /// <param name="mode">Mode expression JSON.</param>
    /// <param name="padding">Padding expression JSON.</param>
    /// <returns>Strict preflight failure assertions.</returns>
    [Theory]
    [InlineData("[\"literal\",\"invalid\"]", "[\"literal\",[0,0,0,0]]")]
    [InlineData("[\"literal\",42]", "[\"literal\",[0,0,0,0]]")]
    [InlineData("[\"literal\",\"both\"]", "[\"literal\",[0,0,0]]")]
    [InlineData("[\"literal\",\"both\"]", "[\"literal\",[0,513,0,0]]")]
    [InlineData("[\"literal\",\"none\"]", "[\"literal\",[0,-1,0,0]]")]
    [InlineData("[\"literal\",\"both\"]", "[\"literal\",[0,\"2\",0,0]]")]
    public async Task InvalidCameraIconFitOutputAsync(string mode, string padding)
    {
        var icon = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""));
        var original = MapStyleLayer.PairedSymbols("poi", icon, text);
        MapStyleLayer dynamic = original.WithIconTextFitExpressions(MapStyleExpression.Parse(mode), MapStyleExpression.Parse(padding));
        Assert.Null(original.IconTextFitExpression);
        Assert.Null(dynamic.WithIconTextFit(MapIconTextFit.None).IconTextFitExpression);
        Assert.Throws<NotSupportedException>(() => original.WithIconTextFitExpressions(MapStyleExpression.Parse("[\"get\",\"mode\"]")));
        await using Scene failed = await Scene.CreateAsync([dynamic]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => failed.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Round limits reach native stroke styles through literal, camera, feature and legacy function paths.</summary>
    /// <param name="value">Style property JSON.</param>
    /// <param name="expected">Expected recorded limit at zoom one.</param>
    /// <returns>Actual native stroke assertions.</returns>
    [Theory]
    [InlineData("2", 2)]
    [InlineData("[\"interpolate\",[\"linear\"],[\"zoom\"],0,1.05,2,3.05]", 2.05f)]
    [InlineData("[\"case\",[\"has\",\"class\"],2,1.05]", 2)]
    [InlineData("{\"stops\":[[0,1],[2,3]]}", 2)]
    [InlineData("{\"type\":\"identity\",\"property\":\"layer\"}", 1)]
    public async Task LineRoundLimitRecordingAsync(string value, float expected)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"line\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"line-join\":\"round\",\"line-round-limit\":" + value + "}}]}";
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        scene.Map.SetCamera(new(0, 0, 1));
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        StrokePathCommand2D[] strokes = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<StrokePathCommand2D>().ToArray();
        Assert.NotEmpty(strokes);
        Assert.All(strokes, command => Assert.Equal(expected, command.Style.RoundLimit, 5));
        MapStyle defaults = MapLibreStyle.Parse(json.Replace(",\"line-round-limit\":" + value, string.Empty, StringComparison.Ordinal), "schema", "v1", "osm");
        Assert.Equal(1.05f, defaults.Layers[0].Stroke!.RoundLimit);
    }

    /// <summary>Wrong round-limit results are rejected before even a background command is recorded.</summary>
    /// <param name="value">Invalid expression result.</param>
    /// <returns>Zero-write preflight assertions.</returns>
    [Theory]
    [InlineData("[\"literal\",\"2\"]")]
    [InlineData("[\"literal\",-1]")]
    [InlineData("[\"literal\",null]")]
    public async Task LineRoundLimitPreflightAsync(string value)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"line\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"line-join\":\"round\",\"line-round-limit\":" + value + "}}]}";
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Both icon and text overlap obey the directed policy matrix and override legacy allow-overlap.</summary>
    /// <param name="prior">Previously accepted mode.</param>
    /// <param name="incoming">Incoming symbol mode.</param>
    /// <param name="visible">Whether the incoming symbol paints.</param>
    /// <returns>Recorded collision-policy truth table.</returns>
    [Theory]
    [InlineData("never", "never", false)]
    [InlineData("never", "always", true)]
    [InlineData("never", "cooperative", false)]
    [InlineData("always", "never", false)]
    [InlineData("always", "always", true)]
    [InlineData("always", "cooperative", true)]
    [InlineData("cooperative", "never", false)]
    [InlineData("cooperative", "always", true)]
    [InlineData("cooperative", "cooperative", true)]
    public async Task SymbolOverlapMatrixAsync(string prior, string incoming, bool visible)
    {
        foreach (bool text in new[] { false, true })
        {
            string prefix = text ? "text" : "icon";
            string field = text ? "\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\"" : "\"icon-image\":\"marker\"";
            string Layer(string id, string mode, string color) => "{\"id\":\"" + id + "\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{" + field + ",\"" + prefix + "-allow-overlap\":true,\"" + prefix + "-overlap\":\"" + mode + "\"},\"paint\":{\"" + prefix + "-color\":\"" + color + "\"}}";
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + Layer("first", prior, "red") + "," + Layer("second", incoming, "blue") + "]}";
            var catalog = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]);
            MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, new Dictionary<string, MapLibreTextCatalog> { ["first"] = catalog, ["second"] = catalog });
            var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
            await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: content);
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
            Assert.Equal(visible ? 2 : 1, fills.Length);
            if (visible)
            {
                Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[1].Paint.Root).Color.B);
            }
        }
    }

    /// <summary>Camera policy changes reach fitted-pair retries while static clones remain unchanged.</summary>
    /// <param name="zoom">Camera selecting never or cooperative.</param>
    /// <param name="left">Expected fitted icon origin.</param>
    /// <returns>Atomic pair and policy clone assertions.</returns>
    [Theory]
    [InlineData(0, 86)]
    [InlineData(1, 114)]
    public async Task CooperativeFittedPairAsync(double zoom, float left)
    {
        var shapes = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        var original = MapLabelStyle.Icons(shapes, MapStyleExpression.Parse("\"marker\""), collisionPadding: 0);
        var expression = MapStyleExpression.Parse("[\"step\",[\"zoom\"],\"never\",1,\"cooperative\"]");
        MapLabelStyle icon = original.WithOverlap(expression);
        MapLabelStyle text = original.WithVariableAnchors([new(0.5f, 0.5f), new(1, 0.5f)], [Vector2.Zero, new(-16, 0)]).WithOverlap(expression);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(MapIconTextFit.Both, new(2, 2, 2, 2));
        var blocker = MapStyleLayer.Symbols("poi", Layout("blocker"), scale: 0.1f);
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([blocker, pair], content: content);
        scene.Map.SetCamera(new(0, 0, zoom));
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(3, fills.Length);
        Assert.Equal(left, fills[1].State.Transform.M31, 4);
        Assert.Null(original.OverlapExpression);
        Assert.Equal(MapSymbolOverlap.Never, original.Overlap);
        Assert.Null(icon.WithOverlap(MapSymbolOverlap.Always).OverlapExpression);
        Assert.Throws<NotSupportedException>(() => original.WithOverlap(MapStyleExpression.Parse("[\"get\",\"mode\"]")));
        Assert.Throws<ArgumentOutOfRangeException>(() => original.WithOverlap((MapSymbolOverlap)99));
    }

    /// <summary>Two overlapping cooperative text labels may both be placed.</summary>
    /// <returns>The recorded label count check.</returns>
    [Fact]
    public async Task CooperativeTextLabelsShareSpaceAsync()
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") });
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], [new("name", "Cafe")]);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        var layer = MapStyleLayer.Labels("poi", label.WithOverlap(MapSymbolOverlap.Cooperative));
        await using Scene scene = await Scene.CreateAsync([layer, layer], content: content);
        Assert.Equal(3, Record(scene.Map).Count);
    }

    /// <summary>Ignore-placement still wins over collision modes; Always cannot bypass record and label budgets.</summary>
    /// <returns>Ignored box and bounded recording assertions.</returns>
    [Fact]
    public async Task SymbolOverlapBudgetsAsync()
    {
        var shapes = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        var first = MapLabelStyle.Icons(shapes, MapStyleExpression.Parse("\"marker\""), ignorePlacement: true);
        MapLabelStyle second = first.WithOverlap(MapSymbolOverlap.Always);
        MapStyleLayer[] layers = [MapStyleLayer.Labels("poi", first), MapStyleLayer.Labels("poi", second)];
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene limited = await Scene.CreateAsync(layers, new() { MaxLabels = 1, MaxLabelCandidates = 4 }, content: content);
        await using Scene ignored = await Scene.CreateAsync([layers[0], MapStyleLayer.Labels("poi", first.WithOverlap(MapSymbolOverlap.Cooperative))], content: content);
        Assert.Equal(3, Record(ignored.Map).Count);
        Assert.Equal(2, Record(limited.Map).Count);
        await using Scene budget = await Scene.CreateAsync(layers, new() { MaxLabels = 1, MaxLabelCandidates = 1 }, content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => budget.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Invalid camera mode results fail before any canvas write.</summary>
    /// <returns>Preflight rejection of unknown mode and non-string output.</returns>
    [Fact]
    public async Task SymbolOverlapPreflightAsync()
    {
        foreach (string expression in new[] { "[\"literal\",\"bad\"]", "[\"literal\",1]" })
        {
            var style = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
            await using Scene failed = await Scene.CreateAsync([MapStyleLayer.Labels("poi", style.WithOverlap(MapStyleExpression.Parse(expression)))]);
            var canvas = new Canvas2D();
            canvas.Begin();
            Assert.Throws<InvalidOperationException>(() => failed.Map.Record(canvas));
            Assert.Equal(0, canvas.End().Count);
        }
    }

    /// <summary>Legacy camera booleans affect incoming visibility or the blocking state of already accepted symbols.</summary>
    /// <param name="ignore">Animate ignore-placement instead of allow-overlap.</param>
    /// <param name="zoom">Camera boolean step state.</param>
    /// <returns>Icon and text import assertions.</returns>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task CameraSymbolFlagsAsync(bool ignore, double zoom)
    {
        foreach (bool text in new[] { false, true })
        {
            string prefix = text ? "text" : "icon";
            string field = text ? "\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\"" : "\"icon-image\":\"marker\"";
            const string Flag = "[\"step\",[\"zoom\"],false,1,true]";
            string Layer(string id, string color, string? property) => "{\"id\":\"" + id + "\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{" + field + (property is null ? string.Empty : ",\"" + prefix + property + "\":" + Flag) + "},\"paint\":{\"" + prefix + "-color\":\"" + color + "\"}}";
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + Layer("first", "red", ignore ? "-ignore-placement" : null) + "," + Layer("second", "blue", ignore ? null : "-allow-overlap") + "]}";
            var catalog = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]);
            MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, new Dictionary<string, MapLibreTextCatalog> { ["first"] = catalog, ["second"] = catalog });
            var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
            await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: content);
            scene.Map.SetCamera(new(0, 0, zoom));
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
            Assert.Equal(zoom == 1 ? 2 : 1, fills.Length);
            if (zoom == 1)
            {
                Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[1].Paint.Root).Color.B);
            }
        }
    }

    /// <summary>Boolean policy snapshots are independent and explicit overlap takes precedence over an inactive legacy expression.</summary>
    /// <returns>Prototype/reset/import precedence assertions.</returns>
    [Fact]
    public async Task SymbolFlagClonesAndPrecedenceAsync()
    {
        var original = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
        var flag = MapStyleExpression.Parse("[\"step\",[\"zoom\"],false,1,true]");
        MapLabelStyle changed = original.WithAllowOverlap(flag).WithIgnorePlacement(flag);
        Assert.Equal(MapSymbolOverlap.Always, changed.ResolveOverlap(1));
        Assert.True(changed.ResolveIgnorePlacement(1));
        Assert.Null(original.AllowOverlapExpression);
        Assert.Null(original.IgnorePlacementExpression);
        Assert.False(original.IgnorePlacement);
        Assert.Null(changed.WithAllowOverlap(true).AllowOverlapExpression);
        Assert.Null(changed.WithOverlap(MapSymbolOverlap.Cooperative).AllowOverlapExpression);
        Assert.Null(changed.WithIgnorePlacement(true).IgnorePlacementExpression);
        Assert.Throws<NotSupportedException>(() => original.WithAllowOverlap(MapStyleExpression.Parse("[\"has\",\"name\"]")));
        Assert.Throws<NotSupportedException>(() => original.WithIgnorePlacement(MapStyleExpression.Parse("[\"has\",\"name\"]")));
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"x","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"marker","icon-allow-overlap":["literal",1],"icon-overlap":"always"}}]}""";
        MapStyle imported = MapLibreStyle.Parse(Json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Null(imported.Layers[0].Label!.AllowOverlapExpression);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        Assert.True(Record(scene.Map).Count > 1);
    }

    /// <summary>Flag expressions are strict booleans and reject malformed outputs before any canvas writes.</summary>
    /// <param name="ignore">Validate ignore-placement rather than allow-overlap.</param>
    /// <param name="expression">Nonboolean expression JSON.</param>
    /// <returns>Zero-write validation assertions.</returns>
    [Theory]
    [InlineData(false, "[\"literal\",1]")]
    [InlineData(false, "[\"literal\",\"true\"]")]
    [InlineData(false, "[\"literal\",null]")]
    [InlineData(true, "[\"literal\",1]")]
    [InlineData(true, "[\"literal\",\"true\"]")]
    [InlineData(true, "[\"literal\",null]")]
    public async Task SymbolFlagPreflightAsync(bool ignore, string expression)
    {
        string property = ignore ? "icon-ignore-placement" : "icon-allow-overlap";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"" + property + "\":" + expression + "}}]}";
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Fitted SDF icons retain explicit alpha-field profiles and tint instead of becoming color bitmaps.</summary>
    /// <param name="mode">Fit axes.</param>
    /// <param name="stretch">Use declared bands and content insets.</param>
    /// <returns>Native distance-field/ownership and halo restriction assertions.</returns>
    [Theory]
    [InlineData(MapIconTextFit.Both, false)]
    [InlineData(MapIconTextFit.Width, false)]
    [InlineData(MapIconTextFit.Height, false)]
    [InlineData(MapIconTextFit.Both, true)]
    public async Task SdfIconTextFitAsync(MapIconTextFit mode, bool stretch)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        string bands = stretch ? ",\"content\":[2,2,6,6],\"stretchX\":[[2,6]],\"stretchY\":[[2,6]]" : string.Empty;
        var manifest = MapLibreSpriteManifest.Parse("{\"mask\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8,\"sdf\":true" + bands + "}}", 16, 16);
        var sprite = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["mask"], new(8, 0.75f, 1));
        MapLabelStyle icon = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite }, MapStyleExpression.Parse("\"mask\""), avoidCollisions: false).WithSdfColor(MapStyleExpression.Parse("\"#00ff00\""));
        var text = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), avoidCollisions: false);
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithIconTextFit(mode, new(2, 2, 2, 2));
        await using Scene scene = await Scene.CreateAsync([pair]);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] masks = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().Where(command => command.Paint.Root is DistanceFieldPaintNode2D).ToArray();
        Assert.Equal(stretch ? 18 : 2, masks.Length);
        foreach (FillPathCommand2D command in masks)
        {
            DistanceFieldPaintNode2D field = Assert.IsType<DistanceFieldPaintNode2D>(command.Paint.Root);
            Assert.Equal(DistanceFieldMode2D.Alpha, field.Mode);
            Assert.Equal(0.75f, field.Contour);
            Assert.Equal(8, field.DistanceRange);
            Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(field.Child).Color.G);
            Assert.Equal(0, field.Feather);
        }

        Assert.False(texture.Disposed);
        MapLabelStyle halo = icon.WithSdfHalo(MapStyleExpression.Parse("0.5"), MapStyleExpression.Parse("\"red\""));
        Assert.Throws<NotSupportedException>(() => MapStyleLayer.PairedSymbols("poi", halo, text).WithIconTextFit(mode));
    }

    /// <summary>One prepared catalog may select color images or explicit fields without tinting bitmap pixels.</summary>
    /// <returns>Source routing, field child paint, unchanged source references and halo restrictions.</returns>
    [Fact]
    public async Task MixedRasterFieldCatalogAsync()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"color":{"x":0,"y":0,"width":4,"height":4},"field":{"x":4,"y":0,"width":8,"height":8,"sdf":true}}""", 16, 16);
        var bitmap = new MapPreparedSprite(new(view, sampler), manifest.Entries["color"]);
        var field = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["field"], new(8, 0.75f, 1));
        var catalog = new Dictionary<string, MapPreparedSprite> { ["color"] = bitmap, ["field"] = field };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"mixed","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":["get","kind"]},"paint":{"icon-color":"#00ff00"}}]}""";
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(Json, "schema", "v1", "osm", catalog);
        var a = new MapTileFeature(1, MapGeometryType.Point, [new([new(320, 512)], false)], [new("kind", "color")]);
        var b = new MapTileFeature(2, MapGeometryType.Point, [new([new(704, 512)], false)], [new("kind", "field")]);
        var content = new MapTileContent([new("poi", 1024, [a, b])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: content);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawingCommand2D[] commands = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).ToArray();
        DrawImageCommand2D image = Assert.Single(commands.OfType<DrawImageCommand2D>());
        Assert.Same(bitmap.Image, image.Image);
        DistanceFieldPaintNode2D mask = Assert.IsType<DistanceFieldPaintNode2D>(Assert.Single(commands.OfType<FillPathCommand2D>()).Paint.Root);
        Assert.Same(field.Image.View, mask.Pattern.View);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(mask.Child).Color.G);
        MapLabelStyle style = imported.Layers[0].Label!;
        MapLabelStyle halo = style.WithSdfHalo(MapStyleExpression.Parse("1"), MapStyleExpression.Parse("\"red\""));
        await using Scene haloScene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", halo)], content: content);
        DrawingCommand2D[] haloCommands = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(haloScene.Map))!).ToArray();
        Assert.Single(haloCommands.OfType<DrawImageCommand2D>());
        Assert.Equal(2, haloCommands.OfType<FillPathCommand2D>().Count());
        var plain = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["color"] = bitmap }, MapStyleExpression.Parse("\"color\""));
        Assert.Throws<NotSupportedException>(() => plain.WithSdfColor(MapStyleExpression.Parse("\"green\"")));
    }

    /// <summary>Color patterns may share an icon catalog containing SDFs, but cannot select an encoded field.</summary>
    /// <param name="background">Use background rather than polygon pattern.</param>
    /// <param name="fieldSelected">Select the unsupported encoded field.</param>
    /// <returns>Valid color selection or zero-write field rejection.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MixedPatternCatalogAsync(bool background, bool fieldSelected)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"color":{"x":0,"y":0,"width":4,"height":4},"field":{"x":4,"y":0,"width":8,"height":8,"sdf":true}}""", 16, 16);
        var catalog = new Dictionary<string, MapPreparedSprite>
        {
            ["color"] = new(new(view, sampler), manifest.Entries["color"]),
            ["field"] = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["field"], new(8, 0.75f)),
        };
        var selector = MapStyleExpression.Parse(fieldSelected ? "\"field\"" : "\"color\"");
        MapStyleLayer layer = background ? MapStyleLayer.BackgroundPatternPass(catalog, selector) : MapStyleLayer.FillPatternPass("parks", catalog, selector);
        await using Scene scene = await Scene.CreateAsync([layer]);
        var canvas = new Canvas2D();
        canvas.Begin();
        if (fieldSelected)
        {
            Assert.Throws<NotSupportedException>(() => scene.Map.Record(canvas));
            Assert.Equal(0, canvas.End().Count);
        }
        else
        {
            scene.Map.Record(canvas);
            Assert.True(canvas.End().Count > 1);
        }
    }

    /// <summary>Unused SDF halo/blur configuration neither duplicates bitmap commands nor inflates their collision boxes.</summary>
    /// <param name="blur">Enable the SDF fade expression.</param>
    /// <returns>Two neighboring bitmap placements remain independently visible.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedHaloBitmapCollisionAsync(bool blur)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"color":{"x":0,"y":0,"width":4,"height":4},"field":{"x":4,"y":0,"width":8,"height":8,"sdf":true}}""", 16, 16);
        var catalog = new Dictionary<string, MapPreparedSprite>
        {
            ["color"] = new(new(view, sampler), manifest.Entries["color"]),
            ["field"] = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["field"], new(8, 0.75f, 1)),
        };
        MapLabelStyle style = MapLabelStyle.RasterIcons(catalog, MapStyleExpression.Parse("\"color\""))
            .WithSdfHalo(MapStyleExpression.Parse("16"), MapStyleExpression.Parse("\"red\""));
        if (blur)
        {
            style = style.WithSdfHaloBlur(MapStyleExpression.Parse("1"));
        }

        var feature = new MapTileFeature(1, MapGeometryType.Point, [new([new(320, 512), new(336, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", style)], content: content);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawingCommand2D[] commands = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).ToArray();
        Assert.Equal(2, commands.OfType<DrawImageCommand2D>().Count());
        Assert.Empty(commands.OfType<FillPathCommand2D>());
    }

    /// <summary>Circle blur preserves color/opacity resolution and records independent center-local radial fades.</summary>
    /// <returns>Adaptive stops, transforms and immutable clone assertions.</returns>
    [Fact]
    public async Task CircleBlurRecordingAsync()
    {
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"dots","type":"circle","source":"osm","source-layer":"poi","paint":{"circle-radius":16,"circle-color":["case",["has","name"],"#00ff00","red"],"circle-opacity":0.5,"circle-blur":["case",["has","name"],1,0]}}]}""";
        MapStyle imported = MapLibreStyle.Parse(Json, "schema", "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillCircleCommand2D[] circles = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!).OfType<FillCircleCommand2D>().ToArray();
        Assert.Equal(2, circles.Length);
        Assert.Equal(Vector2.Zero, circles[0].Center);
        Assert.NotEqual(circles[0].State.Transform.M31, circles[1].State.Transform.M31);
        RadialPaintNode2D radial = Assert.IsType<RadialPaintNode2D>(circles[0].Paint.Root);
        Assert.Equal(65, radial.Stops.Count);
        Assert.Equal(0.5f, radial.Stops[0].Color.A);
        Assert.Equal(0.25f, radial.Stops[32].Color.A);
        Assert.Equal(0, radial.Stops[^1].Color.A);
        Assert.Equal(1, radial.Stops[32].Color.G);
        var original = new MapStyleLayer("poi", new(0, 1, 0, 1), pointRadius: 16);
        MapStyleLayer blurred = original.WithCircleBlur(1);
        Assert.Equal(0, original.CircleBlur);
        Assert.IsType<SolidPaintNode2D>(original.Paint.Root);
        Assert.Equal(1, blurred.CircleBlur);
        Assert.IsType<SolidPaintNode2D>(blurred.WithCircleBlur(0).Paint.Root);
        RadialPaintNode2D wide = Assert.IsType<RadialPaintNode2D>(original.WithCircleBlur(2).Paint.Root);
        Assert.Equal(-1, wide.Stops[0].Offset);
        Assert.Equal(0.5f, wide.Stops[32].Color.A);
    }

    /// <summary>Fill/stroke share one radial mask with independent alpha and an explicit, stable color boundary.</summary>
    /// <returns>Single-pass and zero-fill-radius stroke assertions.</returns>
    [Fact]
    public async Task BlurredCircleStrokeAsync()
    {
        var original = new MapStyleLayer("poi", new(0, 1, 0, 0.75f), pointRadius: 24, circleStrokeWidth: 8, circleStrokeColor: new(1, 0, 0, 0.5f));
        MapStyleLayer style = original.WithCircleBlur(1);
        RadialPaintNode2D radial = Assert.IsType<RadialPaintNode2D>(style.Paint.Root);
        Assert.Equal(32, radial.R1);
        Assert.InRange(radial.Stops.Count, 65, 67);
        ColorStop2D[] boundary = radial.Stops.Where(stop => stop.Offset == 0.75f).ToArray();
        Assert.Equal(2, boundary.Length);
        Assert.Equal(1, boundary[0].Color.G);
        Assert.Equal(0.1171875f, boundary[0].Color.A);
        Assert.Equal(1, boundary[1].Color.R);
        Assert.Equal(0.078125f, boundary[1].Color.A);
        await using Scene scene = await Scene.CreateAsync([style]);
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!;
        Assert.Equal(2, commands.OfType<FillCircleCommand2D>().Count());
        Assert.Empty(commands.OfType<FillPathCommand2D>());
        Assert.All(commands.OfType<FillCircleCommand2D>(), command => Assert.Equal(32, command.Radius));
        MapStyleLayer strokeOnly = new MapStyleLayer("poi", new(0, 1, 0, 1), pointRadius: 0, circleStrokeWidth: 8, circleStrokeColor: new(1, 0, 0, 1)).WithCircleBlur(1);
        RadialPaintNode2D disk = Assert.IsType<RadialPaintNode2D>(strokeOnly.Paint.Root);
        Assert.Equal(8, disk.R1);
        Assert.All(disk.Stops, stop => Assert.Equal(1, stop.Color.R));
        Assert.Equal(0, original.CircleBlur);
    }

    /// <summary>Invalid and unsupported outer-radius combinations fail before any background or circle writes.</summary>
    /// <param name="blur">Invalid normalized fade expression.</param>
    /// <returns>Whole-record failure atomicity.</returns>
    [Theory]
    [InlineData("-1")]
    [InlineData("65")]
    [InlineData("false")]
    [InlineData("[\"get\",\"missing\"]")]
    public async Task InvalidCircleBlurAsync(string blur)
    {
        MapStyleLayer layer = new MapStyleLayer("poi", new(0, 1, 0, 1), pointRadius: 16).WithCircleBlur(MapStyleExpression.Parse(blur));
        await using Scene scene = await Scene.CreateAsync([layer]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<NotSupportedException>(() => new MapStyleLayer("poi", new(0, 1, 0, 1), pointRadius: 16, circleStrokeWidth: 65536).WithCircleBlur(1));
        Assert.Throws<NotSupportedException>(() => new MapStyleLayer("poi", new(0, 1, 0, 1), pointRadius: 65537).WithCircleBlur(1));
    }

    /// <summary>Per-point and empty-feature gradient storage is reserved conservatively before recording.</summary>
    /// <param name="empty">Whether the selected feature has no geometry paths.</param>
    /// <returns>Low-budget atomic rejection assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CircleBlurBudgetAsync(bool empty)
    {
        MapStyleLayer layer = new MapStyleLayer("poi", new(0, 1, 0, 1), pointRadius: 16).WithCircleBlur(1);
        MapTileContent? content = empty ? new([new("poi", 1024, [new(1, MapGeometryType.Point, [], [])])], "v1", 65536, 65536) : null;
        await using Scene scene = await Scene.CreateAsync([layer], new MapSessionOptions { MaxRecordingCpuBytes = 8192 }, content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Outward SDF halo fade converts logical pixels through point scale/pixelRatio and does not soften fill.</summary>
    /// <param name="scale">Point icon scale.</param>
    /// <param name="contour">Expected expanded and shifted contour.</param>
    /// <param name="feather">Expected source transition half-width.</param>
    /// <returns>Native node and immutable-clone assertions.</returns>
    [Theory]
    [InlineData(1, 0.65625f, 0.25f)]
    [InlineData(2, 0.703125f, 0.125f)]
    public async Task SdfHaloBlurRecordingAsync(int scale, float contour, float feather)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":0,"y":0,"width":8,"height":4,"pixelRatio":2,"sdf":true}}""", 16, 16);
        var sprite = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["mask"], new(8, 0.75f, 1));
        var catalog = new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite };
        string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"icons","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"mask","icon-size":SCALE},"paint":{"icon-color":"#00ff00","icon-halo-color":"red","icon-halo-width":0.25,"icon-halo-blur":["case",["has","name"],0.25,0]}}]}""".Replace("SCALE", scale.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "schema", "v1", "osm", catalog);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] paths = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(2, paths.Length);
        DistanceFieldPaintNode2D halo = Assert.IsType<DistanceFieldPaintNode2D>(paths[0].Paint.Root);
        DistanceFieldPaintNode2D fill = Assert.IsType<DistanceFieldPaintNode2D>(paths[1].Paint.Root);
        Assert.Equal(contour, halo.Contour);
        Assert.Equal(feather, halo.Feather);
        Assert.Equal(0.75f, fill.Contour);
        Assert.Equal(0, fill.Feather);
        MapLabelStyle original = MapLabelStyle.RasterIcons(catalog, MapStyleExpression.Parse("\"mask\"")).WithSdfHalo(MapStyleExpression.Parse("0.5"), MapStyleExpression.Parse("\"red\""));
        MapLabelStyle clone = original.WithSdfHaloBlur(MapStyleExpression.Parse("0.25"));
        Assert.Equal(0, original.ResolveSdfHaloBlur(0));
        Assert.Equal(0.25f, clone.ResolveSdfHaloBlur(0));
    }

    /// <summary>Blur must be bounded numeric data and share the finite source padding with halo expansion.</summary>
    /// <param name="blur">Invalid or over-capacity logical fade expression.</param>
    /// <returns>Whole-record zero-write failure assertions.</returns>
    [Theory]
    [InlineData("-1")]
    [InlineData("513")]
    [InlineData("false")]
    [InlineData("[\"get\",\"missing\"]")]
    [InlineData("0.25")]
    public async Task InvalidSdfHaloBlurAsync(string blur)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":0,"y":0,"width":8,"height":4,"pixelRatio":2,"sdf":true}}""", 16, 16);
        var sprite = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["mask"], new(8, 0.75f, 1));
        MapLabelStyle style = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite }, MapStyleExpression.Parse("\"mask\"")).WithSdfHalo(MapStyleExpression.Parse("1"), MapStyleExpression.Parse("\"red\"")).WithSdfHaloBlur(MapStyleExpression.Parse(blur));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", style)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>SDF halo masks adjust encoded contour with pixelRatio and compensate point scale before fill.</summary>
    /// <param name="scale">Point icon scale.</param>
    /// <param name="expectedContour">Expected expanded-mask contour.</param>
    /// <returns>Halo/fill ordering and clone assertions.</returns>
    [Theory]
    [InlineData(1, 0.625f)]
    [InlineData(2, 0.6875f)]
    public async Task SdfHaloRecordingAsync(int scale, float expectedContour)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":4,"y":2,"width":8,"height":4,"pixelRatio":2,"sdf":true}}""", 16, 16);
        var sprite = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["mask"], new(8, 0.75f, 1));
        var catalog = new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite };
        string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"icons","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"mask","icon-size":SCALE},"paint":{"icon-color":"#00ff00","icon-opacity":0.5,"icon-halo-color":["case",["has","name"],"red","blue"],"icon-halo-width":["case",["has","name"],0.5,0]}}]}""".Replace("SCALE", scale.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "schema", "v1", "osm", catalog);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] paths = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(2, paths.Length);
        DistanceFieldPaintNode2D halo = Assert.IsType<DistanceFieldPaintNode2D>(paths[0].Paint.Root);
        DistanceFieldPaintNode2D fill = Assert.IsType<DistanceFieldPaintNode2D>(paths[1].Paint.Root);
        Assert.Equal(expectedContour, halo.Contour);
        Assert.Equal(0.75f, fill.Contour);
        Assert.Equal(0.5f, Assert.IsType<SolidPaintNode2D>(halo.Child).Color.A);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(halo.Child).Color.R);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fill.Child).Color.G);
        var original = MapLabelStyle.RasterIcons(catalog, MapStyleExpression.Parse("\"mask\""));
        MapLabelStyle clone = original.WithSdfHalo(MapStyleExpression.Parse("1"), MapStyleExpression.Parse("\"red\""));
        Assert.Equal(0, original.ResolveHaloWidth(0));
        Assert.Equal(1, clone.ResolveHaloWidth(0));
    }

    /// <summary>Excessive/undeclared padding, bad halo paint and tiny point scales fail before any canvas writes.</summary>
    /// <param name="width">Logical stroke width expression.</param>
    /// <param name="color">Halo color expression.</param>
    /// <param name="padding">Verified source padding.</param>
    /// <returns>Whole-record atomicity assertions.</returns>
    [Theory]
    [InlineData("1", "\"red\"", 0)]
    [InlineData("2", "\"red\"", 1)]
    [InlineData("-1", "\"red\"", 1)]
    [InlineData("1", "false", 1)]
    [InlineData("[\"get\",\"missing\"]", "\"red\"", 1)]
    public async Task InvalidSdfHaloAsync(string width, string color, float padding)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":0,"y":0,"width":8,"height":4,"pixelRatio":2,"sdf":true}}""", 16, 16);
        var sprite = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["mask"], new(8, 0.75f, padding));
        MapLabelStyle style = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite }, MapStyleExpression.Parse("\"mask\"")).WithSdfHalo(MapStyleExpression.Parse(width), MapStyleExpression.Parse(color));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", style)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapSpriteSdfEncoding(8, 0.75f, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapSpriteSdfEncoding(8, 0.75f, 6));
    }

    /// <summary>Explicit SDF descriptors import feature tint/opacity and retain field metadata outside recording.</summary>
    /// <returns>Field command and unsupported-preparation assertions.</returns>
    [Fact]
    public async Task SdfSpriteRecordingAsync()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var image = new Image2D(view, sampler);
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":4,"y":2,"width":8,"height":4,"pixelRatio":2,"sdf":true}}""", 16, 16);
        var encoding = new MapSpriteSdfEncoding(8, 0.75f);
        var sprite = MapPreparedSprite.CreateSdf(image, manifest.Entries["mask"], encoding);
        var catalog = new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"icons","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"mask"},"paint":{"icon-color":["case",["has","name"],"#00ff00","red"],"icon-opacity":0.5}}]}""";
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(Json, "schema", "v1", "osm", catalog);
        catalog.Clear();
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D command = Assert.Single(((IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!).OfType<FillPathCommand2D>());
        DistanceFieldPaintNode2D node = Assert.IsType<DistanceFieldPaintNode2D>(command.Paint.Root);
        Assert.Equal(8, node.DistanceRange);
        Assert.Equal(0.75f, node.Contour);
        Assert.Equal(DistanceFieldMode2D.Alpha, node.Mode);
        Assert.Equal(new Rect2D(4, 2, 8, 4), node.Pattern.Source);
        Assert.Equal(0.5f, node.Pattern.PatternToLocal.M11);
        Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(0, 1, 0, 0.5f), Assert.IsType<SolidPaintNode2D>(node.Child).Color);
        Assert.Throws<ArgumentException>(() => MapStyleLayer.FillPatternPass("parks", new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite }, MapStyleExpression.Parse("\"mask\"")));
        var bitmap = MapLibreSpriteManifest.Parse("""{"mask":{"x":0,"y":0,"width":1,"height":1}}""", 16, 16);
        Assert.Throws<NotSupportedException>(() => MapPreparedSprite.CreateSdf(image, bitmap.Entries["mask"], encoding));
        using var srgb = new RasterTexture { Format = TextureFormat.Rgba8Srgb };
        using IGraphicsTextureView srgbView = srgb.CreateView();
        Assert.Throws<ArgumentException>(() => MapPreparedSprite.CreateSdf(new(srgbView, sampler), manifest.Entries["mask"], encoding));
        Assert.False(srgb.Disposed);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapSpriteSdfEncoding(0, 0.75f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapSpriteSdfEncoding(257, 0.75f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapSpriteSdfEncoding(8, 1));
    }

    /// <summary>Explicit SDF adoption retains failed-adoption ownership and waits for confirmed consuming GPU completion.</summary>
    /// <returns>The pending stop, disposal and use-retirement assertions.</returns>
    [Fact]
    public async Task SdfAtlasOwnershipAsync()
    {
        var texture = new RasterTexture();
        var view = (RasterView)texture.CreateView();
        var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":0,"y":0,"width":2,"height":2,"sdf":true}}""", 16, 16);
        Assert.Throws<NotSupportedException>(() => MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest));
        Assert.False(texture.Disposed);
        await using var owner = MapSpriteAtlasOwner.AdoptSdfUploaded(texture, view, sampler, manifest, new(8, 0.75f));
        using MapSpriteAtlasUse use = owner.BeginUse();
        Assert.NotNull(use.Sprites["mask"].SdfEncoding);
        using var submission = new RasterSubmission();
        use.AttachSubmission(submission);
        Task stopped = owner.DisposeAsync().AsTask();
        Assert.False(stopped.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => use.Retire());
        Assert.False(texture.Disposed);
        submission.Complete();
        use.Retire();
        await stopped;
        Assert.Equal(1, texture.DisposeCount);
        Assert.Equal(1, view.DisposeCount);
        Assert.Equal(1, sampler.DisposeCount);
    }

    /// <summary>Invalid SDF tint or opacity results fail before any map canvas writes.</summary>
    /// <param name="color">Tint expression.</param>
    /// <param name="opacity">Opacity expression.</param>
    /// <returns>Failure atomicity assertions.</returns>
    [Theory]
    [InlineData("false", "1")]
    [InlineData("[\"get\",\"missing\"]", "1")]
    [InlineData("\"green\"", "2")]
    [InlineData("\"green\"", "\"0.5\"")]
    public async Task InvalidSdfPaintAsync(string color, string opacity)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":0,"y":0,"width":2,"height":2,"sdf":true}}""", 16, 16);
        var sprite = MapPreparedSprite.CreateSdf(new(view, sampler), manifest.Entries["mask"], new(8, 0.75f));
        MapLabelStyle style = MapLabelStyle.RasterIcons(new Dictionary<string, MapPreparedSprite> { ["mask"] = sprite }, MapStyleExpression.Parse("\"mask\""), opacityExpression: MapStyleExpression.Parse(opacity)).WithSdfColor(MapStyleExpression.Parse(color));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", style)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera cubic timing reaches the shared dynamic line paint recorder, not only isolated expression results.</summary>
    /// <returns>Actual recorded stroke widths.</returns>
    [Fact]
    public async Task CubicCameraLinePaintAsync()
    {
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"line","type":"line","source":"osm","source-layer":"roads","paint":{"line-width":["interpolate",["cubic-bezier",0,1,0,1],["zoom"],0,0,8,8]}}]}""";
        MapStyle imported = MapLibreStyle.Parse(Json, "schema", "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        scene.Map.SetCamera(new(0, 0, 1));
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        StrokePathCommand2D[] strokes = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!).OfType<StrokePathCommand2D>().ToArray();
        Assert.NotEmpty(strokes);
        Assert.All(strokes, stroke => Assert.Equal(7f, stroke.Style.Width));
    }

    /// <summary>Polygon patterns select by attributes, preserve borrowed catalog copies and translate world phase with geometry.</summary>
    /// <returns>Exact source region, opacity and omission assertions.</returns>
    [Fact]
    public async Task FillPatternsAsync()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"tile":{"x":4,"y":2,"width":8,"height":4,"pixelRatio":2}}""", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["tile"]);
        var catalog = new Dictionary<string, MapPreparedSprite> { ["Park"] = sprite };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"area","type":"fill","source":"osm","source-layer":"parks","paint":{"fill-pattern":["get","name"],"fill-opacity":["case",["has","name"],0.5,1],"fill-translate":[1,0]}}]}""";
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(Json, "schema", "v1", "osm", catalog);
        MapStyleLayer layer = Assert.Single(imported.Layers);
        catalog.Clear();
        await using Scene scene = await Scene.CreateAsync([layer]);
        DrawList2D draw = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D command = Assert.Single(((IReadOnlyList<DrawingCommand2D>)property.GetValue(draw)!).OfType<FillPathCommand2D>());
        OpacityPaintNode2D alpha = Assert.IsType<OpacityPaintNode2D>(command.Paint.Root);
        Assert.Equal(0.5f, alpha.Opacity);
        ImagePaintNode2D image = Assert.IsType<ImagePaintNode2D>(alpha.Child);
        Assert.Equal(sprite.Entry.Region, image.Pattern.Source);
        Assert.Equal(ImageTileMode2D.Repeat, image.Pattern.TileY);
        Assert.Equal(1, image.Pattern.PatternToLocal.M31);
        var absent = new MapTileFeature(5, MapGeometryType.Polygon, [], [new("name", "missing")]);
        Assert.Null(layer.ResolveFillPattern(absent, new(0, 0, 0), new(256, 256)));
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(Json, "schema", "v1", "osm"));
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.ParseWithRasterIcons(Json.Replace("\"fill-translate\":[1,0]", "\"fill-outline-color\":\"red\"", StringComparison.Ordinal), "schema", "v1", "osm", new Dictionary<string, MapPreparedSprite>()));
    }

    /// <summary>Invalid feature selector or opacity results fail before drawing a background or any polygon.</summary>
    /// <param name="selector">Image selector expression.</param>
    /// <param name="opacity">Opacity expression.</param>
    /// <returns>Failure atomicity assertions.</returns>
    [Theory]
    [InlineData("false", "1")]
    [InlineData("null", "1")]
    [InlineData("\"absent\"", "-1")]
    [InlineData("\"absent\"", "1.1")]
    [InlineData("\"absent\"", "\"0.5\"")]
    [InlineData("\"absent\"", "[\"get\",\"missing\"]")]
    public async Task InvalidFillPatternAsync(string selector, string opacity)
    {
        var layer = MapStyleLayer.FillPatternPass("parks", new Dictionary<string, MapPreparedSprite>(), MapStyleExpression.Parse(selector), opacity: MapStyleExpression.Parse(opacity));
        await using Scene scene = await Scene.CreateAsync([layer]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Background patterns copy catalogs, retain atlas regions and reject bad results before any writes.</summary>
    /// <returns>World phase, omission and preflight assertions.</returns>
    [Fact]
    public async Task BackgroundPatternsAsync()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"tile":{"x":4,"y":2,"width":8,"height":4,"pixelRatio":2}}""", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["tile"]);
        var catalog = new Dictionary<string, MapPreparedSprite> { ["tile"] = sprite };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"pattern","type":"background","paint":{"background-pattern":["step",["zoom"],"tile",1,"absent"],"background-opacity":0.5}}]}""";
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(Json, "schema", "v1", "osm", catalog);
        Assert.Single(imported.Layers);
        MapStyleLayer layer = imported.Layers[0];
        catalog.Clear();
        PaintGraph2D paint = layer.ResolveBackgroundPattern(new(0, 0, 0), new(256, 256))!;
        OpacityPaintNode2D alpha = Assert.IsType<OpacityPaintNode2D>(paint.Root);
        Assert.Equal(0.5f, alpha.Opacity);
        ImagePaintNode2D image = Assert.IsType<ImagePaintNode2D>(alpha.Child);
        Assert.Equal(sprite.Entry.Region, image.Pattern.Source);
        Assert.Equal(ImageTileMode2D.Repeat, image.Pattern.TileX);
        Assert.Equal(0.5f, image.Pattern.PatternToLocal.M11);
        Assert.Null(layer.ResolveBackgroundPattern(new(0, 0, 1), new(256, 256)));
        await using Scene scene = await Scene.CreateAsync([layer]);
        Assert.True(Record(scene.Map).Count > 1);
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(Json, "schema", "v1", "osm"));
        Assert.Throws<ArgumentException>(() => MapStyleLayer.BackgroundPatternPass(new Dictionary<string, MapPreparedSprite>(), MapStyleExpression.Parse("""["get","name"]""")));
        foreach (string selector in new[] { "false", "null", "5" })
        {
            var invalid = MapStyleLayer.BackgroundPatternPass(new Dictionary<string, MapPreparedSprite>(), MapStyleExpression.Parse(selector));
            await using Scene bad = await Scene.CreateAsync([layer, invalid]);
            var canvas = new Canvas2D();
            canvas.Begin();
            Assert.Throws<InvalidOperationException>(() => bad.Map.Record(canvas));
            Assert.Equal(0, canvas.End().Count);
        }
    }

    /// <summary>Same-layer names from different prepared sources preserve interleaved painter order.</summary>
    /// <returns>The CPU command assertions.</returns>
    [Fact]
    public async Task CompositeSourcePainterOrderAsync()
    {
        var composition = new MapLibreSourceComposition(["base", "overlay"]);
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(100, 200), new(800, 200)], false)], []);
        MapTileContent input = new([new("roads", 1024, [feature])], "v1", 4096, 4096);
        MapTileContent content = composition.ComposeTile(new Dictionary<string, MapTileContent> { ["base"] = input, ["overlay"] = input with { SourceRevision = "v2" } }, 65536, 131072);
        const string Json = """
            {"version":8,"sources":{"base":{"type":"vector"},"overlay":{"type":"vector"}},"layers":[
            {"id":"a","type":"line","source":"overlay","source-layer":"roads","paint":{"line-color":"red"}},
            {"id":"b","type":"line","source":"base","source-layer":"roads","paint":{"line-color":"blue"}},
            {"id":"c","type":"line","source":"overlay","source-layer":"roads","paint":{"line-color":"green"}}]}
            """;
        MapStyle style = composition.ParseStyle(Json, "cartographic", "v1");
        Assert.NotEqual(content.Layers[0].Name, content.Layers[1].Name);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        StrokePathCommand2D[] strokes = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<StrokePathCommand2D>().ToArray();
        Assert.Equal(3, strokes.Length);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(strokes[0].Paint.Root).Color.R);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(strokes[1].Paint.Root).Color.B);
        Assert.True(Assert.IsType<SolidPaintNode2D>(strokes[2].Paint.Root).Color.G > 0);
    }

    /// <summary>Explicit raster catalogs record borrowed image regions with existing scale, rotation, anchor and collision.</summary>
    /// <param name="overlap">Whether both adjacent points may display.</param>
    /// <returns>The image command assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RasterIconRecordingAsync(bool overlap)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var image = new Image2D(view, sampler);
        var manifest = MapLibreSpriteManifest.Parse("""{"cafe":{"x":4,"y":2,"width":8,"height":4,"pixelRatio":2}}""", 16, 16);
        var sprite = new MapPreparedSprite(image, manifest.Entries["cafe"]);
        var catalog = new Dictionary<string, MapPreparedSprite> { ["Cafe"] = sprite };
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":[\"get\",\"name\"],\"icon-size\":2,\"icon-rotate\":90,\"icon-padding\":1,\"icon-allow-overlap\":" + (overlap ? "true" : "false") + "}}]}";
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic", "v1", "osm", catalog);
        MapLabelStyle style = imported.Layers[0].Label!;
        catalog.Clear();
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", style)]);
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        DrawImageCommand2D[] commands = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<DrawImageCommand2D>().ToArray();
        Assert.Equal(overlap ? 2 : 1, commands.Length);
        Assert.Same(image, commands[0].Image);
        Assert.Equal(new Rect2D(4, 2, 8, 4), commands[0].Source);
        Assert.Equal(new Rect2D(0, 0, 4, 2), commands[0].Destination);
        Assert.InRange(commands[0].State.Transform.M12, 1.9999f, 2.0001f);
        Assert.False(texture.Disposed);
        await scene.Map.DisposeAsync();
        Assert.False(texture.Disposed);
    }

    /// <summary>Raster opacity reuses feature/camera preflight and cannot leave partial background/image commands.</summary>
    /// <param name="alpha">Invalid opacity expression.</param>
    /// <returns>The failure-atomicity assertions.</returns>
    [Theory]
    [InlineData("-1")]
    [InlineData("1.1")]
    [InlineData("""["get","absent"]""")]
    [InlineData("""["literal","bad"]""")]
    public async Task RasterOpacityPreflightAsync(string alpha)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":1,"height":1}}""", 16, 16);
        var catalog = new Dictionary<string, MapPreparedSprite> { ["icon"] = new(new(view, sampler), manifest.Entries["icon"]) };
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"icon\"},\"paint\":{\"icon-opacity\":" + alpha + "}}]}";
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic", "v1", "osm", catalog);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        string cameraJson = json.Replace(alpha, """["interpolate",["linear"],["zoom"],0,0,10,1]""", StringComparison.Ordinal);
        MapStyle camera = MapLibreStyle.ParseWithRasterIcons(cameraJson, "cartographic", "v1", "osm", catalog);
        Assert.Equal(0.5f, camera.Layers[0].Label!.ResolveColorOpacity(5));
    }

    /// <summary>Owner stop drains explicit uses and cannot release a pending submission or admit new recordings.</summary>
    /// <returns>The ownership assertions.</returns>
    [Fact]
    public async Task RasterAtlasOwnerDrainAsync()
    {
        var texture = new RasterTexture();
        IGraphicsTextureView view = texture.CreateView();
        var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":1,"height":1}}""", 16, 16);
        await using var owner = MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest, 1);
        using MapSpriteAtlasUse use = owner.BeginUse();
        Assert.Single(use.Sprites);
        Assert.Throws<InvalidOperationException>(() => owner.BeginUse());
        using var submission = new RasterSubmission();
        use.AttachSubmission(submission);
        Task stop = owner.DisposeAsync().AsTask();
        Assert.False(stop.IsCompleted);
        Assert.False(texture.Disposed);
        Assert.Throws<ObjectDisposedException>(() => owner.BeginUse());
        Assert.Throws<InvalidOperationException>(() => use.Dispose());
        submission.Complete();
        use.Retire();
        await stop;
        Assert.True(owner.IsStopped);
        Assert.True(texture.Disposed);
        Assert.Throws<ObjectDisposedException>(() => _ = use.Sprites);
    }

    /// <summary>Cleanup retries preserve already released view/sampler progress; failed adoption transfers nothing.</summary>
    /// <returns>The retry assertions.</returns>
    [Fact]
    public async Task RasterAtlasOwnerRetryAsync()
    {
        var texture = new RasterTexture { FailNextDispose = true };
        var view = (RasterView)texture.CreateView();
        var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":1,"height":1}}""", 16, 16);
        using var other = new RasterTexture();
        Assert.Throws<ArgumentException>(() => MapSpriteAtlasOwner.AdoptUploaded(other, view, sampler, manifest));
        Assert.Equal(0, view.DisposeCount);
        Assert.Equal(0, sampler.DisposeCount);
        await using var owner = MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await owner.DisposeAsync());
        Assert.False(owner.IsStopped);
        Assert.Equal(1, view.DisposeCount);
        Assert.Equal(1, sampler.DisposeCount);
        await owner.DisposeAsync();
        Assert.True(owner.IsStopped);
        Assert.Equal(1, view.DisposeCount);
        Assert.Equal(1, sampler.DisposeCount);
        Assert.Equal(2, texture.DisposeCount);
    }

    /// <summary>Alias namespaces pin one owner once and stop waits for the complete catalog submission.</summary>
    /// <returns>The grouped lifetime assertions.</returns>
    [Fact]
    public async Task RasterCatalogNamespacesAsync()
    {
        var texture = new RasterTexture();
        var view = (RasterView)texture.CreateView();
        var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":1,"height":1}}""", 16, 16);
        await using var owner = MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest, 1);
        var input = new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = owner, ["theme"] = owner };
        using var catalog = MapSpriteCatalogUse.Acquire(input);
        input.Clear();
        Assert.Equal(2, catalog.Sprites.Count);
        Assert.Same(catalog.Sprites["icon"], catalog.Sprites["theme:icon"]);
        using var submission = new RasterSubmission();
        catalog.AttachSubmission(submission);
        Task stop = owner.DisposeAsync().AsTask();
        Assert.False(stop.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => catalog.Retire());
        Assert.False(texture.Disposed);
        submission.Complete();
        catalog.Retire();
        catalog.Retire();
        await stop;
        Assert.True(texture.Disposed);
        Assert.Throws<ObjectDisposedException>(() => _ = catalog.Sprites);
    }

    /// <summary>Qualified collisions, stopped members, cancellation and metadata excess rollback every acquired member.</summary>
    /// <returns>The preparation rollback assertions.</returns>
    [Fact]
    public async Task RasterCatalogRollbackAsync()
    {
        var a = new RasterTexture();
        var b = new RasterTexture();
        var first = MapLibreSpriteManifest.Parse("""{"theme:icon":{"x":0,"y":0,"width":1,"height":1}}""", 16, 16);
        var second = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":1,"height":1}}""", 16, 16);
        await using var left = MapSpriteAtlasOwner.AdoptUploaded(a, a.CreateView(), new RasterSampler(), first, 1);
        await using var right = MapSpriteAtlasOwner.AdoptUploaded(b, b.CreateView(), new RasterSampler(), second, 1);
        var owners = new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = left, ["theme"] = right };
        Assert.Throws<ArgumentException>(() => MapSpriteCatalogUse.Acquire(owners));
        using (MapSpriteAtlasUse proof = left.BeginUse())
        {
            Assert.Single(proof.Sprites);
        }

        owners = new() { ["a"] = left, ["b"] = right };
        Assert.Throws<InvalidOperationException>(() => MapSpriteCatalogUse.Acquire(owners, maxEntries: 1));
        Assert.Throws<InvalidOperationException>(() => MapSpriteCatalogUse.Acquire(owners, maxMetadataBytes: 512));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapSpriteCatalogUse.Acquire(owners, cancellationToken: stop.Token));
        await right.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => MapSpriteCatalogUse.Acquire(owners));
        using MapSpriteAtlasUse finalProof = left.BeginUse();
        Assert.False(a.Disposed);
    }

    /// <summary>Unsupported SDF and invalid image regions fail during preparation, never midway through recording.</summary>
    [Fact]
    public void RasterPreparationValidation()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var image = new Image2D(view, sampler);
        var sdf = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":1,"height":1,"sdf":true}}""", 16, 16);
        Assert.Throws<NotSupportedException>(() => new MapPreparedSprite(image, sdf.Entries["icon"]));
        var outside = MapLibreSpriteManifest.Parse("""{"icon":{"x":16,"y":0,"width":1,"height":1}}""", 32, 16);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapPreparedSprite(image, outside.Entries["icon"]));
    }

    /// <summary>Imported filters retain numeric semantics after their JSON document is disposed.</summary>
    /// <returns>The recording assertions.</returns>
    [Fact]
    public async Task MapLibreFilterRecordingAsync()
    {
        foreach ((string filter, int count) in new[]
        {
            ("[\"all\",[\"==\",\"class\",\"primary\"],[\"in\",\"layer\",1,2]]", 2),
            ("[\"==\",\"layer\",\"1\"]", 1),
            ("[\"!has\",\"absent\"]", 2),
            ("[\"none\",[\"has\",\"class\"]]", 1),
        })
        {
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"roads\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"filter\":" + filter + "}]}";
            MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
            await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
            Assert.Equal(count, Record(scene.Map).Count);
        }
    }

    /// <summary>Logical filters compose legacy predicates and expression leaves without changing either syntax.</summary>
    /// <param name="filter">Filter definition.</param>
    /// <param name="visible">Whether the road passes.</param>
    /// <returns>The recording assertions.</returns>
    [Theory]
    [InlineData("""["all",["==","class","primary"],["==",["get","layer"],1]]""", true)]
    [InlineData("""["all",["==","class","primary"],["==",["get","layer"],2]]""", false)]
    [InlineData("""["none",["==","class","secondary"],["==",["get","layer"],2]]""", true)]
    [InlineData("""["any",["==","class","secondary"],["==",["get","layer"],1]]""", true)]
    [InlineData("""["all",["any",["==","class","secondary"],["==",["get","layer"],1]],["has","class"]]""", true)]
    [InlineData("""["==",1,1]""", true)]
    [InlineData("""["==","primary",["get","class"]]""", true)]
    [InlineData("""["in","primary",["literal",["primary","secondary"]]]""", true)]
    [InlineData("""["has",["concat","cl","ass"]]""", true)]
    [InlineData("""["all",false,["==",["/",1,0],0]]""", false)]
    [InlineData("""["any",true,["==",["/",1,0],0]]""", true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task MixedMapLibreFiltersAsync(string filter, bool visible)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"roads\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"filter\":" + filter + "}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(visible ? 2 : 1, Record(scene.Map).Count);
    }

    /// <summary>Nonboolean filter results fail before recording the background or features.</summary>
    /// <returns>The atomic recording assertion.</returns>
    [Fact]
    public async Task NonBooleanFilterFailsBeforeRecordingAsync()
    {
        string json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"roads","type":"line","source":"osm","source-layer":"roads","filter":["get","class"]}
            ]}
            """;
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Data-driven width/color and zoom opacity use the same resolution in budget and drawing.</summary>
    /// <returns>The recording assertions.</returns>
    [Fact]
    public async Task MapLibreDynamicPaintAsync()
    {
        string json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"road","type":"line","source":"osm","source-layer":"roads",
               "filter":["==",["get","class"],"primary"],
               "paint":{"line-width":["step",["zoom"],0,1,3],
                        "line-color":["match",["get","class"],"primary","red","blue"],
                        "line-opacity":["interpolate",["linear"],["zoom"],0,0,2,1]}}
            ]}
            """;
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(1, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.Equal(2, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 2));
        Assert.Equal(2, Record(scene.Map).Count);
    }

    /// <summary>Legacy camera stops are converted once and evaluated at continuous zoom.</summary>
    /// <returns>The recording assertions.</returns>
    [Fact]
    public async Task MapLibreLegacyStopsAsync()
    {
        string json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"road","type":"line","source":"osm","source-layer":"roads",
               "paint":{"line-width":{"stops":[[0,0],[2,4]]}}}
            ]}
            """;
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(1, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.Equal(2, Record(scene.Map).Count);
    }

    /// <summary>Identity functions select typed attributes and fall back without numeric string coercion.</summary>
    /// <param name="property">Feature attribute.</param>
    /// <param name="fallback">Optional identity default.</param>
    /// <param name="width">Expected literal width.</param>
    /// <returns>The recording assertions.</returns>
    [Theory]
    [InlineData("layer", "", 1)]
    [InlineData("missing", "", 1)]
    [InlineData("class", "", 1)]
    [InlineData("missing", ",\"default\":4", 4)]
    [InlineData("class", ",\"default\":4", 4)]
    public async Task MapLibreIdentityWidthAsync(string property, string fallback, int width)
    {
        static MapStyle ParseWidth(string value) => MapLibreStyle.Parse(
            "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"road\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-width\":" + value + "}}]}", "schema", "revision", "osm");
        string identity = "{\"type\":\"identity\",\"property\":\"" + property + "\"" + fallback + "}";
        await using Scene actual = await Scene.CreateAsync(ParseWidth(identity).Layers.ToArray());
        await using Scene expected = await Scene.CreateAsync(ParseWidth(width.ToString(System.Globalization.CultureInfo.InvariantCulture)).Layers.ToArray());
        Assert.Equal(Record(expected.Map).Count, Record(actual.Map).Count);
        Assert.True(Record(actual.Map).Count > 0);
    }

    /// <summary>Legacy array stops preserve data arrays rather than compiling them as operators.</summary>
    /// <param name="legacy">Legacy dash function.</param>
    /// <param name="modern">Equivalent explicit expression.</param>
    /// <returns>The recording assertions.</returns>
    [Theory]
    [InlineData("""{"stops":[[0,[1,1]],[2,[4,2]]]}""", """["interpolate",["exponential",1],["zoom"],0,["literal",[1,1]],2,["literal",[4,2]]]""")]
    [InlineData("""{"type":"interval","stops":[[0,[1,1]],[1,[4,2]]]}""", """["step",["zoom"],["literal",[1,1]],1,["literal",[4,2]]]""")]
    [InlineData("""{"type":"categorical","property":"class","stops":[["primary",[4,2]]],"default":[1,1]}""", """["match",["get","class"],"primary",["literal",[4,2]],["literal",[1,1]]]""")]
    [InlineData("""{"stops":[[0,[4,2]]]}""", """["literal",[4,2]]""")]
    [InlineData("""{"type":"categorical","property":"class","stops":[[{"zoom":0,"value":"primary"},[1,1]],[{"zoom":2,"value":"primary"},[4,2]]],"default":[2,2]}""", """["interpolate",["exponential",1],["zoom"],0,["match",["get","class"],"primary",["literal",[1,1]],["literal",[2,2]]],2,["match",["get","class"],"primary",["literal",[4,2]],["literal",[2,2]]]]""")]
    [InlineData("""{"type":"categorical","property":"class","stops":[[{"zoom":0,"value":"primary"},[4,2]]],"default":[1,1]}""", """["match",["get","class"],"primary",["literal",[4,2]],["literal",[1,1]]]""")]
    public async Task MapLibreLegacyArrayStopsAsync(string legacy, string modern)
    {
        static MapStyle ParseDash(string value) => MapLibreStyle.Parse(
            "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"road\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-dasharray\":" + value + "}}]}", "schema", "revision", "osm");
        await using Scene actual = await Scene.CreateAsync(ParseDash(legacy).Layers.ToArray());
        await using Scene expected = await Scene.CreateAsync(ParseDash(modern).Layers.ToArray());
        foreach (double zoom in new[] { 0d, 0.5, 1, 2, 3 })
        {
            actual.Map.SetCamera(new(0, 0, zoom));
            expected.Map.SetCamera(new(0, 0, zoom));
            int count = Record(actual.Map).Count;
            Assert.True(count > 1);
            Assert.Equal(Record(expected.Map).Count, count);
        }
    }

    /// <summary>Invalid evaluated paint fails during preflight without partially recording a map.</summary>
    /// <returns>The atomic-recording assertion.</returns>
    [Fact]
    public async Task MapLibrePaintFailureBeforeRecordingAsync()
    {
        string json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"road","type":"line","source":"osm","source-layer":"roads",
               "paint":{"line-width":["/",1,0]}}
            ]}
            """;
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Attribute conditions keep scalar types and half-open continuous zoom ranges.</summary>
    /// <returns>The recording assertions.</returns>
    [Fact]
    public async Task AttributeAndZoomSelectionAsync()
    {
        MapTileAttribute[] attributes = [new("class", "primary"), new("layer", 1L)];
        var rule = new MapStyleRule(attributes, minZoom: 1, maxZoom: 2);
        attributes[0] = new("class", "changed");
        await using Scene scene = await Scene.CreateAsync([new("roads", new(1, 0, 0, 1), new StrokeStyle2D(), rule: rule)]);
        Assert.Equal(1, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.Equal(2, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 2));
        Assert.Equal(1, Record(scene.Map).Count);
        await using Scene wrongType = await Scene.CreateAsync([new("roads", new(1, 0, 0, 1), new StrokeStyle2D(), rule: new MapStyleRule([new("layer", 1UL)]))]);
        Assert.Equal(1, Record(wrongType.Map).Count);
    }

    /// <summary>Polygon outlines are explicit, leaving the old line-only stroke contract unchanged.</summary>
    /// <returns>The fill and stroke recording assertions.</returns>
    [Fact]
    public async Task LandUseAndPolygonOutlinesAsync()
    {
        await using Scene scene = await Scene.CreateAsync([
            new("parks", new(0, 1, 0, 1)),
            new("parks", new(0, 0, 0, 1), new StrokeStyle2D(), rule: new MapStyleRule(geometryType: MapGeometryType.Polygon)),
        ]);
        Assert.Equal(3, Record(scene.Map).Count);
        await using Scene legacy = await Scene.CreateAsync([new("parks", new(0, 0, 0, 1), new StrokeStyle2D())]);
        Assert.Equal(1, Record(legacy.Map).Count);
    }

    /// <summary>Fill outlines share the fill geometry and retain both literal and expression paints.</summary>
    /// <returns>The ordered recording assertions.</returns>
    [Fact]
    public async Task FillOutlinePaintAsync()
    {
        await using Scene direct = await Scene.CreateAsync([
            new("parks", new(0, 1, 0, 1), outlineColor: new(1, 0, 0, 1)),
        ]);
        Assert.Equal(3, Record(direct.Map).Count);
        string json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"park","type":"fill","source":"osm","source-layer":"parks",
               "paint":{"fill-outline-color":["case",[">",["zoom"],0],"red","blue"],"fill-opacity":0.5}}
            ]}
            """;
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene imported = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(3, Record(imported.Map).Count);
        imported.Map.SetCamera(new(0, 0, 1));
        Assert.Equal(3, Record(imported.Map).Count);
        await using Scene tight = await Scene.CreateAsync([new("parks", new(0, 1, 0, 1), outlineColor: new(1, 0, 0, 1))], new() { MaxRecordingCpuBytes = 4096 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => tight.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentException>(() => new MapStyleLayer("roads", default, new StrokeStyle2D(), outlineColor: new(1, 0, 0, 1)));
        Assert.Throws<ArgumentException>(() => new MapStyleLayer("poi", default, pointRadius: 2, outlineColor: new(1, 0, 0, 1)));
    }

    /// <summary>Circle strokes are separate outward rings with independent alpha and preflight costs.</summary>
    /// <returns>The recording assertions.</returns>
    [Fact]
    public async Task CircleStrokePaintAsync()
    {
        await using Scene direct = await Scene.CreateAsync([new("poi", new(0, 1, 0, 0.5f), pointRadius: 4, circleStrokeWidth: 2, circleStrokeColor: new(1, 0, 0, 0.5f))]);
        Assert.Equal(5, Record(direct.Map).Count);
        await using Scene ringOnly = await Scene.CreateAsync([new("poi", default, pointRadius: 0, circleStrokeWidth: 2)]);
        Assert.Equal(3, Record(ringOnly.Map).Count);
        string json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"points","type":"circle","source":"osm","source-layer":"poi",
               "paint":{"circle-radius":4,"circle-opacity":0.25,
                        "circle-stroke-width":["step",["zoom"],0,1,2],
                        "circle-stroke-color":["to-color","red"],
                        "circle-stroke-opacity":["interpolate",["linear"],["zoom"],0,0.5,2,1]}}
            ]}
            """;
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene imported = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(3, Record(imported.Map).Count);
        imported.Map.SetCamera(new(0, 0, 1));
        Assert.Equal(5, Record(imported.Map).Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleLayer("poi", default, pointRadius: 1, circleStrokeWidth: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleLayer("roads", default, circleStrokeWidth: 1));
        await using Scene tight = await Scene.CreateAsync([new("poi", default, pointRadius: 2, circleStrokeWidth: 1)], new() { MaxRecordingCpuBytes = 4096 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => tight.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Dash patterns split strokes, preserve phase and reject excessive expansion before touching canvas.</summary>
    /// <returns>The fragmentation and preflight assertions.</returns>
    [Fact]
    public async Task DashesAndBoundedExpansionAsync()
    {
        await using Scene scene = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), dash: new MapDashStyle([8, 4], -3))]);
        Assert.InRange(Record(scene.Map).Count, 10, 100);
        await using Scene excessive = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), dash: new MapDashStyle([float.Epsilon, float.Epsilon]))]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => excessive.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Halos are drawn before fills and shared collision state gives earlier passes priority.</summary>
    /// <returns>The halo and collision assertions.</returns>
    [Fact]
    public async Task HalosAndGlobalCollisionPriorityAsync()
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, avoidCollisions: true, haloWidth: 3);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", labels), MapStyleLayer.Labels("poi", labels)]);
        Assert.Equal(3, Record(scene.Map).Count);
        var overlapping = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, haloWidth: 3);
        await using Scene all = await Scene.CreateAsync([MapStyleLayer.Labels("poi", overlapping)]);
        Assert.Equal(5, Record(all.Map).Count);
    }

    /// <summary>Candidate limits reject before recording; accepted-label caps stop deterministically.</summary>
    /// <returns>The bounded label assertions.</returns>
    [Fact]
    public async Task LabelCandidateAndAcceptedCapsAsync()
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") });
        await using Scene excessive = await Scene.CreateAsync([MapStyleLayer.Labels("poi", labels)], new() { MaxLabelCandidates = 1, MaxLabels = 1 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => excessive.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        await using Scene capped = await Scene.CreateAsync([MapStyleLayer.Labels("poi", labels)], new() { MaxLabels = 1 });
        Assert.Equal(2, Record(capped.Map).Count);
    }

    /// <summary>Lines and polygon interiors can select labels without inventing point features.</summary>
    /// <returns>The horizontal placement assertions.</returns>
    [Fact]
    public async Task LineAndPolygonPlacementAsync()
    {
        var line = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main") }, placement: MapLabelPlacement.LineCenter);
        var polygon = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Park"] = Layout("Park") }, placement: MapLabelPlacement.PolygonInterior);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", line), MapStyleLayer.Labels("parks", polygon)]);
        Assert.Equal(3, Record(scene.Map).Count);
    }

    /// <summary>Single-line outline glyphs can follow source lines.</summary>
    /// <returns>The glyph placement assertions.</returns>
    [Fact]
    public async Task AlongLineAndVectorSymbolsAsync()
    {
        var line = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, placement: MapLabelPlacement.AlongLine, haloWidth: 2);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", line), MapStyleLayer.Symbols("poi", Layout("symbol"))]);
        Assert.Equal(7, Record(scene.Map).Count);
    }

    /// <summary>Exclusions keep tunnel/bridge passes separate and missing tags remain surface candidates.</summary>
    /// <returns>The exclusion assertions.</returns>
    [Fact]
    public async Task ExcludedAttributesAndIndependentPresetAsync()
    {
        await using Scene rejected = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), rule: new MapStyleRule(excludedAttributes: [new("layer", 1L)]))]);
        Assert.Equal(1, Record(rejected.Map).Count);
        await using Scene missing = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), rule: new MapStyleRule(excludedAttributes: [new("tunnel", "yes")]))]);
        Assert.Equal(2, Record(missing.Map).Count);
        MapStyle preset = MapCartographicStyle.Create("cartographic", "v1");
        Assert.Contains(preset.Layers, layer => layer.SourceLayer == "railways" && layer.Dash is not null);
        Assert.Contains(preset.Layers, layer => layer.SourceLayer == "parks");
        Assert.Contains(preset.Layers, layer => layer.Rule?.Attributes.Any(attribute => attribute.Name == "bridge") == true);
    }

    /// <summary>Line repetition uses logical pixels and shares candidate limits.</summary>
    /// <returns>The repeated placement and admission assertions.</returns>
    [Fact]
    public async Task RepeatedRoadLabelsAsync()
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main") }, placement: MapLabelPlacement.LineCenter, repeatDistance: 64);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", labels)]);
        Assert.Equal(5, Record(scene.Map).Count);
        await using Scene excessive = await Scene.CreateAsync([MapStyleLayer.Labels("roads", labels)], new() { MaxLabelCandidates = 3, MaxLabels = 3 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => excessive.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), repeatDistance: 10));
    }

    /// <summary>Reversed and vertical lines remain readable; excessive glyph bends reject the entire label.</summary>
    /// <param name="lineCase">The line orientation or bend fixture.</param>
    /// <param name="commands">Expected command count including the background.</param>
    /// <returns>The whole-label placement assertions.</returns>
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    public async Task LineDirectionAndBendLimitsAsync(int lineCase, int commands)
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, placement: MapLabelPlacement.AlongLine);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", labels)], lineCase: lineCase);
        Assert.Equal(commands, Record(scene.Map).Count);
    }

    /// <summary>Geometry translation moves recorded centers without mutating host canvas state.</summary>
    /// <param name="dynamic">Whether to resolve a zoom-only expression offset.</param>
    /// <returns>The logical-pixel geometry assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TranslatedCircleGeometryAsync(bool dynamic)
    {
        static FillCircleCommand2D Circle(DrawList2D list)
        {
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillCircleCommand2D[] circles = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(list)!).OfType<FillCircleCommand2D>().ToArray();
            Assert.Equal(2, circles.Length);
            return circles[0];
        }

        await using Scene original = await Scene.CreateAsync([new("poi", new(1, 0, 0, 1), pointRadius: 2)]);
        await using Scene shifted = await Scene.CreateAsync([new("poi", new(1, 0, 0, 1), pointRadius: 2, translation: new(-12, 7), translationExpression: dynamic ? MapStyleExpression.Parse("""["interpolate",["linear"],["zoom"],0,["literal",[-12,7]],2,["literal",[12,-7]]]""") : null)]);
        foreach (double zoom in new[] { 0d, 0.5, 1, 2 })
        {
            original.Map.SetCamera(new(0, 0, zoom));
            shifted.Map.SetCamera(new(0, 0, zoom));
            FillCircleCommand2D before = Circle(Record(original.Map));
            FillCircleCommand2D after = Circle(Record(shifted.Map));
            Vector2 offset = dynamic ? new((float)(-12 + (12 * zoom)), (float)(7 - (7 * zoom))) : new(-12, 7);
            Assert.Equal(before.Center + offset, after.Center);
            Assert.Equal(before.Radius, after.Radius);
            Assert.Equal(before.State.Transform, after.State.Transform);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleLayer("poi", default, translation: new(float.NaN, 0)));
    }

    /// <summary>Translation pairs must be finite numeric values, not coerced strings or oversized arrays.</summary>
    /// <param name="json">Invalid expression result.</param>
    [Theory]
    [InlineData("""["literal",[1]]""")]
    [InlineData("""["literal",["1",2]]""")]
    [InlineData("""["literal",[1e100,0]]""")]
    [InlineData("""["literal",[0,0,0]]""")]
    public void RejectsInvalidTranslationExpressionResult(string json)
    {
        var layer = new MapStyleLayer("poi", default, translationExpression: MapStyleExpression.Parse(json));
        Assert.Throws<InvalidOperationException>(() => layer.ResolveTranslation(1));
    }

    /// <summary>Prepared MapLibre icons retain snapshots and use point collisions without any font or network work.</summary>
    /// <param name="overlap">Whether both nearby points may draw.</param>
    /// <param name="commands">Expected background and symbol commands.</param>
    /// <returns>The symbol recording assertions.</returns>
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public async Task MapLibrePreparedIconsAsync(bool overlap, int commands)
    {
        var icons = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        MapStyle style = MapLibreStyle.Parse(
            "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-allow-overlap\":" + (overlap ? "true" : "false") + "}}]}", "schema", "revision", "osm", icons);
        icons.Clear();
        Assert.Equal(new Vector2(-12, -5), style.Layers[0].Label!.Offset);
        Assert.Equal(!overlap, style.Layers[0].Label!.AvoidCollisions);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(commands, Record(scene.Map).Count);
    }

    /// <summary>Ignoring placement differs from overlap and still consumes the label limit.</summary>
    /// <param name="overlap">Whether the first pass ignores earlier collisions.</param>
    /// <param name="ignore">Whether it blocks later labels.</param>
    /// <param name="commands">Expected background plus accepted labels.</param>
    /// <returns>The recorded collision assertions.</returns>
    [Theory]
    [InlineData(false, false, 2)]
    [InlineData(true, false, 3)]
    [InlineData(false, true, 4)]
    [InlineData(true, true, 4)]
    public async Task MapLibreIgnorePlacementAsync(bool overlap, bool ignore, int commands)
    {
        string first = "{\"icon-image\":\"marker\",\"icon-allow-overlap\":" + (overlap ? "true" : "false") + ",\"icon-ignore-placement\":" + (ignore ? "true" : "false") + "}";
        string layer = "{\"id\":\"first\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + first + "}";
        string second = "{\"id\":\"second\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":[\"literal\",\"marker\"]}}";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + layer + "," + second + "]}", "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(ignore, style.Layers[0].Label!.IgnorePlacement);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(commands, Record(scene.Map).Count);
    }

    /// <summary>Prepared text can leave later labels unblocked without bypassing candidate limits.</summary>
    /// <returns>The text placement assertions.</returns>
    [Fact]
    public async Task MapLibreTextIgnorePlacementAsync()
    {
        var catalog = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]);
        string layer = """{"id":"labels","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-ignore-placement":true}}""";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + layer + "]}", "schema", "revision", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog });
        Assert.True(style.Layers[0].Label!.IgnorePlacement);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(3, Record(scene.Map).Count);
        await using Scene tight = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxLabels = 1, MaxLabelCandidates = 1 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => tight.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>All prepared icon anchors convert layout bounds into explicit logical-pixel origins.</summary>
    /// <param name="anchor">MapLibre anchor.</param>
    /// <param name="x">Expected offset X.</param>
    /// <param name="y">Expected offset Y.</param>
    [Theory]
    [InlineData("center", -9, -7)]
    [InlineData("left", 3, -7)]
    [InlineData("right", -21, -7)]
    [InlineData("top", -9, -2)]
    [InlineData("bottom", -9, -12)]
    [InlineData("top-left", 3, -2)]
    [InlineData("top-right", -21, -2)]
    [InlineData("bottom-left", 3, -12)]
    [InlineData("bottom-right", -21, -12)]
    public void MapLibreIconAnchors(string anchor, float x, float y)
    {
        MapStyle style = MapLibreStyle.Parse(
            "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-offset\":[3,-2],\"icon-padding\":4,\"icon-anchor\":\"" + anchor + "\"}}]}", "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(new Vector2(x, y), style.Layers[0].Label!.Offset);
        Assert.Equal(4, style.Layers[0].Label!.CollisionPadding);
    }

    /// <summary>Unprepared images, unknown properties and unsupported placement fail instead of disappearing.</summary>
    /// <param name="layout">Unsupported or malformed symbol layout.</param>
    [Theory]
    [InlineData("""{"icon-image":"missing"}""")]
    [InlineData("""{"icon-image":"{class}"}""")]
    [InlineData("""{"icon-image":"marker","symbol-placement":"line","icon-rotation-alignment":"invalid"}""")]
    [InlineData("""{"icon-image":"marker","icon-size":-1}""")]
    [InlineData("""{"icon-image":"marker","text-field":"text"}""")]
    [InlineData("""{"icon-image":"marker","icon-allow-overlap":"true"}""")]
    [InlineData("""{"icon-image":"marker","icon-ignore-placement":"true"}""")]
    [InlineData("""{"icon-image":"marker","icon-offset":[0]}""")]
    [InlineData("""{"icon-image":"marker","icon-anchor":"invalid"}""")]
    [InlineData("""{"icon-image":"marker","symbol-avoid-edges":"true"}""")]
    [InlineData("""{"icon-image":"marker","icon-optional":"true"}""")]
    public void RejectsUnsupportedPreparedIcons(string layout) => Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(
        "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }));

    /// <summary>Feature/zoom icon expressions select prepared snapshots without retaining a mutable catalog.</summary>
    /// <param name="selector">Icon name expression.</param>
    /// <param name="commands">Expected commands at zoom zero.</param>
    /// <returns>The selected icon recording assertions.</returns>
    [Theory]
    [InlineData("""["match",["get","name"],"Cafe","marker","missing"]""", 3)]
    [InlineData("""["get","name"]""", 1)]
    [InlineData("""["step",["zoom"],"marker",1,"large"]""", 3)]
    public async Task MapLibreIconSelectorsAsync(string selector, int commands)
    {
        var icons = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker"), ["large"] = Layout("large", 2) };
        MapStyle style = MapLibreStyle.Parse(
            "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-allow-overlap\":true,\"icon-image\":" + selector + "}}]}", "schema", "revision", "osm", icons);
        icons.Clear();
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(commands, Record(scene.Map).Count);
        if (selector.Contains("step", StringComparison.Ordinal))
        {
            scene.Map.SetCamera(new(0, 0, 1));
            Assert.Equal(5, Record(scene.Map).Count);
        }
    }

    /// <summary>Wrong-type selectors fail in preflight before writing any canvas commands.</summary>
    /// <param name="selector">Expression that does not produce an icon-name string.</param>
    /// <returns>The atomic failure assertions.</returns>
    [Theory]
    [InlineData("1")]
    [InlineData("""["get","missing"]""")]
    [InlineData("""["literal",["marker"]]""")]
    public async Task IconSelectorFailureIsAtomicAsync(string selector)
    {
        var labels = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse(selector));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", labels)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Prepared icon catalogs cannot exceed the fixed entry bound.</summary>
    [Fact]
    public void IconSelectorCatalogIsBounded()
    {
        TextLayout2D layout = Layout("marker");
        var icons = Enumerable.Range(0, 4097).ToDictionary(index => index.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => layout);
        Assert.Throws<ArgumentOutOfRangeException>(() => MapLabelStyle.Icons(icons, MapStyleExpression.Parse("\"marker\"")));
    }

    /// <summary>Prepared point text uses exact fonts/size, expression selection and bounded collision placement.</summary>
    /// <param name="field">Text-field expression or literal.</param>
    /// <param name="overlap">Whether nearby points may overlap.</param>
    /// <param name="count">Expected recording command count.</param>
    /// <returns>The prepared text recording assertions.</returns>
    [Theory]
    [InlineData("\"Cafe\"", false, 2)]
    [InlineData("\"Cafe\"", true, 3)]
    [InlineData("""["get","name"]""", true, 3)]
    [InlineData("""["concat",["get","name"],"!"]""", true, 1)]
    public async Task MapLibrePreparedTextAsync(string field, bool overlap, int count)
    {
        var layouts = new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") };
        string[] fonts = ["Test Font"];
        var catalog = new MapLibreTextCatalog(layouts, fonts);
        layouts.Clear();
        fonts[0] = "Changed";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog };
        MapStyle style = MapLibreStyle.Parse(
            "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":" + field + ",\"text-offset\":[1,-0.5],\"text-allow-overlap\":" + (overlap ? "true" : "false") + "},\"paint\":{\"text-color\":\"red\",\"text-opacity\":0.5}}]}", "schema", "revision", "osm", null, texts);
        texts.Clear();
        Assert.Equal(new Vector2(16, -8), style.Layers[0].Label!.Offset);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(count, recording.Count);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        foreach (FillPathCommand2D command in ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>())
        {
            Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color);
        }
    }

    /// <summary>Prepared text cannot silently use mismatched shaping metadata or unsupported combined symbols.</summary>
    /// <param name="layout">Unimplemented or incompatible text settings.</param>
    [Theory]
    [InlineData("""{"text-field":"Cafe","text-font":["Test Font"],"symbol-placement":"line","text-rotate":10,"text-rotation-alignment":"invalid"}""")]
    [InlineData("""{"text-field":"Cafe","text-font":["Other"]}""")]
    [InlineData("""{"text-field":"Cafe","text-font":["Test Font"],"text-size":-1,"symbol-placement":"line"}""")]
    [InlineData("""{"text-field":"Cafe","text-font":["Test Font"],"icon-image":"marker"}""")]
    [InlineData("""{"text-field":"Cafe","text-font":["Test Font"],"text-letter-spacing":1}""")]
    [InlineData("""{"text-field":"Cafe","text-font":["Test Font"],"symbol-placement":"line","text-anchor":"left"}""")]
    public void RejectsIncompatiblePreparedText(string layout) => Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(
        "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) }));

    /// <summary>Point text rotation reaches the shared transformed snapshot recorder.</summary>
    /// <param name="rotation">Clockwise angle in degrees.</param>
    /// <returns>The recording assertions.</returns>
    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    [InlineData(450)]
    public async Task MapLibrePointTextRotationAsync(float rotation)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-allow-overlap\":true,\"text-rotate\":" + rotation.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", null, catalogs);
        Assert.Equal(rotation % 360, style.Layers[0].Label!.PointRotation);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(3, Record(scene.Map).Count);
    }

    /// <summary>Prepared point text scales without reshaping and keeps halo width in logical pixels.</summary>
    /// <param name="size">Requested text size.</param>
    /// <returns>The transform and halo assertions.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(32)]
    public async Task MapLibrePointTextSizeAsync(float size)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-allow-overlap\":true,\"text-offset\":[1,0],\"text-size\":" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + ",\"paint\":{\"text-halo-width\":2,\"text-halo-color\":\"blue\",\"text-translate\":[\"literal\",[20,-10]]}}]}", "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(size / 16, label.PointScale);
        if (size > 0)
        {
            Assert.Equal(4, label.HaloWidth * label.PointScale);
        }

        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(size == 0 ? 1 : 5, recording.Count);
        if (size > 0)
        {
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
            var center = Vector2.Transform(new(12, 5), first.State.Transform);
            Assert.InRange(Vector2.Distance(new(148 + size, 118), center), 0, 0.0001f);
        }
    }

    /// <summary>Screen translation follows rotation and scale for literal and selected icons.</summary>
    /// <param name="selected">Whether an expression selects the snapshot.</param>
    /// <returns>The final transform assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MapLibreSymbolTranslationAsync(bool selected)
    {
        string image = selected ? """["literal","marker"]""" : "\"marker\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"icon-size\":2,\"icon-rotate\":90,\"icon-allow-overlap\":true},\"paint\":{\"icon-translate\":[20,-10],\"icon-translate-anchor\":\"viewport\"}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(new Vector2(20, -10), style.Layers[0].Label!.ScreenTranslation);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
        var center = Vector2.Transform(new(12, 5), first.State.Transform);
        Assert.InRange(Vector2.Distance(new(148, 118), center), 0, 0.0001f);
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(json.Replace("[20,-10]", "[20]"), "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }));
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(json.Replace("[20,-10]", """["case",true,["literal",[20,-10]],["get","unused"]]"""), "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), screenTranslation: new(float.NaN, 0)));
    }

    /// <summary>Translated collision boxes and clipping use final screen placement without bypassing preflight.</summary>
    /// <param name="y">Screen translation of the second pass.</param>
    /// <param name="commands">Accepted draw count including background.</param>
    /// <returns>The collision and bounded recording assertions.</returns>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(50, 3)]
    [InlineData(500, 2)]
    public async Task TranslatedSymbolCollisionsAsync(float y, int commands)
    {
        TextLayout2D icon = Layout("marker");
        var first = MapStyleLayer.Symbols("poi", icon, new(-12, -5), avoidCollisions: true);
        var second = MapStyleLayer.Symbols("poi", icon, new(-12, -5), avoidCollisions: true, screenTranslation: new(0, y));
        await using Scene scene = await Scene.CreateAsync([first, second]);
        Assert.Equal(commands, Record(scene.Map).Count);
        await using Scene tight = await Scene.CreateAsync([first, second], new() { MaxLabels = 1, MaxLabelCandidates = 1 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => tight.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera text size scales prepared outlines and em offsets without reshaping.</summary>
    /// <param name="size">Text size at zoom zero.</param>
    /// <returns>The recording assertions.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(32)]
    public async Task CameraTextSizeAsync(float size)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-allow-overlap\":true,\"text-offset\":[1,0],\"text-size\":[\"interpolate\",[\"linear\"],[\"zoom\"],0," + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",2,64]}";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(size / 16, label.ResolvePointScale(0));
        Assert.Equal((size + 64) / 32, label.ResolvePointScale(1));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(size == 0 ? 1 : 3, recording.Count);
        if (size > 0)
        {
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
            Assert.Equal(size / 16, first.State.Transform.M11);
            Assert.InRange(Vector2.Distance(new Vector2(128 + size, 128), Vector2.Transform(new(12, 5), first.State.Transform)), 0, 0.0001f);
        }
    }

    /// <summary>Prepared line text accepts uniform camera scaling without reshaping.</summary>
    [Fact]
    public void CameraTextSizeSupportsLineScaling()
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        string prefix = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",";
        string layout = "\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-size\":[\"step\",[\"zoom\"],16,1,32]";
        MapStyle style = MapLibreStyle.Parse(prefix + layout + ",\"symbol-placement\":\"line\"}}]}", "schema", "revision", "osm", null, catalogs);
        Assert.Equal(2, style.Layers[0].Label!.ResolvePointScale(1));
    }

    /// <summary>Camera-sized prepared text retains logical halo width and doubles drawing charges.</summary>
    /// <param name="size">Camera-selected text size.</param>
    /// <returns>The halo recording assertions.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(32)]
    public async Task CameraTextHaloAsync(float size)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-allow-overlap\":true,\"text-size\":[\"step\",[\"zoom\"]," + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",1,16]},\"paint\":{\"text-halo-width\":2,\"text-halo-color\":\"blue\"}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(size == 0 ? 0 : 4, label.ResolveHaloWidth(0) * label.ResolvePointScale(0));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(size == 0 ? 1 : 5, recording.Count);
        if (size > 0)
        {
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            StrokePathCommand2D stroke = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<StrokePathCommand2D>().First();
            Assert.Equal(4, stroke.Style.Width * stroke.State.Transform.M11);
        }
    }

    /// <summary>Camera-sized prepared text retains logical halo width and doubles drawing charges.</summary>
    /// <param name="size">Camera-selected text size.</param>
    /// <returns>The halo recording assertions.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(32)]
    public async Task CameraTextDynamicHaloAsync(float size)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-allow-overlap\":true,\"text-size\":[\"step\",[\"zoom\"]," + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",1,16]},\"paint\":{\"text-halo-width\":[\"step\",[\"zoom\"],2,1,4],\"text-halo-color\":\"blue\"}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(size == 0 ? 0 : 4, label.ResolveHaloWidth(0) * label.ResolvePointScale(0));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(size == 0 ? 1 : 5, recording.Count);
        if (size > 0)
        {
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            StrokePathCommand2D stroke = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<StrokePathCommand2D>().First();
            Assert.Equal(4, stroke.Style.Width * stroke.State.Transform.M11);
        }
    }

    /// <summary>Overflow during halo compensation fails before drawing even with no candidates.</summary>
    /// <returns>The atomic preflight assertions.</returns>
    [Fact]
    public async Task CameraHaloOverflowAsync()
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), haloWidth: float.MaxValue, pointScaleExpression: MapStyleExpression.Parse("0.5"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Required paired symbols paint icon then text without self-collision and skip both on missing members.</summary>
    /// <param name="missing">Make the icon selector miss its catalog.</param>
    /// <param name="optional">Allow text without its missing icon.</param>
    /// <returns>Recorded pair paint assertions.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task PairedSymbolImportAsync(bool missing, bool optional)
    {
        string image = missing ? """["literal","absent"]""" : "\"marker\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"icon-allow-overlap\":true,\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-allow-overlap\":true},\"paint\":{\"icon-color\":\"blue\",\"text-color\":\"red\"}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        if (optional)
        {
            json = json.Replace("\"icon-allow-overlap\":true", "\"icon-allow-overlap\":true,\"icon-optional\":true", StringComparison.Ordinal);
        }

        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        Assert.NotNull(style.Layers[0].CompanionLabel);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(missing ? (optional ? 2 : 0) : 4, fills.Length);
        if (!missing)
        {
            Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[0].Paint.Root).Color.B);
            Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[1].Paint.Root).Color.R);
        }
    }

    /// <summary>A text collision rejects its paired icon atomically; malformed companion paint fails in preflight.</summary>
    /// <param name="optional">Allow the icon to survive blocked text.</param>
    /// <returns>Pair collision and paint error assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PairedSymbolAtomicPlacementAsync(bool optional)
    {
        var icons = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        var icon = MapLabelStyle.Icons(icons, MapStyleExpression.Parse("\"marker\""), avoidCollisions: false);
        var text = MapLabelStyle.Icons(icons, MapStyleExpression.Parse("\"marker\""), offset: new(32, 0));
        var pair = MapStyleLayer.PairedSymbols("poi", icon, text, textOptional: optional);
        var blocker = MapStyleLayer.Symbols("poi", Layout("blocker"), offset: new(20, -5));
        await using Scene scene = await Scene.CreateAsync([blocker, pair]);
        Assert.Equal(optional ? 5 : 3, Record(scene.Map).Count);
        var invalid = MapLabelStyle.Icons(icons, MapStyleExpression.Parse("\"marker\""), colorExpression: MapStyleExpression.Parse("""["get","missing"]"""));
        await using Scene failed = await Scene.CreateAsync([MapStyleLayer.PairedSymbols("poi", icon, invalid)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => failed.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<NotSupportedException>(() => MapStyleLayer.PairedSymbols("poi", icon.WithVariableAnchors([new(0.5f, 0.5f)]), text));
    }

    /// <summary>Missing optional text preserves only its icon, with no ghost companion collision box.</summary>
    /// <returns>Optional selector and flag validation assertions.</returns>
    [Fact]
    public async Task MissingOptionalTextAsync()
    {
        var catalog = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        var icon = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"marker\""), avoidCollisions: false);
        var text = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"absent\""));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.PairedSymbols("poi", icon, text, textOptional: true)]);
        Assert.Equal(3, Record(scene.Map).Count);
        await using Scene required = await Scene.CreateAsync([MapStyleLayer.PairedSymbols("poi", icon, text)]);
        Assert.Equal(1, Record(required.Map).Count);
    }

    /// <summary>Paired members reserve both candidate slots and recording storage before any drawing.</summary>
    /// <param name="candidateLimit">Limit candidate slots instead of recording bytes.</param>
    /// <returns>Atomic budget rejection assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PairedSymbolBudgetAsync(bool candidateLimit)
    {
        var label = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
        var pair = MapStyleLayer.PairedSymbols("poi", label, label);
        var limits = new MapSessionOptions { MaxLabels = 3, MaxLabelCandidates = candidateLimit ? 3 : 100, MaxRecordingCpuBytes = candidateLimit ? 1048576 : 1024 };
        await using Scene scene = await Scene.CreateAsync([pair], limits);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Preparation snapshots fonts/options, deduplicates texts and validates typographic import contracts.</summary>
    /// <returns>Preparation and recording lifetime assertions.</returns>
    [Fact]
    public async Task PreparedTypographyContractAsync()
    {
        int calls = 0;
        string[] fonts = ["Test Font"];
        MapLibreTextLayoutOptions options = MapLibreStyle.ReadTextLayoutOptions("""{"type":"symbol","layout":{"text-field":"Cafe","text-max-width":4,"text-line-height":1.5,"text-letter-spacing":0.1,"text-justify":"auto","text-anchor":"left"}}""");
        TextLayout2D Backend(string text, IReadOnlyList<string> stack, float size, MapLibreTextLayoutOptions requested, CancellationToken token)
        {
            calls++;
            Assert.Equal("Test Font", Assert.Single(stack));
            Assert.Equal(16, size);
            Assert.Same(options, requested);
            token.ThrowIfCancellationRequested();
            return Layout(text);
        }

        var catalog = MapLibreTextCatalog.Prepare(["Cafe", "Road", "Cafe"], fonts, Backend, layoutOptions: options);
        fonts[0] = "Mutated";
        Assert.Equal(2, calls);
        Assert.Equal("Test Font", Assert.Single(catalog.Fonts));
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"x","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-max-width":4,"text-line-height":1.5,"text-letter-spacing":0.1,"text-justify":"left"}}]}""";
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["x"] = catalog };
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm", null, catalogs);
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(Json.Replace("\"text-max-width\":4", "\"text-max-width\":5", StringComparison.Ordinal), "schema", "revision", "osm", null, catalogs));
        catalogs.Clear();
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.True(Record(scene.Map).Count > 1);
        Assert.Equal(2, calls);
    }

    /// <summary>Preparation honors cancellation and input/snapshot limits without retaining a partial catalog.</summary>
    [Fact]
    public void TextPreparationLimits()
    {
        using var cancelled = new CancellationTokenSource();
        int calls = 0;
        TextLayout2D Backend(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken token)
        {
            calls++;
            return Layout(text);
        }

        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextCatalog.Prepare(["Cafe"], ["Test Font"], Backend, cancellationToken: cancelled.Token));
        Assert.Equal(0, calls);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextCatalog.Prepare(["Cafe"], ["Test Font"], Backend, maxSnapshotBytes: 1));
        Assert.Equal(0, calls);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextCatalog.Prepare(Enumerable.Repeat("Cafe", 8193), ["Test Font"], Backend));
        Assert.Equal(1, calls);
        Assert.Throws<ArgumentException>(() => MapLibreTextCatalog.Prepare(["Cafe"], ["Test Font"], (text, fonts, size, options, token) => Layout("different")));
        using var stopped = new CancellationTokenSource();
        TextLayout2D StopBackend(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken token)
        {
            stopped.Cancel();
            return Layout(text);
        }

        Assert.Throws<OperationCanceledException>(() => MapLibreTextCatalog.Prepare(["Cafe"], ["Test Font"], StopBackend, cancellationToken: stopped.Token));
        Assert.Throws<ArgumentException>(() => new MapLibreTextLayoutOptions(letterSpacing: -65));
        Assert.Throws<ArgumentException>(() => new MapLibreTextLayoutOptions(justify: "auto"));
    }

    /// <summary>Variable anchors retry after collisions and explicit em offsets replace the shared local offset.</summary>
    /// <param name="paired">Use anchor/offset pairs rather than an anchor list.</param>
    /// <param name="combined">Pair optional text with a fixed icon.</param>
    /// <returns>Recorded placement assertions.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task VariableTextAnchorsAsync(bool paired, bool combined)
    {
        string variable = paired ? "\"text-variable-anchor-offset\":[\"center\",[0,0],\"right\",[0,0]]" : "\"text-variable-anchor\":[\"center\",\"right\"]";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-padding\":0," + variable + "},\"paint\":{\"text-color\":\"red\"}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        if (combined)
        {
            json = json.Replace("\"text-padding\":0", "\"text-padding\":0,\"text-optional\":true,\"icon-image\":\"marker\",\"icon-allow-overlap\":true", StringComparison.Ordinal)
                .Replace("\"text-color\":\"red\"", "\"text-color\":\"red\",\"icon-color\":\"blue\"", StringComparison.Ordinal);
        }

        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        var blocker = MapStyleLayer.Symbols("poi", Layout("blocker"), scale: 0.1f);
        await using Scene scene = await Scene.CreateAsync([blocker, .. style.Layers]);
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D red = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First(command => Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color.R == 1);
        Assert.Equal(104, red.State.Transform.M31);
        Assert.Equal(2, (combined ? style.Layers[0].CompanionLabel : style.Layers[0].Label)!.VariableAnchors.Count);
        if (combined)
        {
            int icons = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().Count(command => Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color.B == 1);
            Assert.Equal(2, icons);
        }
    }

    /// <summary>Paired text retries reserve all member attempts before canvas writes.</summary>
    /// <returns>Retry budget rejection assertions.</returns>
    [Fact]
    public async Task PairedAnchorRetryBudgetAsync()
    {
        var label = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
        MapLabelStyle text = label.WithVariableAnchors([new(0.5f, 0.5f), new(1, 0.5f)]);
        var pair = MapStyleLayer.PairedSymbols("poi", label, text, textOptional: true);
        await using Scene scene = await Scene.CreateAsync([pair], new() { MaxLabels = 3, MaxLabelCandidates = 7 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Anchor retry lists are copied and attempts remain covered by candidate reservations.</summary>
    /// <returns>Lifetime and bounded candidate assertions.</returns>
    [Fact]
    public async Task VariableAnchorBudgetAsync()
    {
        var original = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
        Vector2[] anchors = [new(0.5f, 0.5f), new(1, 0.5f)];
        MapLabelStyle changed = original.WithVariableAnchors(anchors);
        anchors[1] = default;
        Assert.Equal(new Vector2(1, 0.5f), changed.VariableAnchors[1]);
        Assert.Empty(original.VariableAnchors);
        Assert.Throws<ArgumentException>(() => original.WithVariableAnchors([]));
        Assert.Throws<ArgumentException>(() => original.WithVariableAnchors([new(2, 0)]));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", changed)], new() { MaxLabels = 3, MaxLabelCandidates = 3 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Local offsets use feature/zoom expressions before size and rotation with correct text em units.</summary>
    /// <param name="text">Use text em units instead of icon logical pixels.</param>
    /// <returns>Recorded point transform assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PointOffsetExpressionsAsync(bool text)
    {
        string fields = text ? "\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-size\":32" : "\"icon-image\":\"marker\",\"icon-size\":2";
        string prefix = text ? "text" : "icon";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{" + fields + ",\"" + prefix + "-allow-overlap\":true,\"" + prefix + "-offset\":[\"case\",[\"has\",\"name\"],[\"literal\",[1,-2]],[\"literal\",[0,0]]]}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D fill = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First(command => Vector2.Transform(new(12, 5), command.State.Transform).X > 0);
        var center = Vector2.Transform(new(12, 5), fill.State.Transform);
        Assert.Equal(text ? 160 : 130, center.X);
        Assert.Equal(text ? 64 : 124, center.Y);
    }

    /// <summary>Radial displacement follows anchors and replaces text-offset without changing prepared catalog data.</summary>
    /// <param name="anchor">Text anchor.</param>
    /// <param name="x">Expected local x offset.</param>
    /// <param name="y">Expected local y offset.</param>
    [Theory]
    [InlineData("center", 0, 0)]
    [InlineData("top", 0, 16)]
    [InlineData("bottom", 0, -16)]
    [InlineData("left", 16, 0)]
    [InlineData("right", -16, 0)]
    public void TextRadialOffsets(string anchor, float x, float y)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\",\"text-anchor\":\"" + anchor + "\",\"text-radial-offset\":1,\"text-offset\":[99,99]}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", null, texts);
        Assert.Equal(new Vector2(x, y), style.Layers[0].Label!.ResolvePointOffset(0));
    }

    /// <summary>Malformed local offset results fail before recording and style copies retain independent configuration.</summary>
    /// <param name="expression">Invalid pair expression.</param>
    /// <returns>Atomic failure assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("""["literal",[1]]""")]
    [InlineData("""["literal",[513,0]]""")]
    [InlineData("""["get","missing"]""")]
    public async Task InvalidPointOffsetAsync(string expression)
    {
        var original = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""));
        MapLabelStyle changed = original.WithPointOffsetExpression(MapStyleExpression.Parse(expression));
        Assert.Null(original.PointOffsetExpression);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", changed)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Symbol keys establish stable collision priority or painter order for prepared text and icons.</summary>
    /// <param name="text">Use a prepared text catalog.</param>
    /// <param name="overlap">Allow all symbols to paint in key order.</param>
    /// <returns>Priority and paint assertions.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SymbolSortPriorityAsync(bool text, bool overlap)
    {
        string prefix = text ? "text" : "icon";
        string fields = text ? "\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\"" : "\"icon-image\":\"marker\"";
        string layout = "{\"symbol-sort-key\":[\"case\",[\"==\",[\"id\"],1],2,1]," + fields + ",\"" + prefix + "-allow-overlap\":" + (overlap ? "true" : "false") + "}";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + ",\"paint\":{\"" + prefix + "-color\":[\"match\",[\"id\"],1,\"red\",2,\"blue\",\"green\"]}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), lineCase: 4);
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(overlap ? 6 : 1, fills.Length);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[0].Paint.Root).Color.B);
        if (overlap)
        {
            Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(fills[^1].Paint.Root).Color.R);
        }
    }

    /// <summary>Edge avoidance checks transformed padded ink against the source tile, not only the viewport.</summary>
    /// <param name="avoid">Require containment.</param>
    /// <returns>Containment recording assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SymbolAvoidSourceEdgesAsync(bool avoid)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-size\":32,\"icon-allow-overlap\":true,\"symbol-avoid-edges\":" + (avoid ? "true" : "false") + "}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(avoid, style.Layers[0].Rule!.AvoidSymbolEdges);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(avoid ? 1 : 3, recording.Count);
    }

    /// <summary>Camera visibility gates all geometry, prepared symbols and background viewport passes.</summary>
    /// <param name="kind">Style layer family.</param>
    /// <returns>Hidden/visible recording assertions.</returns>
    [Theory]
    [InlineData("fill")]
    [InlineData("line")]
    [InlineData("circle")]
    [InlineData("background")]
    [InlineData("icon")]
    [InlineData("text")]
    public async Task CameraLayerVisibilityAsync(string kind)
    {
        string type = kind is "icon" or "text" ? "symbol" : kind;
        string source = kind == "fill" ? "parks" : kind == "line" ? "roads" : "poi";
        string extra = kind == "icon" ? ",\"icon-image\":\"marker\"" : kind == "text" ? ",\"text-font\":[\"Test Font\"],\"text-field\":\"Cafe\"" : string.Empty;
        string binding = type == "background" ? string.Empty : ",\"source\":\"osm\",\"source-layer\":\"" + source + "\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"" + type + "\"" + binding + ",\"layout\":{\"visibility\":[\"step\",[\"zoom\"],\"none\",1,\"visible\"]" + extra + "}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["x"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        Assert.False(style.Layers[0].Rule!.IsVisible(0));
        Assert.True(style.Layers[0].Rule!.IsVisible(1));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(1, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.True(Record(scene.Map).Count > 1);
    }

    /// <summary>Bad visibility values fail atomically without source matches and cannot depend on features.</summary>
    /// <param name="result">Invalid visibility result.</param>
    /// <returns>Atomic failure assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("\"hidden\"")]
    [InlineData("1")]
    public async Task InvalidLayerVisibilityAsync(string result)
    {
        var rule = new MapStyleRule(visibilityExpression: MapStyleExpression.Parse(result));
        await using Scene scene = await Scene.CreateAsync([new("absent", default, rule: rule)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentException>(() => new MapStyleRule(visibilityExpression: MapStyleExpression.Parse("""["case",true,"visible",["get","visibility"]]""")));
    }

    /// <summary>Hidden layers do not evaluate feature paint and become validated when made visible.</summary>
    /// <returns>Lazy hidden-paint assertions.</returns>
    [Fact]
    public async Task HiddenLayerPaintValidationAsync()
    {
        var rule = new MapStyleRule(visibilityExpression: MapStyleExpression.Parse("""["step",["zoom"],"none",1,"visible"]"""));
        var layer = new MapStyleLayer("roads", default, new StrokeStyle2D(), rule: rule, lineOffsetExpression: MapStyleExpression.Parse("""["get","missing"]"""));
        await using Scene scene = await Scene.CreateAsync([layer]);
        Assert.Equal(1, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Center gaps produce two colored lanes without erasing the underlying map.</summary>
    /// <param name="dashed">Use dashed lane strokes.</param>
    /// <param name="gap">Logical center gap.</param>
    /// <returns>Lane geometry and paint assertions.</returns>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 8)]
    [InlineData(true, 8)]
    [InlineData(true, 16)]
    public async Task GappedLineGeometryAsync(bool dashed, float gap)
    {
        string dash = dashed ? ",\"line-dasharray\":[2,2]" : string.Empty;
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-width\":[\"literal\",4],\"line-gap-width\":[\"case\",[\"has\",\"name\"]," + gap.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0],\"line-offset\":3,\"line-color\":\"#ff000080\"" + dash + "}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!;
        StrokePathCommand2D[] strokes = commands.OfType<StrokePathCommand2D>().ToArray();
        Assert.NotEmpty(strokes);
        float side = gap > 0 ? (gap + 4) / 2 : 0;
        float[] lanes = strokes.Select(command => command.Path.Segments[0].P0.Y).Distinct().Order().ToArray();
        Assert.Equal(gap > 0 ? new[] { 131 - side, 131 + side } : new[] { 131f }, lanes);
        Assert.All(strokes, stroke =>
        {
            Assert.Equal(4, stroke.Style.Width);
            Assert.InRange(Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color.A, 0.5019f, 0.5021f);
        });
        Assert.Single(commands.OfType<FillRectCommand2D>());
    }

    /// <summary>Gap validation and conservative dual-stroke recording reservation fail atomically.</summary>
    /// <param name="gap">Gap expression.</param>
    /// <param name="width">Stroke width.</param>
    /// <returns>Atomic failure assertions.</returns>
    [Theory]
    [InlineData("""["get","missing"]""", 4)]
    [InlineData("-1", 4)]
    [InlineData("513", 4)]
    [InlineData("\"8\"", 4)]
    [InlineData("512", 2000)]
    [InlineData("1", 600)]
    public async Task InvalidLineGapAsync(string gap, float width)
    {
        var layer = new MapStyleLayer("roads", new(1, 0, 0, 1), new StrokeStyle2D { Width = width }, lineGapWidthExpression: MapStyleExpression.Parse(gap));
        await using Scene scene = await Scene.CreateAsync([layer]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Lateral offsets share geometry across solid/dashed strokes and dynamic paint.</summary>
    /// <param name="lineCase">Source direction.</param>
    /// <param name="dashed">Record dash fragments.</param>
    /// <param name="offset">Signed displacement.</param>
    /// <returns>Recorded path coordinate assertions.</returns>
    [Theory]
    [InlineData(0, false, 8)]
    [InlineData(0, true, 8)]
    [InlineData(1, false, 8)]
    [InlineData(1, true, -8)]
    [InlineData(2, false, 8)]
    [InlineData(2, true, -8)]
    [InlineData(3, false, 8)]
    public async Task LateralLineOffsetsAsync(int lineCase, bool dashed, float offset)
    {
        string dash = dashed ? ",\"line-dasharray\":[2,2]" : string.Empty;
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-offset\":[\"case\",[\"has\",\"name\"]," + offset.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0],\"line-color\":[\"literal\",\"red\"]" + dash + "}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), lineCase: lineCase);
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        StrokePathCommand2D stroke = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<StrokePathCommand2D>().First(command => lineCase != 2 || (command.Path.Segments[0].P0.X >= 0 && command.Path.Segments[0].P0.X <= 256));
        Vector2 point = stroke.Path.Segments[0].P0;
        if (lineCase == 3)
        {
            Assert.InRange(stroke.Path.Segments[1].P0.Y, 128 + (offset * MathF.Sqrt(2)) - 0.001f, 128 + (offset * MathF.Sqrt(2)) + 0.001f);
        }
        else if (lineCase == 2)
        {
            Assert.Equal(128 - offset, point.X);
        }
        else
        {
            Assert.Equal(128 + (lineCase == 1 ? -offset : offset), point.Y);
        }

        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color.R);
    }

    /// <summary>Invalid lateral offsets fail atomically before path or dash recording.</summary>
    /// <param name="expression">Offset expression.</param>
    /// <returns>Preflight rejection assertions.</returns>
    [Theory]
    [InlineData("""["get","missing"]""")]
    [InlineData("513")]
    [InlineData("-513")]
    [InlineData("\"8\"")]
    public async Task InvalidLateralOffsetAsync(string expression)
    {
        var layer = new MapStyleLayer("roads", new(1, 0, 0, 1), new StrokeStyle2D(), lineOffsetExpression: MapStyleExpression.Parse(expression));
        await using Scene scene = await Scene.CreateAsync([layer]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Multiple backgrounds retain painter order, zoom intervals and camera alpha.</summary>
    /// <returns>Recorded viewport pass assertions.</returns>
    [Fact]
    public async Task OrderedBackgroundsAsync()
    {
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"base","type":"background","paint":{"background-color":"red"}},{"id":"poi","type":"circle","source":"osm","source-layer":"poi"},{"id":"overlay","type":"background","minzoom":1,"maxzoom":2,"paint":{"background-color":["step",["zoom"],"blue",1,"#00ff0080"],"background-opacity":["interpolate",["linear"],["zoom"],0,0,2,1]}},{"id":"last","type":"background","paint":{"background-color":"blue","background-opacity":0.25}}]}""";
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm");
        Assert.Equal(3, style.Layers.Count);
        Assert.Equal(1, style.Background.R);
        Assert.True(style.Layers[1].IsBackground);
        Assert.Throws<ArgumentException>(() => MapStyleLayer.BackgroundPass(default, new MapStyleRule(geometryType: MapGeometryType.Point)));
        Assert.Null(style.Layers[1].ResolveBackgroundColor(0));
        Assert.Null(style.Layers[1].ResolveBackgroundColor(2));
        Assert.InRange(style.Layers[1].ResolveBackgroundColor(1)!.Value.A, 0.2509f, 0.2511f);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        scene.Map.SetCamera(new(0, 0, 1));
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!;
        DrawingCommand2D[] paints = commands.Where(command => command is FillCircleCommand2D or FillRectCommand2D).ToArray();
        Assert.IsType<FillCircleCommand2D>(paints[^3]);
        FillRectCommand2D overlay = Assert.IsType<FillRectCommand2D>(paints[^2]);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(overlay.Paint.Root).Color.G);
        FillRectCommand2D last = Assert.IsType<FillRectCommand2D>(paints[^1]);
        Assert.Equal(0.25f, Assert.IsType<SolidPaintNode2D>(last.Paint.Root).Color.A);
    }

    /// <summary>Bad background results fail before drawing even without matching source data.</summary>
    /// <param name="color">Color expression.</param>
    /// <param name="opacity">Opacity expression.</param>
    /// <returns>Atomic rejection assertions.</returns>
    [Theory]
    [InlineData("null", "1")]
    [InlineData("false", "1")]
    [InlineData("\"red\"", "2")]
    [InlineData("\"red\"", "\"0.5\"")]
    public async Task InvalidBackgroundPaintAsync(string color, string opacity)
    {
        var background = MapStyleLayer.BackgroundPass(new(0, 0, 0, 1), colorExpression: MapStyleExpression.Parse(color), opacityExpression: MapStyleExpression.Parse(opacity));
        await using Scene scene = await Scene.CreateAsync([background]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentException>(() => MapStyleLayer.BackgroundPass(default, colorExpression: MapStyleExpression.Parse("""["get","color"]""")));
    }

    /// <summary>Geometry sort keys reorder source features stably before dynamic paint resolution.</summary>
    /// <param name="type">MapLibre geometry paint type.</param>
    /// <param name="source">Source layer name.</param>
    /// <returns>Recorded painter order assertions.</returns>
    [Theory]
    [InlineData("fill", "parks")]
    [InlineData("line", "roads")]
    [InlineData("circle", "poi")]
    public async Task GeometrySortKeysAsync(string type, string source)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"" + type + "\",\"source\":\"osm\",\"source-layer\":\"" + source + "\",\"layout\":{\"" + type + "-sort-key\":[\"case\",[\"==\",[\"id\"],1],2,1]},\"paint\":{\"" + type + "-color\":[\"match\",[\"id\"],1,\"red\",2,\"blue\",\"green\"]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), lineCase: 4);
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!;
        Lumyte.Mathematics.Colors.SRgba<float>[] colors = commands.Select(command => command switch
        {
            FillPathCommand2D fill => Assert.IsType<SolidPaintNode2D>(fill.Paint.Root).Color,
            FillCircleCommand2D circle => Assert.IsType<SolidPaintNode2D>(circle.Paint.Root).Color,
            StrokePathCommand2D stroke => Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color,
            _ => (Lumyte.Mathematics.Colors.SRgba<float>?)null,
        }).Where(color => color is not null).Select(color => color!.Value).ToArray();
        int copies = type == "circle" ? 2 : 1;
        Assert.Equal(3 * copies, colors.Length);
        Assert.All(colors.Take(copies), color => Assert.Equal(1, color.B));
        Assert.All(colors.Skip(copies).Take(copies), color => Assert.True(color.G > 0));
        Assert.All(colors.Skip(2 * copies), color => Assert.Equal(1, color.R));
    }

    /// <summary>Invalid sort keys and sorting scratch exhaustion fail before canvas writes.</summary>
    /// <param name="key">Ordering expression.</param>
    /// <param name="budget">Recording budget.</param>
    /// <returns>Atomic rejection assertions.</returns>
    [Theory]
    [InlineData("""["get","missing"]""", 1048576)]
    [InlineData("""["literal","1"]""", 1048576)]
    [InlineData("0", 256)]
    public async Task InvalidGeometryOrderingAsync(string key, long budget)
    {
        var rule = new MapStyleRule(sortKeyExpression: MapStyleExpression.Parse(key));
        await using Scene scene = await Scene.CreateAsync([new("poi", new(1, 0, 0, 1), pointRadius: 2, rule: rule)], new() { MaxRecordingCpuBytes = budget }, lineCase: 4);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Feature sizing and halos share preflight, transformed bounds and recorded width compensation.</summary>
    /// <param name="text">Use a text catalog rather than an icon mask.</param>
    /// <returns>Recorded transform and halo assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FeatureSymbolSizingAsync(bool text)
    {
        string layout = text
            ? """{"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true,"text-size":["case",["has","name"],32,8]}"""
            : """{"icon-image":"marker","icon-allow-overlap":true,"icon-size":["case",["has","name"],2,0.5]}""";
        string prefix = text ? "text" : "icon";
        string paint = "{\"" + prefix + "-color\":\"red\",\"" + prefix + "-halo-color\":\"blue\",\"" + prefix + "-halo-width\":[\"case\",[\"has\",\"name\"],3,1]}";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + ",\"paint\":" + paint + "}]}";
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        var missing = new MapTileFeature(2, MapGeometryType.Point, [], []);
        Assert.Equal(0.5f, label.ResolvePointScale(missing, 0));
        Assert.Equal(4, label.ResolveHaloWidth(missing, 0));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        StrokePathCommand2D stroke = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<StrokePathCommand2D>().First();
        Assert.Equal(2, stroke.State.Transform.M11);
        Assert.Equal(3, stroke.Style.Width);
    }

    /// <summary>Feature scale and halo failures retain pre-canvas atomicity and bounded visibility planning.</summary>
    /// <param name="scale">Scale expression.</param>
    /// <param name="width">Logical stroke width expression.</param>
    /// <returns>Atomic rejection assertions.</returns>
    [Theory]
    [InlineData("""["get","missing"]""", "0")]
    [InlineData("""["case",["has","name"],65,1]""", "0")]
    [InlineData("1", """["get","missing"]""")]
    [InlineData("1", """["case",["has","name"],513,0]""")]
    public async Task InvalidFeatureSymbolSizingAsync(string scale, string width)
    {
        var label = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""), pointScaleExpression: MapStyleExpression.Parse(scale), haloWidthExpression: MapStyleExpression.Parse(width));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", label)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Prepared mask tint and halo compose camera width with feature color/opacity for both selectors.</summary>
    /// <param name="selected">Use a computed icon selector.</param>
    /// <returns>Recorded paint and transform assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PaintedVectorIconsAsync(bool selected)
    {
        string image = selected ? """["literal","marker"]""" : "\"marker\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"icon-allow-overlap\":true,\"icon-size\":2},\"paint\":{\"icon-color\":[\"case\",[\"has\",\"name\"],\"red\",\"blue\"],\"icon-opacity\":[\"case\",[\"has\",\"name\"],0.5,0.25],\"icon-halo-color\":\"#0000ff80\",\"icon-halo-width\":[\"step\",[\"zoom\"],2,1,4]}}]}";
        var icons = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", icons);
        icons.Clear();
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(2, label.ResolveHaloWidth(0));
        Assert.Equal(4, label.ResolveHaloWidth(1));
        var missing = new MapTileFeature(1, MapGeometryType.Point, [], []);
        Assert.Equal(0.25f, label.ResolveColor(missing, 0)!.Value.A);
        Assert.Equal(1, label.ResolveColor(missing, 0)!.Value.B);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!;
        FillPathCommand2D fill = commands.OfType<FillPathCommand2D>().First();
        Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), Assert.IsType<SolidPaintNode2D>(fill.Paint.Root).Color);
        StrokePathCommand2D stroke = commands.OfType<StrokePathCommand2D>().First();
        Assert.Equal(2, stroke.State.Transform.M11);
        Assert.InRange(Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color.A, 0.2509f, 0.2511f);
    }

    /// <summary>Bad icon paint values fail atomically before any drawing is recorded.</summary>
    /// <param name="paint">Invalid evaluated paint.</param>
    /// <returns>Atomic failure assertions.</returns>
    [Theory]
    [InlineData("""{"icon-color":["get","missing"]}""")]
    [InlineData("""{"icon-color":"red","icon-opacity":2}""")]
    [InlineData("""{"icon-color":"red","icon-halo-width":-1}""")]
    [InlineData("""{"icon-color":"red","icon-halo-color":["literal",false]}""")]
    public async Task InvalidVectorIconPaintAsync(string paint)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\"},\"paint\":" + paint + "}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera text color overrides preserve prepared geometry and compose opacity.</summary>
    /// <returns>The recorded paint assertions.</returns>
    [Fact]
    public async Task CameraTextColorAsync()
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"labels","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true},"paint":{"text-color":["step",["zoom"],"red",1,"#0000ff80"],"text-opacity":0.5}}]}""";
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(0.5f, label.ResolveColor(0)!.Value.A);
        Assert.InRange(label.ResolveColor(1)!.Value.A, 0.2509f, 0.2511f);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D redRecording = Record(scene.Map);
        Assert.Equal(3, redRecording.Count);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D red = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(redRecording)!).OfType<FillPathCommand2D>().First();
        Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), Assert.IsType<SolidPaintNode2D>(red.Paint.Root).Color);
        scene.Map.SetCamera(new(0, 0, 1));
        DrawList2D blueRecording = Record(scene.Map);
        Assert.Equal(3, blueRecording.Count);
        FillPathCommand2D blue = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(blueRecording)!).OfType<FillPathCommand2D>().First();
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(blue.Paint.Root).Color.B);
        Assert.InRange(Assert.IsType<SolidPaintNode2D>(blue.Paint.Root).Color.A, 0.2509f, 0.2511f);
    }

    /// <summary>Invalid camera color results fail before canvas writes without candidates.</summary>
    /// <param name="result">Invalid color output.</param>
    /// <returns>The atomic assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("\"bad-color\"")]
    public async Task InvalidCameraColorAsync(string result)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), colorExpression: MapStyleExpression.Parse("[\"step\",[\"zoom\"],\"red\",1," + result + "]"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera text color overrides preserve prepared geometry and compose opacity.</summary>
    /// <returns>The recorded paint assertions.</returns>
    [Fact]
    public async Task CameraTextHaloColorAsync()
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"labels","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true},"paint":{"text-halo-color":["step",["zoom"],"red",1,"#0000ff80"],"text-opacity":0.5,"text-halo-width":2}}]}""";
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(0.5f, label.ResolveHaloColor(0).A);
        Assert.InRange(label.ResolveHaloColor(1).A, 0.2509f, 0.2511f);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D redRecording = Record(scene.Map);
        Assert.Equal(5, redRecording.Count);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        StrokePathCommand2D red = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(redRecording)!).OfType<StrokePathCommand2D>().First();
        Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), Assert.IsType<SolidPaintNode2D>(red.Paint.Root).Color);
        scene.Map.SetCamera(new(0, 0, 1));
        DrawList2D blueRecording = Record(scene.Map);
        Assert.Equal(5, blueRecording.Count);
        StrokePathCommand2D blue = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(blueRecording)!).OfType<StrokePathCommand2D>().First();
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(blue.Paint.Root).Color.B);
        Assert.InRange(Assert.IsType<SolidPaintNode2D>(blue.Paint.Root).Color.A, 0.2509f, 0.2511f);
    }

    /// <summary>Invalid camera halo color results fail before canvas writes without candidates.</summary>
    /// <param name="result">Invalid color output.</param>
    /// <returns>The atomic assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("\"bad-color\"")]
    public async Task InvalidCameraHaloColorAsync(string result)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), haloColorExpression: MapStyleExpression.Parse("[\"step\",[\"zoom\"],\"red\",1," + result + "]"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera opacity composes with fill and halo alpha without modifying snapshots.</summary>
    /// <returns>The actual recorded paint assertions.</returns>
    [Fact]
    public async Task CameraTextOpacityAsync()
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"labels","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true},"paint":{"text-color":"#ff000080","text-halo-color":"blue","text-halo-width":2,"text-opacity":["interpolate",["linear"],["zoom"],0,0,2,1]}}]}""";
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(0, label.ResolveColorOpacity(0));
        Assert.Equal(0.5f, label.ResolveColorOpacity(1));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        scene.Map.SetCamera(new(0, 0, 1));
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!;
        FillPathCommand2D fill = commands.OfType<FillPathCommand2D>().First();
        StrokePathCommand2D stroke = commands.OfType<StrokePathCommand2D>().First();
        Assert.InRange(Assert.IsType<SolidPaintNode2D>(fill.Paint.Root).Color.A, 0.2509f, 0.2511f);
        Assert.Equal(0.5f, Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color.A);
    }

    /// <summary>Bad opacity fails before recording even without candidates.</summary>
    /// <param name="result">Invalid opacity result.</param>
    /// <returns>The atomic assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("-0.01")]
    [InlineData("1.01")]
    [InlineData("\"0.5\"")]
    public async Task InvalidCameraOpacityAsync(string result)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), colorExpression: MapStyleExpression.Parse("\"red\""), opacityExpression: MapStyleExpression.Parse(result));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Invalid camera halo widths fail atomically with absent candidates.</summary>
    /// <param name="result">Invalid width.</param>
    /// <returns>The preflight assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("-1")]
    [InlineData("1e100")]
    [InlineData("\"2\"")]
    public async Task InvalidCameraHaloWidthAsync(string result)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), haloWidthExpression: MapStyleExpression.Parse(result));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Feature colors resolve independently and missing attributes fail before any writes.</summary>
    /// <returns>The recorded feature paint assertions.</returns>
    [Fact]
    public async Task FeatureTextColorAsync()
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"labels","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true},"paint":{"text-color":["case",["has","name"],"red","blue"],"text-opacity":0.5}}]}""";
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        var named = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Cafe")]);
        var missing = new MapTileFeature(2, MapGeometryType.Point, [], []);
        Assert.Equal(1, label.ResolveColor(named, 0)!.Value.R);
        Assert.Equal(1, label.ResolveColor(missing, 0)!.Value.B);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D fill = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
        Assert.Equal(0.5f, Assert.IsType<SolidPaintNode2D>(fill.Paint.Root).Color.A);
        var invalid = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), colorExpression: MapStyleExpression.Parse("""["get","missing-color"]"""));
        await using Scene badScene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", invalid)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => badScene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Feature colors resolve independently and missing attributes fail before any writes.</summary>
    /// <returns>The recorded feature paint assertions.</returns>
    [Fact]
    public async Task FeatureTextHaloOpacityAsync()
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"labels","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"Cafe","text-allow-overlap":true},"paint":{"text-color":"red","text-halo-width":2,"text-halo-color":["case",["has","name"],"red","blue"],"text-opacity":["case",["has","name"],0.5,0.25]}}]}""";
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm", null, catalogs);
        MapLabelStyle label = style.Layers[0].Label!;
        var named = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Cafe")]);
        var missing = new MapTileFeature(2, MapGeometryType.Point, [], []);
        Assert.Equal(1, label.ResolveHaloColor(named, 0).R);
        Assert.Equal(1, label.ResolveHaloColor(missing, 0).B);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D fill = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
        Assert.Equal(0.5f, Assert.IsType<SolidPaintNode2D>(fill.Paint.Root).Color.A);
        Assert.Equal(0.25f, label.ResolveColorOpacity(missing, 0));
        StrokePathCommand2D stroke = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<StrokePathCommand2D>().First();
        Assert.Equal(0.5f, Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color.A);
        var invalid = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, MapStyleExpression.Parse("\"Cafe\""), colorExpression: MapStyleExpression.Parse("\"red\""), opacityExpression: MapStyleExpression.Parse("""["get","missing-opacity"]"""));
        await using Scene badScene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", invalid)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => badScene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera rotation reaches literal and selected icon transforms.</summary>
    /// <param name="selected">Whether selection uses an expression.</param>
    /// <returns>The recording assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SymbolCameraRotationAsync(bool selected)
    {
        string image = selected ? """["literal","marker"]""" : "\"marker\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"icon-allow-overlap\":true,\"icon-rotate\":[\"interpolate\",[\"linear\"],[\"zoom\"],0,90,2,270]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(180, style.Layers[0].Label!.ResolvePointRotation(1));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
        Assert.InRange(first.State.Transform.M12, 0.9999f, 1.0001f);
        Assert.InRange(first.State.Transform.M11, -0.0001f, 0.0001f);
    }

    /// <summary>Attribute rotation reaches both literal and selected icons without mutating catalogs.</summary>
    /// <param name="selected">Whether the icon is dynamically selected.</param>
    /// <returns>The recorded transform assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SymbolFeatureRotationAsync(bool selected)
    {
        string image = selected ? """["literal","marker"]""" : "\"marker\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"icon-allow-overlap\":true,\"icon-rotate\":[\"case\",[\"has\",\"name\"],90,180]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        var missing = new MapTileFeature(2, MapGeometryType.Point, [], []);
        Assert.Equal(180, style.Layers[0].Label!.ResolvePointRotation(missing, 0));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
        Assert.InRange(first.State.Transform.M12, 0.9999f, 1.0001f);
        Assert.InRange(first.State.Transform.M11, -0.0001f, 0.0001f);
        var invalid = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""), pointRotationExpression: MapStyleExpression.Parse("""["get","missing-angle"]"""));
        await using Scene badScene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", invalid)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => badScene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Rotation failures are detected even without matching candidates.</summary>
    /// <param name="result">Invalid expression output.</param>
    /// <returns>The atomic failure assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("\"90\"")]
    [InlineData("1e100")]
    public async Task InvalidCameraRotationAsync(string result)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), pointRotationExpression: MapStyleExpression.Parse("[\"step\",[\"zoom\"],0,1," + result + "]"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), placement: MapLabelPlacement.LineCenter, pointRotationExpression: MapStyleExpression.Parse("""["zoom"]""")));
    }

    /// <summary>Camera scale reaches literal and selected icon transforms.</summary>
    /// <param name="selected">Whether selection uses an expression.</param>
    /// <returns>The recording assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SymbolCameraScaleAsync(bool selected)
    {
        string image = selected ? """["literal","marker"]""" : "\"marker\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"icon-allow-overlap\":true,\"icon-size\":[\"interpolate\",[\"linear\"],[\"zoom\"],0,2,2,4]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(3, style.Layers[0].Label!.ResolvePointScale(1));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
        Assert.InRange(first.State.Transform.M22, 1.9999f, 2.0001f);
        Assert.InRange(first.State.Transform.M11, 1.9999f, 2.0001f);
    }

    /// <summary>Scale failures are detected even without matching candidates.</summary>
    /// <param name="result">Invalid expression output.</param>
    /// <returns>The atomic failure assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("\"90\"")]
    [InlineData("1e100")]
    [InlineData("-1")]
    public async Task InvalidCameraScaleAsync(string result)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), pointScaleExpression: MapStyleExpression.Parse("[\"step\",[\"zoom\"],0,1," + result + "]"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), placement: MapLabelPlacement.PolygonInterior, pointScaleExpression: MapStyleExpression.Parse("""["zoom"]""")));
    }

    /// <summary>Camera translation pairs resolve identically for rendering and public inspection.</summary>
    /// <param name="selected">Whether the icon name is expression-selected.</param>
    /// <returns>The recorded camera expression assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SymbolCameraTranslationAsync(bool selected)
    {
        string image = selected ? """["literal","marker"]""" : "\"marker\"";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"icon-allow-overlap\":true},\"paint\":{\"icon-translate\":[\"interpolate\",[\"linear\"],[\"zoom\"],0,[\"literal\",[20,-10]],2,[\"literal\",[40,10]]]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        MapLabelStyle label = style.Layers[0].Label!;
        Assert.Equal(new Vector2(30, 0), label.ResolveScreenTranslation(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.ResolveScreenTranslation(double.NaN));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
        var center = Vector2.Transform(new(12, 5), first.State.Transform);
        Assert.InRange(Vector2.Distance(new(148, 118), center), 0, 0.0001f);
    }

    /// <summary>Bad camera translation results fail before any canvas writes, even without matching labels.</summary>
    /// <param name="result">Invalid result selected at zoom one.</param>
    /// <returns>The atomic preflight assertions.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("1")]
    [InlineData("""["literal",[1]]""")]
    [InlineData("""["literal",["1",2]]""")]
    [InlineData("""["literal",[1e100,2]]""")]
    public async Task InvalidCameraSymbolTranslationAsync(string result)
    {
        var expression = MapStyleExpression.Parse("[\"step\",[\"zoom\"],[\"literal\",[0,0]],1," + result + "]");
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), screenTranslationExpression: expression);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", label)]);
        scene.Map.SetCamera(new(0, 0, 1));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), screenTranslationExpression: MapStyleExpression.Parse("""["get","offset"]""")));
    }

    /// <summary>Catalogs reject mismatched text keys, invalid size and empty font stacks before recording.</summary>
    [Fact]
    public void PreparedTextCatalogContracts()
    {
        Assert.Throws<ArgumentException>(() => new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["wrong"] = Layout("Cafe") }, ["Test Font"]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), ["Test Font"], float.NaN));
        Assert.Throws<ArgumentException>(() => new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), []));
    }

    /// <summary>Literal text tokens expand before case conversion and select already-shaped catalog entries.</summary>
    /// <param name="field">Literal tokenized field.</param>
    /// <param name="transform">Case transform.</param>
    /// <param name="text">Prepared output text.</param>
    /// <returns>The token selection assertions.</returns>
    [Theory]
    [InlineData("{name}", "none", "Cafe")]
    [InlineData("Place {name}", "none", "Place Cafe")]
    [InlineData("{missing}{name}", "uppercase", "CAFE")]
    [InlineData("{name}", "lowercase", "cafe")]
    [InlineData("{{name}}", "none", "{Cafe}")]
    [InlineData("{name", "none", "{name")]
    public async Task MapLibreTextTokensAsync(string field, string transform, string text)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { [text] = Layout(text) }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":" + System.Text.Json.JsonSerializer.Serialize(field) + ",\"text-transform\":\"" + transform + "\",\"text-allow-overlap\":true}";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", null, catalogs);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        Assert.Equal(3, Record(scene.Map).Count);
    }

    /// <summary>Halo width expands outward and opacity applies independently to its color, with doubled CPU charge.</summary>
    /// <returns>The recorded halo and atomic budget assertions.</returns>
    [Fact]
    public async Task MapLibrePreparedTextHaloAsync()
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle style = MapLibreStyle.Parse(
            """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"labels","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Test Font"],"text-field":"{name}","text-allow-overlap":true},"paint":{"text-opacity":0.25,"text-halo-width":2,"text-halo-color":"blue"}}]}""", "schema", "revision", "osm", null, catalogs);
        Assert.Equal(4, style.Layers[0].Label!.HaloWidth);
        Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 1, 0.25f), style.Layers[0].Label!.HaloColor);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(5, recording.Count);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        StrokePathCommand2D[] halos = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<StrokePathCommand2D>().ToArray();
        Assert.Equal(2, halos.Length);
        Assert.All(halos, halo => Assert.Equal(4, halo.Style.Width));
        await using Scene tight = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxRecordingCpuBytes = 4096 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => tight.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Prepared road text follows line direction, repeats at bounded spacing and checks bend limits.</summary>
    /// <param name="placement">Line placement mode.</param>
    /// <param name="spacing">Logical-pixel repeat spacing.</param>
    /// <param name="lineCase">Source orientation or bend.</param>
    /// <param name="maxAngle">Maximum inter-outline bend.</param>
    /// <param name="commands">Expected recording commands.</param>
    /// <returns>The line recording and candidate budget assertions.</returns>
    [Theory]
    [InlineData("line-center", 250, 0, 45, 3)]
    [InlineData("line", 64, 0, 45, 9)]
    [InlineData("line", 64, 1, 45, 9)]
    [InlineData("line", 64, 2, 45, 9)]
    [InlineData("line-center", 250, 3, 45, 1)]
    [InlineData("line-center", 250, 3, 180, 3)]
    public async Task MapLibrePreparedLineTextAsync(string placement, int spacing, int lineCase, int maxAngle, int commands)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"{name}\",\"text-allow-overlap\":true,\"symbol-placement\":\"" + placement + "\",\"symbol-spacing\":" + spacing + ",\"text-max-angle\":" + maxAngle + "}";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", null, catalogs);
        Assert.Equal(MapLabelPlacement.AlongLine, style.Layers[0].Label!.Placement);
        Assert.Equal(maxAngle, style.Layers[0].Label!.MaxAngle);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), lineCase: lineCase);
        Assert.Equal(commands, Record(scene.Map).Count);
        if (placement == "line")
        {
            await using Scene tight = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxLabels = 1, MaxLabelCandidates = 1 }, lineCase: lineCase);
            var canvas = new Canvas2D();
            canvas.Begin();
            Assert.Throws<InvalidOperationException>(() => tight.Map.Record(canvas));
            Assert.Equal(0, canvas.End().Count);
        }
    }

    /// <summary>Point icon size and signed rotation transform both anchor-relative outlines and local offsets.</summary>
    /// <param name="scale">Icon scale, including invisible zero.</param>
    /// <param name="rotation">Clockwise degrees.</param>
    /// <param name="expression">Whether the image name is expression-selected.</param>
    /// <returns>The recorded transform assertions.</returns>
    [Theory]
    [InlineData(2, 0, false)]
    [InlineData(2, 90, false)]
    [InlineData(2, -90, true)]
    [InlineData(0, 90, true)]
    public async Task MapLibreIconTransformsAsync(float scale, float rotation, bool expression)
    {
        string image = expression ? """["literal","marker"]""" : "\"marker\"";
        string layout = "{\"icon-image\":" + image + ",\"icon-offset\":[3,4],\"icon-allow-overlap\":true,\"icon-size\":" + scale.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"icon-rotate\":" + rotation.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
        MapStyle style = MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(scale, style.Layers[0].Label!.PointScale);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        DrawList2D recording = Record(scene.Map);
        Assert.Equal(scale == 0 ? 1 : 3, recording.Count);
        if (scale > 0)
        {
            System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            FillPathCommand2D first = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().First();
            var center = Vector2.Transform(new(12, 5), first.State.Transform);
            Vector2 expected = new Vector2(128, 128) + Vector2.Transform(new Vector2(3, 4) * scale, Matrix3x2.CreateRotation(rotation * MathF.PI / 180));
            Assert.InRange(Vector2.Distance(expected, center), 0, 0.0001f);
            Assert.InRange(Math.Abs(Math.Sqrt((first.State.Transform.M11 * first.State.Transform.M11) + (first.State.Transform.M12 * first.State.Transform.M12)) - scale), 0, 0.0001);
        }
    }

    /// <summary>Collision boxes use scaled ink bounds rather than the unscaled snapshot dimensions.</summary>
    /// <param name="scale">Point-symbol scale.</param>
    /// <param name="commands">Expected recording commands.</param>
    /// <returns>The collision assertions.</returns>
    [Theory]
    [InlineData(0.1f, 3)]
    [InlineData(1, 2)]
    public async Task ScaledIconCollisionsAsync(float scale, int commands)
    {
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Symbols("poi", Layout("marker"), new(-12, -5), true, collisionPadding: 0, scale: scale)]);
        Assert.Equal(commands, Record(scene.Map).Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => MapStyleLayer.Symbols("poi", Layout("marker"), scale: float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => MapStyleLayer.Symbols("poi", Layout("marker"), rotation: float.PositiveInfinity));
    }

    /// <summary>Public style inputs fail early rather than creating unbounded conversion loops.</summary>
    [Fact]
    public void RejectsInvalidStyleInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapDashStyle([0, 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapDashStyle([1, 2, 3]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapDashStyle([1, float.NaN]));
        Assert.Throws<ArgumentException>(() => new MapStyleLayer("roads", new(1, 1, 1, 1), dash: new MapDashStyle([1, 1])));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleRule(minZoom: 2, maxZoom: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleRule(maxZoom: double.NaN));
        Assert.Throws<ArgumentException>(() => new MapStyleRule([new("value", 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), haloWidth: float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), placement: (MapLabelPlacement)99));
    }

    private static MapStyle ScaledLineStyle(string placement, string size, string halo, string offset = "[0,0]", bool upright = true)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"Main\",\"text-allow-overlap\":true,\"symbol-placement\":\"" + placement + "\",\"symbol-spacing\":128,\"text-max-angle\":180,\"text-size\":" + size + ",\"text-offset\":" + offset + ",\"text-keep-upright\":" + (upright ? "true" : "false") + "}";
        string paint = "{\"text-color\":\"red\",\"text-opacity\":0.5,\"text-halo-color\":\"blue\",\"text-halo-width\":" + halo + "}";
        return MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":" + layout + ",\"paint\":" + paint + "}]}", "schema", "revision", "osm", null, catalogs);
    }

    private static MapStyle CameraLineStyle(string name, string expression, string placement = "line")
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"{name}\",\"text-allow-overlap\":true,\"symbol-placement\":\"" + placement + "\",\"" + name + "\":" + expression + "}";
        return MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", null, catalogs);
    }

    private static TextLayout2D Layout(string text, int glyphs = 1)
    {
        var drawings = new List<TextDrawing2D>();
        for (int index = 0; index < glyphs; index++)
        {
            var builder = new PathBuilder2D();
            builder.MoveTo(new(index * 24, 0));
            builder.LineTo(new((index * 24) + 20, 0));
            builder.LineTo(new((index * 24) + 20, 10));
            builder.Close();
            drawings.Add(new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(0, 0, 0, 1))));
        }

        return TextLayout2D.FromDrawings(text, new(0, 0, glyphs * 24, 10), new(0, 0, glyphs * 24, 10), 1, drawings);
    }

    private static DrawList2D Record(MapSession map)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        return canvas.End();
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly MemoryManager _memory = new();
        private readonly ResourceManager _manager;

        private Scene(MapStyleLayer[] passes, MapSessionOptions? options, int lineCase, MapTileContent? content)
        {
            _manager = new ResourceManager("cartographic", new Source(), [new Stage(lineCase, content)], _memory, new Runtime());
            Map = new(_manager, new Tiles(), new("cartographic", "v1", new(1, 1, 1, 1), passes), options ?? new(), [new(0, 0, 0)]);
            Map.SetViewport(new(256, 256));
        }

        internal MapSession Map { get; }

        public async ValueTask DisposeAsync()
        {
            await Map.DisposeAsync();
            await _manager.DisposeAsync();
            await _memory.DisposeAsync();
        }

        internal static async Task<Scene> CreateAsync(MapStyleLayer[] passes, MapSessionOptions? options = null, int lineCase = 0, MapTileContent? content = null)
        {
            var scene = new Scene(passes, options, lineCase, content);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (scene.Map.PublishedTiles != 1)
            {
                scene.Map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            return scene;
        }
    }

    private sealed class RasterSubmission : IGraphicsSubmission
    {
        public SubmissionStatus Status { get; private set; } = SubmissionStatus.Pending;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default)
            => Status == SubmissionStatus.Completed ? ValueTask.CompletedTask : ValueTask.FromException(new InvalidOperationException("Submission is pending."));

        public void Dispose() => Status = SubmissionStatus.Disposed;

        internal void Complete() => Status = SubmissionStatus.Completed;
    }

    private sealed class RasterTexture : IGraphicsTexture
    {
        public uint Width { get; init; } = 16;

        public uint Height { get; init; } = 16;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format { get; init; } = TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.Sampled;

        internal bool Disposed { get; private set; }

        internal bool FailNextDispose { get; set; }

        internal int DisposeCount { get; private set; }

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (Width, Height);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => new RasterView(this);

        public void Dispose()
        {
            DisposeCount++;
            if (FailNextDispose)
            {
                FailNextDispose = false;
                throw new InvalidOperationException("Retry texture release.");
            }

            Disposed = true;
        }
    }

    private sealed class RasterView(IGraphicsTexture texture) : IGraphicsTextureView
    {
        public IGraphicsTexture Texture => texture;

        public TextureViewInfo Info { get; } = new()
        {
            Format = texture.Format,
            Dimension = TextureViewDimension.D2,
            BaseMipLevel = 0,
            MipLevelCount = 1,
            BaseArrayLayer = 0,
            ArrayLayerCount = 1,
        };

        internal int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private sealed class RasterSampler : IGraphicsSampler
    {
        public SamplerDesc Desc { get; } = new();

        internal int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private sealed class Tiles() : MapTileSet("cartographic", "v1", "cartographic", 0, 4, "handmade", new("cartographic"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"cartographic/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class Stage(int lineCase, MapTileContent? content) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (content is not null)
            {
                return ValueTask.FromResult(content);
            }

            MapPoint[] linePoints = lineCase switch
            {
                1 => [new(768, 512), new(256, 512)],
                2 => [new(512, 256), new(512, 768)],
                3 => [new(256, 256), new(512, 512), new(768, 256)],
                _ => [new(256, 512), new(768, 512)],
            };
            var line = new MapTileFeature(1, MapGeometryType.LineString, [new(System.Collections.Immutable.ImmutableArray.CreateRange(linePoints), false)], [new("class", "primary"), new("layer", 1L), new("name", "Main")]);
            var polygon = new MapTileFeature(2, MapGeometryType.Polygon, [new([new(200, 200), new(824, 200), new(824, 824), new(200, 824)], false), new([new(400, 400), new(400, 624), new(624, 624), new(624, 400)], true)], [new("name", "Park")]);
            var points = new MapTileFeature(3, MapGeometryType.Point, [new([new(512, 512), new(520, 512)], false)], [new("name", "Cafe")]);
            if (lineCase == 4)
            {
                System.Collections.Immutable.ImmutableArray<MapTileFeature> Ordered(MapTileFeature basis) =>
                    [basis with { Id = 1 }, basis with { Id = 2 }, basis with { Id = 3 }];
                return ValueTask.FromResult(new MapTileContent([new("roads", 1024, Ordered(line)), new("parks", 1024, Ordered(polygon)), new("poi", 1024, Ordered(points))], "v1", 65536, 65536));
            }

            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [line]), new("parks", 1024, [polygon]), new("poi", 1024, [points])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }

    private sealed class Runtime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }
}

using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Source tile boundaries do not override explicitly configured symbol priority.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Global key ordering selects collisions and painter order; ties retain normalized tile traversal.</summary>
    /// <param name="overlap">Allow both labels.</param>
    /// <param name="reverse">Reverse source traversal.</param>
    /// <param name="tie">Give both symbols the same key.</param>
    /// <returns>Recorded independent feature colors in global priority order.</returns>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public async Task GlobalSymbolSortPriorityAsync(bool overlap, bool reverse, bool tie)
    {
        await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(overlap, reverse, tie);
        var canvas = new Canvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        DrawList2D recording = canvas.End();
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(overlap ? 2 : 1, fills.Length);
        bool firstRed = tie && !reverse;
        Assert.Equal(firstRed ? 1 : 0, Assert.IsType<SolidPaintNode2D>(fills[0].Paint.Root).Color.R);
        if (overlap)
        {
            Assert.Equal(firstRed ? 0 : 1, Assert.IsType<SolidPaintNode2D>(fills[^1].Paint.Root).Color.R);
        }
    }

    /// <summary>Aggregate feature-copy scratch caps and malformed keys fail before any canvas writes.</summary>
    /// <param name="caseId">Global entry cap, CPU budget, or a malformed key in the second source.</param>
    /// <returns>Atomic preflight rejection.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task GlobalSymbolSortPreflightAsync(int caseId)
    {
        await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(true, false, false, caseId == 0 ? 32769 : 1, caseId == 1 ? new() { MaxRecordingCpuBytes = 1024 } : null, caseId == 2);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }
}

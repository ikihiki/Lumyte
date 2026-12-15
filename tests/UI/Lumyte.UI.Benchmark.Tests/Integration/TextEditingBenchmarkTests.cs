using Lumyte.TextEditing;
using Lumyte.UI.TextEditing;
using Lumyte.UI.TextEditing.Parley.Benchmarks;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Functional proof of bounded editor waves and native CPU UI metadata.</summary>
public sealed partial class TextEditingBenchmarkTests
{
    /// <summary>Checks explicit fonts, wrapping, grapheme-safe UI carets and revision metadata.</summary>
    /// <param name="script">The native CPU script fixture.</param>
    [Theory]
    [InlineData("Latin")]
    [InlineData("Japanese")]
    [InlineData("Bidi")]
    [InlineData("Grapheme")]
    [Trait("Execution", "Integration")]
    public void ParleyLayoutsExposeActualUiEditingGeometry(string script)
    {
        var benchmark = new ParleyUiLayoutBenchmarks { Script = script };
        benchmark.Setup();
        try
        {
            UiTextLayout warm = benchmark.WarmWrappedLayout();
            UiTextLayout cold = benchmark.ColdEngineLayout();
            Assert.Equal(warm.Size, cold.Size);
            Assert.True(warm.Size.X > 0);
            Assert.True(warm.Size.Y > 18);
            Assert.NotEmpty(warm.GetRangeBounds(new(0, 8)));
            Assert.All(warm.CaretStops, c => Assert.Contains(c.Position, TextDocument.GraphemeBoundaries(benchmark.CaptureDocument().Text)));
            ulong before = benchmark.CaptureDocument().Revision;
            UiTextLayout edited = benchmark.EditMetadata();
            Assert.True(edited.DocumentRevision > before);
            Assert.Equal(benchmark.CaptureDocument().Revision, edited.DocumentRevision);
            Assert.True(benchmark.EditMetadata().DocumentRevision > edited.DocumentRevision);
        }
        finally
        {
            benchmark.Cleanup();
        }
    }
}

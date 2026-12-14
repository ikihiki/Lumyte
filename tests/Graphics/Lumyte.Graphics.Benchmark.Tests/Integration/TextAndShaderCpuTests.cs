using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders.Benchmark;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Graphics.Text.Parley.Benchmark;
using Xunit;

namespace Lumyte.Graphics.Benchmark.Tests;

/// <summary>Functional public-API coverage, independent of benchmark timing or allocation budgets.</summary>
public sealed partial class TextAndShaderCpuTests
{
    /// <summary>CPU compilation yields a real target artifact which survives transport parsing.</summary>
    /// <returns>The completed external compiler verification.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task ShaderCompilerUsesRealSlangArtifactAsync()
    {
        var fixture = new ShaderCompilerBenchmarks();
        await fixture.SetupAsync();
        ShaderTargetData parsed = fixture.ReadArtifact();
        ShaderArtifact compiled = await fixture.CompileSpirVAsync();
        Assert.NotEmpty(parsed.Code);
        Assert.Equal(ShaderTarget.SpirV, parsed.Target);
        Assert.Equal(ShaderStage.Compute, parsed.Stage);
        Assert.NotEmpty(compiled.GetTarget(ShaderTarget.SpirV).ReflectionJson);
    }

    /// <summary>Native text snapshots survive cold engine disposal and contain editing geometry.</summary>
    /// <param name="paragraph">The bounded paragraph profile.</param>
    [Theory]
    [InlineData("Latin")]
    [InlineData("Multiscript")]
    [InlineData("Wrapped")]
    [Trait("Execution", "Integration")]
    public void ParleyShapesLicensedFontsAndRetainsSnapshots(string paragraph)
    {
        var fixture = new ParleyLayoutBenchmarks { Paragraph = paragraph };
        fixture.Setup();
        try
        {
            ParleyTextLayout2D warm = fixture.ShapeRetainedEngine();
            ParleyTextLayout2D cold = fixture.ShapeColdEngine();
            Assert.NotEmpty(warm.Glyphs);
            Assert.NotEmpty(warm.Layout.Geometry);
            Assert.NotEmpty(fixture.GenerateShapedOutlineMtsdf().Pixels.ToArray());
            Assert.NotEmpty(warm.Carets);
            Assert.NotEmpty(warm.SelectionRects);
            Assert.Equal(warm.Layout.Bounds, cold.Layout.Bounds);
            Assert.Equal(warm.Layout.Text, fixture.CopyCachedSnapshot().Text);
            Assert.True(fixture.ReadCachedEditingGeometry() > warm.Glyphs.Count);
            if (paragraph == "Wrapped")
            {
                Assert.True(warm.Layout.LineCount > 1);
            }
        }
        finally
        {
            fixture.Cleanup();
        }
    }
}

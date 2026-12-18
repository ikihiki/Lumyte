using Lumyte.Documentation.Examples;
using Xunit;

namespace Lumyte.Documentation.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class RunnerTests
{
    /// <summary>The list contains both native and browser document identities without duplicates.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task ListMatchesGeneratedCatalogAsync()
    {
        (int code, string output, string error) = await RunAsync("--list");
        Assert.Equal(0, code);
        Assert.Empty(error);
        string[] ids = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(SampleProgramCatalog.Keys, ids);
        Assert.NotEmpty(ids);
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
        foreach (string lesson in new[]
        {
            "first", "clips", "pcm", "stereo", "wave", "transport", "seek", "loop",
            "endpoint", "snapshot", "gain", "mixer", "overlap", "pool", "crossfade", "game",
        })
        {
            Assert.Equal("signals", SampleProgramCatalog.PreviewKind($"features/audio/lessons/{lesson}.md#{lesson}"));
        }

        Assert.Contains("features/ui/styling.md#theme-and-style", ids);
        Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind("features/ui/styling.md#theme-and-style"));
        Assert.Equal("signals", SampleProgramCatalog.PreviewKind("features/execution/README.md#buffer-return"));
        Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind("features/animation/player.md#player"));
        foreach (string lesson in new[]
        {
            "keyframes", "hold", "timing", "path", "hermite", "rotation",
            "remap", "blend", "sequence", "stagger", "reverse",
        })
        {
            Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind($"features/animation/{lesson}.md#{lesson}"));
        }

        foreach (string lesson in new[]
        {
            "channels", "fill", "markers", "controls", "loop", "transitions",
            "state-events",
        })
        {
            Assert.Equal("signals", SampleProgramCatalog.PreviewKind($"features/animation/{lesson}.md#{lesson}"));
        }

        foreach (string drawing in new[]
        {
            "rect", "rounded-rect", "paint", "line", "strokes", "curves", "paths", "mesh",
            "transform", "clip", "clip-path", "gradients", "layers",
            "image", "mask", "distance-field", "content", "packets",
            "text", "text-fonts", "text-wrap", "text-align", "text-spacing", "text-bounds",
            "text-style", "text-run", "text-glyphs", "text-bidi", "text-features", "text-color", "text-selection",
        })
        {
            Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind($"features/graphics/drawing2d/{drawing}.md#{drawing}"));
        }

        Assert.Contains("features/resources/settings.md#save", ids);
        foreach (string id in new[] { "game/README.md#coin-run", "game/movement.md#move", "animation/easing.md#race" })
        {
            Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind("features/" + id));
        }

        Assert.Equal("signals", SampleProgramCatalog.PreviewKind("features/game/collection.md#hit"));
        Assert.Equal("signals", SampleProgramCatalog.PreviewKind("features/game/worlds.md#pause"));
        foreach (string lesson in new[]
        {
            "tutorial.md#settings-tour", "tutorial/draft.md#settings-start", "tutorial/draft.md#settings-draft",
            "tutorial/products.md#products-detail", "tutorial/game.md#game-settings", "tutorial/game.md#game-title",
            "concepts/state.md#recreated-state",
            "concepts/declarative.md#slot", "concepts/structure.md#filtered-rows", "concepts/layout.md#width",
            "concepts/lifecycle.md#identity", "concepts/lifecycle.md#greeting",
            "concepts/sharing.md#linked-counters", "concepts/sharing.md#derived-total",
        })
        {
            Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind("features/ui/" + lesson));
        }

        Assert.Equal("signals", SampleProgramCatalog.PreviewKind("features/ui/concepts/input.md#focus-order"));
        Assert.Equal("signals", SampleProgramCatalog.PreviewKind("features/ui/tutorial/game.md#game-commands"));

        foreach (string control in new[] { "button", "switch", "slider", "check-box" })
        {
            Assert.DoesNotContain($"features/ui/components/{control}.md#look-basic", ids);
            Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind($"features/ui/components/{control}.md#look-color"));
        }

        Assert.DoesNotContain("features/ui/components/slider.md#look-vertical", ids);
        Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind("features/ui/components/button.md#save"));
        Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind("features/ui/components/check-box.md#mixed"));
        Assert.DoesNotContain("features/ui/components/slider.md#steps", ids);
        Assert.DoesNotContain("features/ui/tutorial/navigation.md#settings-navigation", ids);
        Assert.DoesNotContain("features/ui/tutorial/launch.md#settings-launch", ids);
        Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind("features/ui/getting-started.md#light"));
        Assert.Equal("signals", SampleProgramCatalog.PreviewKind("features/animation/README.md#fade"));
        Assert.Equal("signals", SampleProgramCatalog.PreviewKind("features/ui/headless.md#hit-test"));
        Assert.Null(SampleProgramCatalog.PreviewKind("features/ui/layout.md#workflow"));
        foreach (string chart in new[] { "first-line", "gaps-and-order", "shared-dashboard", "viewport-navigation" })
        {
            Assert.Contains("features/ui/charts/line-chart.md#" + chart, ids);
        }

        foreach (string chart in new[] { "try-line-chart", "axes-and-legend", "inspect-point" })
        {
            string id = "features/ui/components/line-chart.md#" + chart;
            Assert.Contains(id, ids);
            Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind(id));
        }

        foreach (string component in new[] { "scatter-chart", "chart-scale", "line-plot", "scatter-plot", "chart-legend" })
        {
            string id = $"features/ui/components/{component}.md#look-{component}";
            Assert.Contains(id, ids);
            Assert.Equal("drawing2d", SampleProgramCatalog.PreviewKind(id));
        }

        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("features/ui/data-grid.md#workflow", ids);
        Assert.Contains("features/maps/browser.md#workflow", ids);
        Assert.Contains("features/signals/README.md#counter", ids);
    }

    /// <summary>Malformed and unknown selections fail rather than executing an arbitrary example.</summary>
    /// <param name="arguments">The invalid command-line arguments.</param>
    /// <returns>The asynchronous test execution.</returns>
    [Theory]
    [InlineData]
    [InlineData("--id")]
    [InlineData("--id", "unknown")]
    [InlineData("--sample", "features/mathematics/README.md#public-api")]
    public async Task InvalidSelectionFailsAsync(params string[] arguments)
    {
        (int code, _, string error) = await RunAsync(arguments);
        Assert.Equal(1, code);
        Assert.Contains("Usage:", error, StringComparison.Ordinal);
    }

    /// <summary>The documented body executes via its stable identity in a normal managed process.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task NativeDocumentRunsByIdAsync()
    {
        (int code, _, string error) = await RunAsync("--id", "features/mathematics/README.md#public-api");
        Assert.Empty(error);
        Assert.Equal(0, code);
    }

    /// <summary>Browser-only examples cannot report a false successful headless verification.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task BrowserOnlyVerificationFailsAsync()
    {
        (int code, _, string error) = await RunAsync("--id", "features/maps/browser.md#workflow", "--verify");
        Assert.Equal(1, code);
        Assert.Contains("must run in Browser", error, StringComparison.Ordinal);
    }
}

using System.Net;
using System.Text.RegularExpressions;
using Lumyte.Documentation.Site;
using Xunit;

namespace Lumyte.Documentation.Tests.Site;

/// <summary>Verifies .NET site rendering, code preservation and host embedding.</summary>
public sealed partial class SiteBuilderTests
{
    /// <summary>Links target published routes or exact source commits, not the current default branch.</summary>
    [Fact]
    public void LinksAreRewrittenWithoutChangingCode()
    {
        string root = RepositoryRoot;
        Assert.Equal("/guides/signals/overview/", SiteBuilder.RewriteLink("features/signals/README.md", "docs/README.md", root, Commit));
        Assert.Equal("https://github.com/ikihiki/Lumyte/blob/" + Commit + "/src/Core/Lumyte.Signals/README.md#api", SiteBuilder.RewriteLink("../../../src/Core/Lumyte.Signals/README.md#api", "docs/features/signals/README.md", root, Commit));
        const string Source = "// [Signals](features/signals/README.md)\nvar text = \"<script> & \\\"quoted\\\"\";";
        string html = Render("# Example\n```csharp\n" + Source + "\n```", "docs/README.md", root, Commit);
        string code = Regex.Match(html, "<code[^>]*>(.*?)</code>", RegexOptions.Singleline).Groups[1].Value;
        string decoded = WebUtility.HtmlDecode(Regex.Replace(code, "<[^>]+>", string.Empty));
        Assert.Equal(Source, decoded.TrimEnd('\n', '\r'));
    }

    /// <summary>Feature links are discovered from an explicit fixture, not the process working directory.</summary>
    [Fact]
    public void ChartLinksUseDiscoveredPages()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-chart-links-" + Guid.NewGuid().ToString("N"));
        string directory = Path.Combine(root, "docs/features/ui/charts");
        try
        {
            Directory.CreateDirectory(directory);
            string page = Path.Combine(directory, "line-chart.md");
            File.WriteAllText(page, "# Chart");
            Assert.Equal("/guides/ui/charts/line-chart/", SiteBuilder.RewriteLink("features/ui/charts/line-chart.md", "docs/README.md", root, Commit));
            File.Delete(page);
            Assert.Equal("https://github.com/ikihiki/Lumyte/blob/" + Commit + "/docs/features/ui/charts/line-chart.md", SiteBuilder.RewriteLink("features/ui/charts/line-chart.md", "docs/README.md", root, Commit));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Unknown raw HTML is never trusted, while drawing markers produce fixed host URLs.</summary>
    [Fact]
    public void OnlyDrawingMarkersEmbedHosts()
    {
        const string Document = "# Shapes\n<script>alert(1)</script>\n\n<img src=x onerror=alert(1)>\n\n<!-- lumyte:example id=rectangle kind=drawing2d -->\n```csharp\n// code\n```";
        string html = Render(Document, "docs/features/graphics/drawing2d/shapes.md", Path.GetFullPath("."), Commit);
        Assert.DoesNotContain("<script>alert", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains("features%2Fgraphics%2Fdrawing2d%2Fshapes.md%23rectangle", html, StringComparison.Ordinal);
        Assert.Contains("data-example-src", html, StringComparison.Ordinal);
        Assert.DoesNotContain("lumyte:example", html, StringComparison.Ordinal);
    }

    /// <summary>Only actual HTML nodes are removed; code fences remain byte-for-byte intact.</summary>
    [Fact]
    public void PreparesDocfxMarkdownWithoutRewritingFencedExamples()
    {
        const string Code = "```csharp\n// [Signals](features/signals/README.md)\nvar text = \"<script>\";\n```";
        string result = SiteBuilder.PrepareMarkdown(
            "# Home\n\n[Signals](features/signals/README.md)\n\n<script>alert(1)</script>\n\n" + Code,
            "docs/README.md",
            RepositoryRoot,
            Commit);
        Assert.Contains(Code, result, StringComparison.Ordinal);
        Assert.Contains("[Signals](/guides/signals/overview/)", result, StringComparison.Ordinal);
        Assert.DoesNotContain("alert(1)", result, StringComparison.Ordinal);
    }

    /// <summary>Generated HTML must not swallow the following fences or treat C# generics as HTML.</summary>
    /// <param name="newline">Source document line ending.</param>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void DrawingEmbedKeepsCodeAndVerificationAsSeparateBlocks(string newline)
    {
        const string Code = "SRgba<float> color = SRgba<float>.Blue;";
        const string Verify = "if (color != SRgba<float>.Blue) throw new Exception();";
        string markdown = string.Join(newline, new[]
        {
            "# Shapes", string.Empty,
            "<!-- lumyte:example id=rectangle kind=drawing2d -->",
            "```csharp", Code, "```", string.Empty,
            "### 操作と期待結果", string.Empty,
            "<!-- lumyte:verify -->", "```csharp", Verify, "```",
        });
        string html = Render(markdown, "docs/features/graphics/drawing2d/shapes.md", Path.GetFullPath("."), Commit);
        MatchCollection blocks = Regex.Matches(html, "<pre><code class=\"language-csharp\">(.*?)</code></pre>", RegexOptions.Singleline);
        Assert.Equal(2, blocks.Count);
        Assert.Equal(Code, WebUtility.HtmlDecode(blocks[0].Groups[1].Value).TrimEnd('\r', '\n'));
        Assert.Equal(Verify, WebUtility.HtmlDecode(blocks[1].Groups[1].Value).TrimEnd('\r', '\n'));
        Assert.Contains("<details class=\"example-verification\"><summary>検証コード</summary>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<details open", html, StringComparison.Ordinal);
        Assert.Contains("</details>", html, StringComparison.Ordinal);
        Assert.Contains("<h3", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<float>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("```", html, StringComparison.Ordinal);
    }

    /// <summary>Signal examples use their own Wasm host without a WebGPU requirement.</summary>
    [Fact]
    public void SignalMarkersUseTheGraphicsIndependentHost()
    {
        const string Document = "<!-- lumyte:example id=counter kind=signals -->\n```csharp\nreturn null;\n```";
        string html = Render(Document, "docs/features/signals/getting-started.md", Path.GetFullPath("."), Commit);
        Assert.Contains("/signals-preview/index.html?example=features%2Fsignals%2Fgetting-started.md%23counter", html, StringComparison.Ordinal);
        Assert.Contains("WebGPUは不要", html, StringComparison.Ordinal);
        Assert.Contains("language-csharp", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/interactive/", html, StringComparison.Ordinal);
    }

    /// <summary>Invalid SHA and repository-escaping links fail generation rather than emitting bad links.</summary>
    [Fact]
    public void InvalidInputsFail()
    {
        Assert.Throws<ArgumentException>(() => Render(string.Empty, "docs/README.md", Path.GetFullPath("."), "main"));
        Assert.Throws<InvalidDataException>(() => SiteBuilder.RewriteLink("../../secret", "docs/README.md", Path.GetFullPath("."), Commit));
    }

    /// <summary>Guide hierarchy covers discovered categories and keeps legacy URLs out of search.</summary>
    [Fact]
    public void NavigationGroupsPagesAndPreservesOldUrls()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-navigation-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "guides"));
            File.WriteAllText(Path.Combine(root, "guides/index.md"), "# Guides\n");
            var pages = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["docs/features/ui/layout.md"] = "guides/ui/layout/index.html",
                ["docs/features/signals/README.md"] = "guides/signals/overview/index.html",
                ["docs/features/signals/values.md"] = "guides/signals/values/index.html",
                ["docs/features/new-feature/example.md"] = "guides/new-feature/example/index.html",
                ["docs/features/ui/functions.md"] = "guides/ui/function-components/index.html",
            };
            var titles = pages.ToDictionary(p => p.Key, p => Path.GetFileNameWithoutExtension(p.Key), StringComparer.Ordinal);
            SiteNavigation.Write(root, pages, titles);
            string toc = File.ReadAllText(Path.Combine(root, "guides/toc.yml"));
            Assert.True(toc.IndexOf("signals/", StringComparison.Ordinal) < toc.IndexOf("ui/", StringComparison.Ordinal));
            Assert.Contains("new-feature/", toc, StringComparison.Ordinal);
            Assert.Contains("layout/index.md", File.ReadAllText(Path.Combine(root, "guides/ui/toc.yml")), StringComparison.Ordinal);
            Assert.DoesNotContain("values/index.md", File.ReadAllText(Path.Combine(root, "guides/signals/toc.yml")), StringComparison.Ordinal);
            Assert.Contains("example/index.md", File.ReadAllText(Path.Combine(root, "guides/new-feature/index.md")), StringComparison.Ordinal);
            SiteNavigation.WriteLegacyPages(root, pages);
            string moved = File.ReadAllText(Path.Combine(root, "features/signals/index.html"));
            Assert.Contains("/guides/signals/overview/", moved, StringComparison.Ordinal);
            Assert.DoesNotContain("<script>", moved, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(root, "features/ui/function-components/index.html")));
            string script = File.ReadAllText(Path.Combine(root, "legacy-navigation.js"));
            Assert.Contains("location.search + location.hash", script, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Each known document produces a static page; stale output is not published.</summary>
    [Fact]
    public void BuildsPagesAndRequiresTheActualPublishedHost()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-site-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "docs/features/signals"));
            Directory.CreateDirectory(Path.Combine(root, "docs/features/graphics/drawing2d"));
            Directory.CreateDirectory(Path.Combine(root, "docs/features/ui/charts"));
            File.WriteAllText(Path.Combine(root, "docs/features/ui/charts/line-chart.md"), "# Charts");
            File.WriteAllText(Path.Combine(root, "docs/README.md"), "# Home");
            File.WriteAllText(Path.Combine(root, "docs/features/signals/README.md"), "# Signals");
            foreach (string page in new[] { "getting-started", "values", "computed", "effects", "batching" })
            {
                File.WriteAllText(Path.Combine(root, "docs/features/signals", page + ".md"), "# " + page);
            }

            foreach (string hub in new[] { "guides", "development", "design", "samples" })
            {
                File.WriteAllText(Path.Combine(root, "docs", hub + ".md"), "# " + hub);
            }

            string shapes = Path.Combine(root, "docs/features/graphics/drawing2d/shapes.md");
            File.WriteAllText(shapes, "# Shapes");
            SiteBuilder.Build(root, Commit);
            string output = Path.Combine(root, "artifacts/documentation-site");
            Assert.True(File.Exists(Path.Combine(output, "guides/signals/overview/index.html")));
            Assert.True(File.Exists(Path.Combine(output, "guides/ui/charts/line-chart/index.html")));
            Assert.True(File.Exists(Path.Combine(output, "public/docfx.min.js")));
            Assert.True(File.Exists(Path.Combine(output, "index.json")));
            string html = File.ReadAllText(Path.Combine(output, "guides/signals/overview/index.html"));
            Assert.Contains("id=\"toc\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"search-query\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
            Assert.Contains("theme-", html, StringComparison.Ordinal);
            string browser = Path.Combine(root, "browser");
            Directory.CreateDirectory(Path.Combine(browser, "_framework"));
            File.WriteAllText(Path.Combine(browser, "index.html"), "<!doctype html><title>Example</title>");
            File.WriteAllText(Path.Combine(browser, "_framework/dotnet.js"), "export {};");
            File.WriteAllText(Path.Combine(browser, "THIRD-PARTY-NOTICES.md"), "Copyright example <script>not executable</script>");
            File.WriteAllBytes(Path.Combine(browser, "THIRD-PARTY-NOTICES.md.gz"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(browser, "THIRD-PARTY-NOTICES.md.br"), [1, 2, 3]);
            File.WriteAllText(Path.Combine(output, "stale.html"), "stale");
            SiteBuilder.Build(root, Commit, browser);
            string notice = Path.Combine(output, "interactive/THIRD-PARTY-NOTICES.md.html");
            Assert.True(File.Exists(notice));
            Assert.False(File.Exists(Path.Combine(output, "interactive/THIRD-PARTY-NOTICES.md")));
            Assert.False(File.Exists(Path.Combine(output, "interactive/THIRD-PARTY-NOTICES.md.gz")));
            Assert.False(File.Exists(Path.Combine(output, "interactive/THIRD-PARTY-NOTICES.md.br")));
            Assert.Contains("&lt;script&gt;not executable&lt;/script&gt;", File.ReadAllText(notice), StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(output, "stale.html")));
            File.WriteAllText(shapes, "<!-- lumyte:example id=rectangle kind=drawing2d -->");
            Assert.Throws<InvalidDataException>(() => SiteBuilder.Build(root, Commit));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

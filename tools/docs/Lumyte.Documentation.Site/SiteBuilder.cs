using System.Net;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Renderers.Html.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Lumyte.Documentation.Site;

/// <summary>Builds static Markdown pages and embeds independent .NET browser hosts.</summary>
public static class SiteBuilder
{
    private static readonly IReadOnlyDictionary<string, string> _pages = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["docs/README.md"] = "index.html",
        ["docs/features/signals/README.md"] = "features/signals/index.html",
        ["docs/features/graphics/drawing2d/shapes.md"] = "features/graphics/drawing2d/shapes/index.html",
    };

    private static readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder().UseAutoIdentifiers(AutoIdentifierOptions.GitHub).UsePipeTables().Build();

    /// <summary>Generates the three documentation pages and copies a published browser application.</summary>
    /// <param name="root">Repository root.</param>
    /// <param name="commit">Full source SHA.</param>
    /// <param name="browserRoot">Published browser wwwroot, when drawing examples exist.</param>
    public static void Build(string root, string commit, string? browserRoot = null)
    {
        ValidateCommit(commit);
        string output = Path.Combine(root, "artifacts", "documentation-site");
        if (Directory.Exists(output))
        {
            if ((File.GetAttributes(output) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Output must not be a symbolic link.");
            }

            Directory.Delete(output, true);
        }

        Directory.CreateDirectory(output);
        foreach (KeyValuePair<string, string> page in _pages)
        {
            string markdown = File.ReadAllText(Path.Combine(root, page.Key));
            if (markdown.Contains("kind=drawing2d", StringComparison.Ordinal) && browserRoot is null)
            {
                throw new InvalidDataException("Interactive examples require --browser-root with a published .NET Browser host.");
            }

            string target = Path.Combine(output, page.Value);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, Render(markdown, page.Key, root, commit));
        }

        File.WriteAllText(Path.Combine(output, "site.css"), Assets.Css);
        File.WriteAllText(Path.Combine(output, "examples.js"), Assets.Examples);
        if (browserRoot is not null)
        {
            if (!File.Exists(Path.Combine(browserRoot, "index.html")) || !File.Exists(Path.Combine(browserRoot, "_framework", "dotnet.js")))
            {
                throw new InvalidDataException("Browser root is not a published .NET application.");
            }

            CopyTree(browserRoot, Path.Combine(output, "interactive"));
        }
    }

    /// <summary>Renders one page without interpreting raw HTML or changing fenced C# text.</summary>
    /// <param name="markdown">Original Markdown.</param>
    /// <param name="source">Repository-relative document path.</param>
    /// <param name="root">Repository root.</param>
    /// <param name="commit">Full source SHA.</param>
    /// <returns>The complete HTML page.</returns>
    public static string Render(string markdown, string source, string root, string commit)
    {
        ValidateCommit(commit);
        MarkdownDocument document = Markdown.Parse(markdown, _pipeline);
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (!link.IsImage && link.Url is not null)
            {
                link.Url = RewriteLink(link.Url, source, root, commit);
            }
        }

        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        _pipeline.Setup(renderer);
        renderer.ObjectRenderers.Replace<HtmlBlockRenderer>(new ExampleHtmlRenderer(source));
        renderer.ObjectRenderers.Replace<HtmlInlineRenderer>(new IgnoreHtmlRenderer());
        renderer.ObjectRenderers.Replace<CodeBlockRenderer>(new HighlightRenderer());
        renderer.Render(document);
        string title = document.Descendants<HeadingBlock>().FirstOrDefault()?.Inline?.FirstChild?.ToString() ?? "Lumyte Docs";
        return "<!doctype html><html lang=\"ja\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>"
            + WebUtility.HtmlEncode(title) + " · Lumyte Docs</title><link rel=\"stylesheet\" href=\"/site.css\"><script type=\"module\" src=\"/examples.js\"></script></head><body>"
            + "<nav aria-label=\"ドキュメント\"><a href=\"/\">Lumyte Docs</a><a href=\"/features/signals/\">Signals</a><a href=\"/features/graphics/drawing2d/shapes/\">2D基本図形</a><a href=\"https://github.com/ikihiki/Lumyte/tree/" + commit + "\">GitHub</a></nav><main>"
            + writer + "</main><footer>Source: " + commit + "</footer></body></html>";
    }

    /// <summary>Rewrites documentation links, not source code, to published routes or commit-pinned GitHub.</summary>
    /// <param name="target">Markdown link target.</param>
    /// <param name="source">Source document path.</param>
    /// <param name="root">Repository root.</param>
    /// <param name="commit">Full source SHA.</param>
    /// <returns>The rewritten link.</returns>
    public static string RewriteLink(string target, string source, string root, string commit)
    {
        ValidateCommit(commit);
        if (target.StartsWith('#') || (Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) && uri.Scheme is "https" or "http" or "mailto"))
        {
            return target;
        }

        string[] parts = target.Split('#', 2);
        string path = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(source)!, Uri.UnescapeDataString(parts[0])));
        string key = Path.GetRelativePath(root, path).Replace('\\', '/');
        if (key == ".." || key.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(key))
        {
            throw new InvalidDataException("Link escapes repository.");
        }

        string suffix = parts.Length == 2 ? "#" + parts[1] : string.Empty;
        return _pages.TryGetValue(key, out string? destination)
            ? "/" + destination.Replace("index.html", string.Empty, StringComparison.Ordinal) + suffix
            : "https://github.com/ikihiki/Lumyte/blob/" + commit + "/" + key + suffix;
    }

    private static void ValidateCommit(string commit)
    {
        if (!Regex.IsMatch(commit, "^[a-f0-9]{40}$", RegexOptions.CultureInvariant))
        {
            throw new ArgumentException("A full source commit SHA is required.", nameof(commit));
        }
    }

    private static void CopyTree(string source, string target)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Browser assets must not contain symbolic links.");
        }

        Directory.CreateDirectory(target);
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Browser assets must not contain symbolic links.");
            }

            string destination = Path.Combine(target, Path.GetFileName(entry));
            if (Directory.Exists(entry))
            {
                CopyTree(entry, destination);
            }
            else
            {
                File.Copy(entry, destination);
            }
        }
    }

    private sealed class ExampleHtmlRenderer(string source) : HtmlObjectRenderer<HtmlBlock>
    {
        protected override void Write(HtmlRenderer renderer, HtmlBlock block)
        {
            Match marker = Regex.Match(block.Lines.ToString().Trim(), "^<!-- lumyte:example id=([a-z][a-z0-9-]*) kind=drawing2d -->$", RegexOptions.CultureInvariant);
            if (marker.Success)
            {
                string key = source.Substring("docs/".Length) + "#" + marker.Groups[1].Value;
                string url = "/interactive/index.html?example=" + Uri.EscapeDataString(key);
                renderer.Write("<section class=\"example\"><button type=\"button\" data-example-src=\"").WriteEscape(url)
                    .Write("\">実行</button><p>独立したC#／WebGPUの実行例です。WebGPU対応ブラウザーが必要です。</p></section>");
            }
        }
    }

    private sealed class IgnoreHtmlRenderer : HtmlObjectRenderer<HtmlInline>
    {
        protected override void Write(HtmlRenderer renderer, HtmlInline obj)
        {
        }
    }

    private sealed class HighlightRenderer : HtmlObjectRenderer<CodeBlock>
    {
        protected override void Write(HtmlRenderer renderer, CodeBlock block)
        {
            string code = block.Lines.ToString();
            string language = (block as FencedCodeBlock)?.Info ?? string.Empty;
            renderer.Write("<pre><code class=\"language-").WriteEscape(language).Write("\">");
            if (language == "csharp")
            {
                foreach (SyntaxToken token in SyntaxFactory.ParseTokens(code))
                {
                    renderer.WriteEscape(token.LeadingTrivia.ToFullString());
                    string kind = (SyntaxFacts.IsKeywordKind(token.Kind()) || SyntaxFacts.GetContextualKeywordKind(token.Text) != SyntaxKind.None) ? "keyword" : token.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.NumericLiteralToken ? "literal" : "token";
                    renderer.Write("<span class=\"").Write(kind).Write("\">").WriteEscape(token.Text).Write("</span>");
                    renderer.WriteEscape(token.TrailingTrivia.ToFullString());
                }
            }
            else
            {
                renderer.WriteEscape(code);
            }

            renderer.WriteLine("</code></pre>");
        }
    }
}

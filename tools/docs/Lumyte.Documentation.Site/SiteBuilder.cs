using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Lumyte.Documentation.Site;

/// <summary>Builds static Markdown pages and embeds independent .NET browser hosts.</summary>
public static class SiteBuilder
{
    private static readonly IReadOnlyDictionary<string, string> _pages = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["docs/README.md"] = "index.html",
        ["docs/features/signals/README.md"] = "features/signals/index.html",
        ["docs/features/signals/getting-started.md"] = "features/signals/getting-started/index.html",
        ["docs/features/signals/values.md"] = "features/signals/values/index.html",
        ["docs/features/signals/computed.md"] = "features/signals/computed/index.html",
        ["docs/features/signals/effects.md"] = "features/signals/effects/index.html",
        ["docs/features/signals/batching.md"] = "features/signals/batching/index.html",
        ["docs/features/graphics/drawing2d/shapes.md"] = "features/graphics/drawing2d/shapes/index.html",
    };

    private static readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder().UseAutoIdentifiers(AutoIdentifierOptions.GitHub).UsePipeTables().Build();

    /// <summary>Generates documentation pages and copies published browser applications.</summary>
    /// <param name="root">Repository root.</param>
    /// <param name="commit">Full source SHA.</param>
    /// <param name="browserRoot">Published browser wwwroot, when drawing examples exist.</param>
    /// <param name="signalsBrowserRoot">Published graphics-independent Signals host.</param>
    public static void Build(string root, string commit, string? browserRoot = null, string? signalsBrowserRoot = null)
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

        string staging = Path.Combine(root, "artifacts", "documentation-docfx");
        if (Directory.Exists(staging))
        {
            if ((File.GetAttributes(staging) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Staging must not be a symbolic link.");
            }

            Directory.Delete(staging, true);
        }

        Directory.CreateDirectory(staging);
        foreach (KeyValuePair<string, string> page in _pages)
        {
            string markdown = File.ReadAllText(Path.Combine(root, page.Key));
            if (markdown.Contains("kind=drawing2d", StringComparison.Ordinal) && browserRoot is null)
            {
                throw new InvalidDataException("Interactive examples require --browser-root with a published .NET Browser host.");
            }

            if (markdown.Contains("kind=signals", StringComparison.Ordinal) && signalsBrowserRoot is null)
            {
                throw new InvalidDataException("Signal examples require --signals-browser-root with a published .NET Signals host.");
            }

            string target = Path.Combine(staging, Path.ChangeExtension(page.Value, ".md"));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, PrepareMarkdown(markdown, page.Key, root, commit));
        }

        string toc = """
            - name: はじめに
              href: index.md
            - name: ガイド
              href: features/
            """;
        File.WriteAllText(Path.Combine(staging, "toc.yml"), toc);
        string featureToc = """
            - name: Signals
              href: signals/index.md
              items:
              - name: 最初のSignal
                href: signals/getting-started/index.md
              - name: 値と等価性
                href: signals/values/index.md
              - name: 派生値
                href: signals/computed/index.md
              - name: Effectと購読
                href: signals/effects/index.md
              - name: 更新をまとめる
                href: signals/batching/index.md
            - name: Graphics
              items:
              - name: 2D基本図形
                href: graphics/drawing2d/shapes/index.md
            """;
        Directory.CreateDirectory(Path.Combine(staging, "features"));
        File.WriteAllText(Path.Combine(staging, "features", "toc.yml"), featureToc);
        string template = Path.Combine(staging, "template", "public");
        Directory.CreateDirectory(template);
        File.WriteAllText(Path.Combine(template, "main.css"), Assets.Css);
        File.WriteAllText(Path.Combine(template, "main.js"), "import '/examples.js';\nexport default {};\n");
        File.WriteAllText(Path.Combine(staging, "docfx.json"), JsonSerializer.Serialize(new
        {
            build = new
            {
                content = new[] { new { files = new[] { "**/*.md", "**/toc.yml" }, exclude = new[] { "template/**" } } },
                dest = output,
                template = new[] { "default", "modern", "template" },
                globalMetadata = new
                {
                    _appName = "Lumyte Docs",
                    _appTitle = "Lumyte Docs",
                    _lang = "ja",
                    _enableSearch = true,
                    _disableContribution = true,
                    _appFooter = "Source: " + commit,
                },
            },
        }));
        string manifestDirectory = Path.Combine(staging, ".config");
        Directory.CreateDirectory(manifestDirectory);
        using (Stream stream = typeof(SiteBuilder).Assembly.GetManifestResourceStream("Lumyte.Docs.docfx-tools.json")!)
        using (FileStream file = File.Create(Path.Combine(manifestDirectory, "dotnet-tools.json")))
        {
            stream.CopyTo(file);
        }

        RunDotnet(staging, "tool", "restore", "--ignore-failed-sources");
        RunDotnet(staging, "tool", "run", "docfx", "--", "build", "docfx.json", "--warningsAsErrors");

        // Modern's early theme initializer is inline. Externalize it instead of relaxing CSP.
        foreach (string html in Directory.EnumerateFiles(output, "*.html", SearchOption.AllDirectories))
        {
            string content = File.ReadAllText(html);
            content = Regex.Replace(
                content,
                @"<script>(.*?)</script>",
                match =>
            {
                string script = match.Groups[1].Value;
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(script))).ToLowerInvariant();
                string name = "theme-" + hash + ".js";
                File.WriteAllText(Path.Combine(output, name), script);
                return "<script src=\"/" + name + "\"></script>";
            },
                RegexOptions.Singleline | RegexOptions.CultureInvariant);
            File.WriteAllText(html, content);
        }

        File.WriteAllText(Path.Combine(output, "examples.js"), Assets.Examples);
        File.Delete(Path.Combine(output, "xrefmap.yml"));

        // Debug maps are not needed for serving the documentation.
        foreach (string map in Directory.EnumerateFiles(output, "*.map", SearchOption.AllDirectories))
        {
            File.Delete(map);
        }

        if (browserRoot is not null)
        {
            if (!File.Exists(Path.Combine(browserRoot, "index.html")) || !File.Exists(Path.Combine(browserRoot, "_framework", "dotnet.js")))
            {
                throw new InvalidDataException("Browser root is not a published .NET application.");
            }

            CopyTree(browserRoot, Path.Combine(output, "interactive"));
        }

        if (signalsBrowserRoot is not null)
        {
            if (!File.Exists(Path.Combine(signalsBrowserRoot, "index.html")) || !File.Exists(Path.Combine(signalsBrowserRoot, "_framework", "dotnet.js")))
            {
                throw new InvalidDataException("Signals browser root is not a published .NET application.");
            }

            CopyTree(signalsBrowserRoot, Path.Combine(output, "signals-preview"));
        }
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

    /// <summary>Preserves Markdown fences while sanitizing HTML and resolving links for DocFX.</summary>
    /// <param name="markdown">Original document.</param>
    /// <param name="source">Repository-relative path.</param>
    /// <param name="root">Repository root.</param>
    /// <param name="commit">Source SHA.</param>
    /// <returns>DocFX-ready Markdown, never written back to the source.</returns>
    public static string PrepareMarkdown(string markdown, string source, string root, string commit)
    {
        ValidateCommit(commit);
        MarkdownDocument document = Markdown.Parse(markdown, _pipeline);
        var edits = new List<(int Start, int Length, string Value)>();
        foreach (HtmlBlock block in document.Descendants<HtmlBlock>())
        {
            using var writer = new StringWriter();
            var renderer = new HtmlRenderer(writer);
            new ExampleHtmlRenderer(source).Write(renderer, block);

            // An HTML section is a CommonMark type-6 block: only a blank line ends it.
            // Preserve block boundaries so the next fence is parsed as C#, not raw HTML.
            edits.Add((block.Span.Start, block.Span.Length, "\n\n" + writer + "\n\n"));

            if (block.Lines.ToString().Trim() == "<!-- lumyte:verify -->" && block.Parent is ContainerBlock parent)
            {
                int index = parent.IndexOf(block);
                if (index + 1 < parent.Count && parent[index + 1] is FencedCodeBlock verification)
                {
                    edits.Add((verification.Span.End + 1, 0, "\n\n</details>\n\n"));
                }
            }
        }

        foreach (HtmlInline inline in document.Descendants<HtmlInline>())
        {
            edits.Add((inline.Span.Start, inline.Span.Length, string.Empty));
        }

        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (!link.IsImage && link.Url is not null && link.UrlSpan.Length > 0)
            {
                edits.Add((link.UrlSpan.Start, link.UrlSpan.Length, RewriteLink(link.Url, source, root, commit)));
            }
        }

        foreach ((int Start, int Length, string Value) edit in edits.OrderByDescending(edit => edit.Start))
        {
            markdown = markdown.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Value);
        }

        return markdown;
    }

    private static void RunDotnet(string workingDirectory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = workingDirectory, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("DocFX command failed: dotnet " + string.Join(" ", arguments));
        }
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
            if (block.Lines.ToString().Trim() == "<!-- lumyte:verify -->" && block.Parent is ContainerBlock parent)
            {
                int index = parent.IndexOf(block);
                if (index + 1 < parent.Count && parent[index + 1] is FencedCodeBlock)
                {
                    renderer.Write("<details class=\"example-verification\"><summary>検証コード</summary>");
                }

                return;
            }

            Match marker = Regex.Match(block.Lines.ToString().Trim(), "^<!-- lumyte:example id=([a-z][a-z0-9-]*) kind=(drawing2d|signals) -->$", RegexOptions.CultureInvariant);
            if (marker.Success)
            {
                string key = source.Substring("docs/".Length) + "#" + marker.Groups[1].Value;
                bool signals = marker.Groups[2].Value == "signals";
                string url = (signals ? "/signals-preview/" : "/interactive/") + "index.html?example=" + Uri.EscapeDataString(key);
                string hint = signals ? "独立したC# Signalsの実行例です。WebGPUは不要です。" : "独立したC#／WebGPUの実行例です。WebGPU対応ブラウザーが必要です。";
                renderer.Write("<section class=\"example\" data-example-kind=\"").Write(signals ? "signals" : "drawing2d").Write("\"><button type=\"button\" data-example-src=\"").WriteEscape(url)
                    .Write("\">実行</button><p>").WriteEscape(hint).Write("</p></section>");
            }
        }
    }
}

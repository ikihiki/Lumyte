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

/// <summary>Builds static Markdown pages and embeds the .NET browser sample host.</summary>
public static class SiteBuilder
{
    private static readonly IReadOnlyDictionary<string, string> _pages = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["docs/README.md"] = "index.html",
        ["docs/guides.md"] = "guides/index.html",
        ["docs/development.md"] = "development/index.html",
        ["docs/design.md"] = "design/index.html",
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
        bool unifiedBrowser = browserRoot is not null && File.Exists(Path.Combine(browserRoot, "sample-host.json"));
        var pages = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> known in _pages)
        {
            pages.Add(known.Key, known.Value);
        }

        if (File.Exists(Path.Combine(root, "docs", "samples.md")))
        {
            pages.Add("docs/samples.md", "samples/index.html");
        }

        string features = Path.Combine(root, "docs", "features");
        if (Directory.Exists(features))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (string document in Directory.EnumerateFiles(features, "*.md", options))
            {
                string key = Path.GetRelativePath(root, document).Replace('\\', '/');
                pages[key] = PublishedRoute(key);
            }
        }

        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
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
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        var guideExamples = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> page in pages)
        {
            string input = Path.Combine(root, page.Key);
            if ((File.GetAttributes(input) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Documentation source must not be a symbolic link.");
            }

            string markdown = File.ReadAllText(input);
            titles[page.Key] = markdown.Split('\n').FirstOrDefault(line => line.StartsWith("# ", StringComparison.Ordinal))?.Substring(2).Trim() ?? Path.GetFileNameWithoutExtension(input);
            if (markdown.Contains("kind=drawing2d", StringComparison.Ordinal) && browserRoot is null)
            {
                throw new InvalidDataException("Interactive examples require --browser-root with a published .NET Browser host.");
            }

            if (markdown.Contains("kind=signals", StringComparison.Ordinal) && signalsBrowserRoot is null && !unifiedBrowser)
            {
                throw new InvalidDataException("Signal examples require --signals-browser-root with a published .NET Signals host.");
            }

            // Move only the published section. Keep the Markdown path used by
            // the compiler, standalone links and existing Runner example IDs.
            if (page.Key.StartsWith("docs/features/ui/components/", StringComparison.Ordinal))
            {
                HtmlBlock? split = Markdown.Parse(markdown, _pipeline).OfType<HtmlBlock>()
                    .SingleOrDefault(block => block.Lines.ToString().Trim() == "<!-- docs:guide-examples -->");
                if (split is not null)
                {
                    guideExamples.Add(
                        Path.GetFileNameWithoutExtension(page.Key),
                        PrepareMarkdown(markdown[(split.Span.End + 1)..], page.Key, root, commit, unifiedBrowser));
                    markdown = markdown[..split.Span.Start];
                }
            }

            sources.Add(page.Key, markdown);
        }

        foreach (KeyValuePair<string, string> page in pages)
        {
            string target = Path.Combine(staging, Path.ChangeExtension(page.Value, ".md"));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, PreparePage(sources[page.Key], page.Key, root, commit, unifiedBrowser, guideExamples));
        }

        if (guideExamples.Count != 0)
        {
            throw new InvalidDataException("Unpublished component examples: " + string.Join(", ", guideExamples.Keys));
        }

        SiteNavigation.Write(staging, pages, titles);
        string template = Path.Combine(staging, "template", "public");
        Directory.CreateDirectory(template);
        File.WriteAllText(Path.Combine(template, "main.css"), Assets.Css);
        File.WriteAllText(Path.Combine(template, "main.js"), "import '/examples.js';\nimport '/catalog.js';\nexport default {};\n");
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
            string content = Assets.Localize(File.ReadAllText(html));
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
            if (content.Contains("data-example-kind=\"drawing2d\"", StringComparison.Ordinal))
            {
                // Browser verification fills this optional per-page asset from
                // actual canvas frames. A dotnet-only build still runs as-is.
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(html)!, "previews.json"), "{}");
            }

            if (content.Contains("<h2 id=\"playground\">", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(html)!, "controls.json"), "{}");
            }
        }

        SiteNavigation.WriteLegacyPages(output, pages);

        File.WriteAllText(Path.Combine(output, "examples.js"), Assets.Examples);
        File.WriteAllText(Path.Combine(output, "catalog.js"), Assets.Catalog);
        File.WriteAllText(Path.Combine(output, "playground.js"), Assets.Playground);
        Assets.WritePlaygroundModules(output);
        File.WriteAllText(Path.Combine(output, "logo.svg"), Assets.Logo);

        // Keep the modern theme's search controls and pagination, replace its tokenizer and ranking.
        File.WriteAllText(Path.Combine(output, "public", "search-worker.min.js"), Assets.Search);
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

        if (signalsBrowserRoot is not null && !unifiedBrowser)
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

        // Source links remain usable on GitHub. Only published Runner entry pages are executable.
        const string Runner = "samples/Lumyte.Documentation.Runner/wwwroot/";
        string[] app = target.Split('?', 2);
        if (app[0].EndsWith("/index.html", StringComparison.Ordinal))
        {
            string entry = Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(source)!, app[0]))).Replace('\\', '/');
            if (entry.StartsWith(Runner, StringComparison.Ordinal) && File.Exists(Path.Combine(root, entry))
                && Regex.IsMatch(entry[Runner.Length..], "^[a-z-]+/[a-z-]+/index[.]html$", RegexOptions.CultureInvariant)
                && (app.Length == 1 || app[1] is "popups" or "sequential" or "same-content"
                    || (app[1] == "settings" && entry == Runner + "ui/application-browser/index.html")))
            {
                return "/interactive/" + entry[Runner.Length..] + (app.Length == 2 ? "?" + app[1] : string.Empty);
            }
        }

        string[] parts = target.Split('#', 2);
        string path = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(source)!, Uri.UnescapeDataString(parts[0])));
        string key = Path.GetRelativePath(root, path).Replace('\\', '/');
        if (key == ".." || key.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(key))
        {
            throw new InvalidDataException("Link escapes repository.");
        }

        string suffix = parts.Length == 2 ? "#" + parts[1] : string.Empty;
        if (key == "docs/samples.md" && File.Exists(path))
        {
            return "/samples/" + suffix;
        }

        if (_pages.TryGetValue(key, out string? destination))
        {
            return "/" + destination.Replace("index.html", string.Empty, StringComparison.Ordinal) + suffix;
        }

        return key.StartsWith("docs/features/", StringComparison.Ordinal) && key.EndsWith(".md", StringComparison.Ordinal) && File.Exists(path)
            ? "/" + PublishedRoute(key).Replace("index.html", string.Empty, StringComparison.Ordinal) + suffix
            : "https://github.com/ikihiki/Lumyte/" + (Directory.Exists(path) ? "tree/" : "blob/") + commit + "/" + key + suffix;
    }

    /// <summary>Preserves Markdown fences while sanitizing HTML and resolving links for DocFX.</summary>
    /// <param name="markdown">Original document.</param>
    /// <param name="source">Repository-relative path.</param>
    /// <param name="root">Repository root.</param>
    /// <param name="commit">Source SHA.</param>
    /// <param name="unifiedBrowser">Whether interactive kinds share one published runtime.</param>
    /// <returns>DocFX-ready Markdown, never written back to the source.</returns>
    public static string PrepareMarkdown(string markdown, string source, string root, string commit, bool unifiedBrowser = false) =>
        PreparePage(markdown, source, root, commit, unifiedBrowser, new(StringComparer.Ordinal));

    private static string PreparePage(string markdown, string source, string root, string commit, bool unifiedBrowser, Dictionary<string, string> guideExamples)
    {
        ValidateCommit(commit);
        MarkdownDocument document = Markdown.Parse(markdown, _pipeline);
        var edits = new List<(int Start, int Length, string Value)>();

        // Share the Playground's C# fence with the runner. Examples under other
        // headings (comparison rows, guided exercises) still get their own card.
        bool component = source.StartsWith("docs/features/ui/components/", StringComparison.Ordinal);
        bool drawing = source.StartsWith("docs/features/graphics/drawing2d/", StringComparison.Ordinal) || source == "docs/features/ui/map-view.md";
        HeadingBlock? playground = document.OfType<HeadingBlock>().FirstOrDefault(h => h.Level == 2
            && h.Inline?.FirstChild is LiteralInline { NextSibling: null } title && title.Content.ToString() == "Playground");
        string? disclosure = null;
        foreach (HtmlBlock block in document.Descendants<HtmlBlock>())
        {
            // Only these authoring markers can emit disclosures. Raw HTML remains excluded.
            string marker = block.Lines.ToString().Trim();
            if (marker is "<!-- docs:hint -->" or "<!-- docs:answer -->" or "<!-- docs:source -->" or "<!-- docs:end -->")
            {
                disclosure = (disclosure, marker) switch
                {
                    (null, "<!-- docs:hint -->") => "hint",
                    ("hint", "<!-- docs:answer -->") => "answer",
                    (null, "<!-- docs:source -->") => "source",
                    ("answer" or "source", "<!-- docs:end -->") => null,
                    _ => throw new InvalidDataException("Unexpected disclosure marker in " + source),
                };
                string html = marker switch
                {
                    "<!-- docs:hint -->" => "<details class=\"lesson-hint\"><summary>ヒントを見る</summary>",
                    "<!-- docs:answer -->" => "</details>\n\n<details class=\"lesson-answer\"><summary>解答例を開く</summary>",
                    "<!-- docs:source -->" => "<details class=\"lesson-source\"><summary>C# の定義をすべて表示</summary>",
                    _ => "</details>",
                };
                edits.Add((block.Span.Start, block.Span.Length, "\n\n" + html + "\n\n"));
                continue;
            }

            Match include = Regex.Match(block.Lines.ToString().Trim(), "^<!-- docs:from-component ([a-z-]+) -->$", RegexOptions.CultureInvariant);
            if (include.Success)
            {
                if (!guideExamples.Remove(include.Groups[1].Value, out string? section))
                {
                    throw new InvalidDataException("Missing or duplicate component examples in " + source);
                }

                edits.Add((block.Span.Start, block.Span.Length, "\n\n" + section + "\n\n"));
                continue;
            }

            if ((component || drawing) && playground is not null
                && block.Span.Start > playground.Span.End
                && !document.OfType<HeadingBlock>().Any(h => h.Level <= 2 && h.Span.Start > playground.Span.End && h.Span.Start < block.Span.Start)
                && Regex.Match(marker, "^<!-- lumyte:example id=([a-z][a-z0-9-]*) kind=drawing2d -->$", RegexOptions.CultureInvariant) is { Success: true } story)
            {
                string id = story.Groups[1].Value;
                string key = System.Net.WebUtility.HtmlEncode(source.Substring("docs/".Length) + "#" + id);
                string section = component
                    ? $"<section class=\"component-story\" id=\"example-{id}\">"
                    : $"<section class=\"drawing-story\" id=\"example-{id}\" data-drawing-key=\"{key}\">";
                if (block.Parent is not ContainerBlock container || container.ElementAtOrDefault(container.IndexOf(block) + 1) is not FencedCodeBlock code)
                {
                    throw new InvalidDataException("Expected a C# fence for the Playground: " + source);
                }

                edits.Add((block.Span.Start, block.Span.Length, "\n\n" + section + "\n\n"));
                edits.Add((code.Span.End + 1, 0, "\n\n</section>\n\n"));
                playground = null;
                continue;
            }

            using var writer = new StringWriter();
            var renderer = new HtmlRenderer(writer);
            new ExampleHtmlRenderer(source, unifiedBrowser).Write(renderer, block);

            // An HTML section is a CommonMark type-6 block: only a blank line ends it.
            // Preserve block boundaries so the next fence is parsed as C#, not raw HTML.
            edits.Add((block.Span.Start, block.Span.Length, "\n\n" + writer + "\n\n"));

            if (block.Lines.ToString().Trim() is "<!-- lumyte:verify -->" or "<!-- lumyte:arguments -->" && block.Parent is ContainerBlock parent)
            {
                int index = parent.IndexOf(block);
                if (index + 1 < parent.Count && parent[index + 1] is FencedCodeBlock verification)
                {
                    edits.Add((verification.Span.End + 1, 0, "\n\n</details>\n\n"));
                }
            }
        }

        if (disclosure is not null)
        {
            throw new InvalidDataException("Unclosed disclosure in " + source);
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

        // Fold the final local appendix, never text that merely looks like a heading in a code fence.
        HeadingBlock? appendix = document.OfType<HeadingBlock>().FirstOrDefault(heading =>
            heading.Level == 2 && heading.Inline?.FirstChild is LiteralInline { NextSibling: null } title
            && title.Content.ToString() == "手元での実行と検証");
        if (appendix is not null)
        {
            edits.Add((appendix.Span.End + 1, 0, "\n\n<details class=\"example-verification\" id=\"local-example\"><summary>起動手順とソース一式を開く</summary>\n\n"));
            markdown += "\n\n</details>\n";
        }

        foreach ((int Start, int Length, string Value) edit in edits.OrderByDescending(edit => edit.Start))
        {
            markdown = markdown.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Value);
        }

        return markdown;
    }

    private static string PublishedRoute(string source)
    {
        string relative = source.Substring("docs/".Length);

        // The static publisher reserves "functions" for server-side code.
        if (relative == "features/ui/functions.md")
        {
            return "guides/ui/function-components/index.html";
        }

        if (relative.StartsWith("features/", StringComparison.Ordinal))
        {
            relative = "guides/" + relative.Substring("features/".Length);
        }

        return relative.EndsWith("/README.md", StringComparison.Ordinal)
            ? relative.Substring(0, relative.Length - "README.md".Length) + "overview/index.html"
            : relative == "README.md" ? "index.html" : relative.Substring(0, relative.Length - ".md".Length) + "/index.html";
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
            else if (Path.GetExtension(entry) is ".txt" or ".md")
            {
                // Retain all license text while matching the trusted publisher's
                // existing HTML-only document policy (also used for PR previews).
                string title = System.Net.WebUtility.HtmlEncode(Path.GetFileName(entry));
                string text = System.Net.WebUtility.HtmlEncode(File.ReadAllText(entry));
                string html = "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>" + title
                    + "</title><main><h1>" + title + "</h1><pre>" + text + "</pre></main></html>";
                File.WriteAllText(destination + ".html", html);
            }
            else if ((Path.GetExtension(entry) is ".gz" or ".br")
                && (Path.GetExtension(Path.ChangeExtension(entry, null)) is ".txt" or ".md")
                && File.Exists(Path.ChangeExtension(entry, null)))
            {
                // The uncompressed notice is retained as escaped HTML above;
                // its optional precompressed original must not bypass that policy.
                continue;
            }
            else
            {
                File.Copy(entry, destination);
            }
        }
    }

    private sealed class ExampleHtmlRenderer(string source, bool unifiedBrowser) : HtmlObjectRenderer<HtmlBlock>
    {
        protected override void Write(HtmlRenderer renderer, HtmlBlock block)
        {
            if (block.Lines.ToString().Trim() is "<!-- lumyte:verify -->" or "<!-- lumyte:arguments -->" && block.Parent is ContainerBlock parent)
            {
                int index = parent.IndexOf(block);
                if (index + 1 < parent.Count && parent[index + 1] is FencedCodeBlock)
                {
                    renderer.Write(block.Lines.ToString().Trim() == "<!-- lumyte:arguments -->" ? "<details class=\"example-verification\"><summary>検証用入力</summary>" : "<details class=\"example-verification\"><summary>検証コード</summary>");
                }

                return;
            }

            Match marker = Regex.Match(block.Lines.ToString().Trim(), "^<!-- lumyte:example id=([a-z][a-z0-9-]*) kind=(drawing2d|signals) -->$", RegexOptions.CultureInvariant);
            if (marker.Success)
            {
                string key = source.Substring("docs/".Length) + "#" + marker.Groups[1].Value;
                bool signals = marker.Groups[2].Value == "signals";
                string url = (signals && !unifiedBrowser ? "/signals-preview/" : "/interactive/") + "index.html?example=" + Uri.EscapeDataString(key) + "&kind=" + marker.Groups[2].Value;
                string hint = signals ? "独立したC#の実行例です。WebGPUは不要です。"
                    : key.StartsWith("features/animation/", StringComparison.Ordinal) ? "「実行」でプレイヤーを開き、「再生」で動かします。タッチ端末やWebGPUが使えない環境ではSVGで表示します。"
                    : "独立したC#／WebGPUの実行例です。WebGPU対応ブラウザーが必要です。";
                renderer.Write("<section class=\"example\" id=\"example-").Write(marker.Groups[1].Value).Write("\" data-example-kind=\"").Write(signals ? "signals" : "drawing2d").Write("\"><button type=\"button\" data-example-src=\"").WriteEscape(url)
                    .Write("\">実行</button><p>").WriteEscape(hint).Write("</p></section>");
            }
        }
    }
}

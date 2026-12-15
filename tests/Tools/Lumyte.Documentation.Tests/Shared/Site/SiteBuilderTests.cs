using Lumyte.Documentation.Site;

namespace Lumyte.Documentation.Tests.Site;

/// <summary>Verifies .NET site rendering, code preservation and host embedding.</summary>
public sealed partial class SiteBuilderTests
{
    private const string Commit = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static string Render(string markdown, string source, string root, string commit) =>
        Markdig.Markdown.ToHtml(SiteBuilder.PrepareMarkdown(markdown, source, root, commit));
}

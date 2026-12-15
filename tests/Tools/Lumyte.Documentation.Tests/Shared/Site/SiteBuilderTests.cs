using Lumyte.Documentation.Site;

namespace Lumyte.Documentation.Tests.Site;

/// <summary>Verifies .NET site rendering, code preservation and host embedding.</summary>
public sealed partial class SiteBuilderTests
{
    private const string Commit = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static string RepositoryRoot
    {
        get
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "docs/README.md")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new DirectoryNotFoundException("Repository documentation not found.");
        }
    }

    private static string Render(string markdown, string source, string root, string commit) =>
        Markdig.Markdown.ToHtml(SiteBuilder.PrepareMarkdown(markdown, source, root, commit));
}

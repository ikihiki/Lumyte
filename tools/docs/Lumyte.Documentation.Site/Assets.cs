namespace Lumyte.Documentation.Site;

internal static class Assets
{
    internal static string Css => Read("examples.css") + string.Concat(PlaygroundModules(".css").Select(Read));

    internal static string Examples => Read("examples.js");

    internal static string Search => Read("drawing-terms.js") + Read("animation-terms.js") + Read("input-terms.js") + Read("audio-terms.js") + Read("search-worker.js");

    internal static string Playground => Read("playground.js");

    internal static string Catalog => Read("drawing-terms.js") + Read("animation-terms.js") + Read("input-terms.js") + Read("audio-terms.js") + Read("catalog.js");

    internal static string Logo => Read("logo.svg");

    internal static string Localize(string html)
    {
        // These strings are read by modern before main.js is initialized.
        return html
            .Replace("content=\"In this article\"", "content=\"このページ\"", StringComparison.Ordinal)
            .Replace("content=\"Filter by title\"", "content=\"目次を絞り込む\"", StringComparison.Ordinal)
            .Replace("content=\"Previous\"", "content=\"前へ\"", StringComparison.Ordinal)
            .Replace("content=\"Next\"", "content=\"次へ\"", StringComparison.Ordinal)
            .Replace("content=\"Light\"", "content=\"ライト\"", StringComparison.Ordinal)
            .Replace("content=\"Dark\"", "content=\"ダーク\"", StringComparison.Ordinal)
            .Replace("content=\"Auto\"", "content=\"自動\"", StringComparison.Ordinal)
            .Replace("content=\"Change theme\"", "content=\"テーマを変更\"", StringComparison.Ordinal)
            .Replace("content=\"Copy\"", "content=\"コピー\"", StringComparison.Ordinal)
            .Replace("content=\"{count} results for &quot;{query}&quot;\"", "content=\"「{query}」の検索結果：{count} 件\"", StringComparison.Ordinal)
            .Replace("content=\"No results for &quot;{query}&quot;\"", "content=\"「{query}」に一致する文書はありません\"", StringComparison.Ordinal)
            .Replace(">Table of Contents<", ">目次<", StringComparison.Ordinal)
            .Replace("placeholder=\"Search\"", "placeholder=\"ドキュメントを検索\"", StringComparison.Ordinal)
            .Replace("aria-label=\"Search\"", "aria-label=\"ドキュメントを検索\"", StringComparison.Ordinal)
            .Replace("aria-label=\"Toggle navigation\"", "aria-label=\"メニューを開閉\"", StringComparison.Ordinal);
    }

    internal static void WritePlaygroundModules(string output)
    {
        foreach (string name in PlaygroundModules(".js"))
        {
            File.WriteAllText(Path.Combine(output, name), Read(name));
        }
    }

    private static IEnumerable<string> PlaygroundModules(string extension) => typeof(Assets).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("Lumyte.Docs.playground-", StringComparison.Ordinal) && name.EndsWith(extension, StringComparison.Ordinal))
        .OrderBy(name => name, StringComparer.Ordinal)
        .Select(name => name["Lumyte.Docs.".Length..]);

    private static string Read(string name)
    {
        using Stream stream = typeof(Assets).Assembly.GetManifestResourceStream("Lumyte.Docs." + name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

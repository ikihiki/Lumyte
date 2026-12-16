namespace Lumyte.Documentation.Site;

internal static class Assets
{
    internal static string Css => Read("examples.css");

    internal static string Examples => Read("examples.js");

    internal static string Search => Read("search-worker.js");

    internal static string Catalog => Read("catalog.js");

    private static string Read(string name)
    {
        using Stream stream = typeof(Assets).Assembly.GetManifestResourceStream("Lumyte.Docs." + name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

namespace Lumyte.Documentation.Site;

internal static class Assets
{
    internal const string Css = ".example{border:1px solid var(--bs-border-color);padding:1rem;border-radius:.5rem;margin-block:1rem}.example button{padding:.6rem 1.2rem;cursor:pointer}.example iframe{display:block;border:0;width:100%;height:300px;margin-top:1rem}";

    internal static string Examples
    {
        get
        {
            using Stream stream = typeof(Assets).Assembly.GetManifestResourceStream("Lumyte.Docs.examples.js")!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}

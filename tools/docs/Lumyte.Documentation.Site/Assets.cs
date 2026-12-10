namespace Lumyte.Documentation.Site;

internal static class Assets
{
    internal const string Css = "body{margin:0;background:#141821;color:#e2e8f0;font:16px/1.8 system-ui,sans-serif}nav{display:flex;flex-wrap:wrap;gap:1.5rem;padding:1rem 5%;border-bottom:1px solid #394050}main{max-width:960px;margin:auto;padding:2rem 1.5rem}a{color:#91c9ff}pre{overflow:auto;background:#0d1117;padding:1.2rem;border-radius:8px}code{font-family:ui-monospace,monospace}blockquote{margin:1rem 0;padding:.2rem 1rem;border-left:4px solid #91c9ff;background:#202b3d}h1,h2,h3{line-height:1.4;scroll-margin-top:1rem}footer{max-width:960px;margin:auto;padding:1.5rem;overflow-wrap:anywhere;color:#a1aec0}.keyword{color:#ff7b72}.literal{color:#a5d6ff}.example{border:1px solid #394050;padding:1rem;border-radius:8px}button{padding:.6rem 1.2rem;cursor:pointer}iframe{display:block;border:0;width:100%;height:300px;margin-top:1rem}";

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

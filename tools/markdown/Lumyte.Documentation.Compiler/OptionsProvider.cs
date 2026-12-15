using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

internal sealed class OptionsProvider : AnalyzerConfigOptionsProvider
{
    private static readonly AnalyzerConfigOptions _options = new Options();

    public override AnalyzerConfigOptions GlobalOptions => _options;

    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => _options;

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
        => textFile is Document { CatalogOnly: true } ? new CatalogOptions() : _options;

    private sealed class CatalogOptions : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key == "build_metadata.AdditionalFiles.LumyteDocumentationCatalogOnly" ? "true" : string.Empty;
            return value.Length != 0;
        }
    }

    private sealed class Options : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key == "build_property.LumyteDocumentationMode" ? "Declarations" : string.Empty;
            return value.Length != 0;
        }
    }
}

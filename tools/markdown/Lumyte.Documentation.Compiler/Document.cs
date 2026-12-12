using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

internal sealed class Document(string path, bool catalogOnly) : AdditionalText
{
    public override string Path { get; } = path;

    internal bool CatalogOnly { get; } = catalogOnly;

    public override SourceText GetText(CancellationToken cancellationToken = default)
        => SourceText.From(File.ReadAllText(Path));
}

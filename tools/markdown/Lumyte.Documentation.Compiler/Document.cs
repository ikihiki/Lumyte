using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

internal sealed class Document(string path) : AdditionalText
{
    public override string Path { get; } = path;

    public override SourceText GetText(CancellationToken cancellationToken = default)
        => SourceText.From(File.ReadAllText(Path));
}

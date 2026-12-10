using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Lumyte.Documentation.Generators;

/// <summary>Generates executable examples or xUnit wrappers from explicit Markdown fences.</summary>
[Generator]
public sealed class DocumentationGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor _invalidDocument = new(
        "LMDOC001", "Invalid executable Markdown", "{0}", "Lumyte.Documentation", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor _invalidMode = new(
        "LMDOC002", "Invalid documentation mode", "LumyteDocumentationMode must be Examples or Tests", "Lumyte.Documentation", DiagnosticSeverity.Error, true);

    private static readonly Regex _exampleMarker = new("^<!-- lumyte:example id=([a-z][a-z0-9-]*) -->$", RegexOptions.CultureInvariant);

    private static readonly Regex _fence = new("^(`{3,}|~{3,})([^`\\r\\n]*)$", RegexOptions.CultureInvariant);

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<(string Path, SourceText? Text)> documents = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Select((file, token) => (file.Path, file.GetText(token)));
        IncrementalValueProvider<string> mode = context.AnalyzerConfigOptionsProvider.Select((options, _) =>
            options.GlobalOptions.TryGetValue("build_property.LumyteDocumentationMode", out string? value) ? value : string.Empty);
        context.RegisterSourceOutput(documents.Combine(mode), (output, input) =>
        {
            if (input.Right is not ("Examples" or "Tests"))
            {
                output.ReportDiagnostic(Diagnostic.Create(_invalidMode, Location.None));
                return;
            }

            Generate(output, input.Left.Path, input.Left.Text, input.Right);
        });
    }

    private static void Generate(SourceProductionContext output, string path, SourceText? text, string mode)
    {
        if (text is null)
        {
            output.ReportDiagnostic(Diagnostic.Create(_invalidDocument, Location.None, "Cannot read " + path));
            return;
        }

        var examples = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        string current = "default";
        bool pending = false;
        int index = 0;
        string? error = null;
        while (index < text.Lines.Count)
        {
            output.CancellationToken.ThrowIfCancellationRequested();
            string line = text.Lines[index].ToString();
            Match marker = _exampleMarker.Match(line);
            if (marker.Success || line == "<!-- lumyte:run -->")
            {
                if (pending)
                {
                    error = "A run marker must be followed by a C# fence, not another marker.";
                    break;
                }

                if (marker.Success)
                {
                    current = marker.Groups[1].Value;
                    if (examples.ContainsKey(current))
                    {
                        error = "Duplicate example id: " + current;
                        break;
                    }

                    examples.Add(current, new StringBuilder());
                }

                pending = true;
                index++;
                continue;
            }

            Match opening = _fence.Match(line);
            if (opening.Success)
            {
                string fence = opening.Groups[1].Value;
                int first = ++index;
                var code = new StringBuilder();
                while (index < text.Lines.Count && !IsClosing(text.Lines[index].ToString(), fence))
                {
                    code.AppendLine(text.Lines[index++].ToString());
                }

                if (index == text.Lines.Count)
                {
                    error = "Unclosed code fence.";
                    break;
                }

                if (pending)
                {
                    if (opening.Groups[2].Value.Trim() != "csharp" || string.IsNullOrWhiteSpace(code.ToString()))
                    {
                        error = "Executable fences must contain nonempty csharp code.";
                        break;
                    }

                    if (!examples.TryGetValue(current, out StringBuilder? body))
                    {
                        body = new StringBuilder();
                        examples.Add(current, body);
                    }

                    body.Append("#line ").Append(first + 1).Append(" \"").Append(Escape(path)).AppendLine("\"");
                    body.Append(code).AppendLine("#line default");
                    pending = false;
                }
            }
            else if (pending && !string.IsNullOrWhiteSpace(line))
            {
                error = "A run marker must directly precede a top-level C# fence.";
                break;
            }
            else if (line.TrimStart().StartsWith("<!-- lumyte:", StringComparison.Ordinal))
            {
                error = "Unknown or indented documentation marker.";
                break;
            }

            index++;
        }

        error ??= pending ? "Dangling run marker." : examples.Count == 0 ? "No executable examples in this document." : null;
        if (error is not null)
        {
            int line = Math.Min(index, text.Lines.Count - 1);
            TextSpan span = text.Lines[line].Span;
            output.ReportDiagnostic(Diagnostic.Create(_invalidDocument, Location.Create(path, span, text.Lines.GetLinePositionSpan(span)), error));
            return;
        }

        foreach (KeyValuePair<string, StringBuilder> example in examples)
        {
            string name = GetName(path, example.Key);
            string source;
            if (mode == "Tests")
            {
                source = "// <auto-generated/>\n#nullable enable\nnamespace Lumyte.Documentation.Tests;\n"
                    + "/// <summary>Executes the documented example.</summary>\npublic sealed class " + name + "Tests\n{\n"
                    + "    /// <summary>Verifies the expectations written in Markdown.</summary>\n"
                    + "    [global::Xunit.Fact]\n    public async global::System.Threading.Tasks.Task RunAsync()\n    {\n"
                    + "        await global::Lumyte.Documentation.Examples." + name + ".RunAsync();\n    }\n}\n";
            }
            else
            {
                string body = example.Value.ToString();

                // Lift only compilation-unit using directives; keep all original line breaks.
                // The C# parser handles comments, aliases, multiline directives and shared scopes.
                Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax root = CSharpSyntaxTree.ParseText(body, new CSharpParseOptions(LanguageVersion.Preview)).GetCompilationUnitRoot();
                char[] characters = body.ToCharArray();
                foreach (Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax directive in root.Usings)
                {
                    for (int i = directive.Span.Start; i < directive.Span.End; i++)
                    {
                        if (characters[i] is not ('\r' or '\n'))
                        {
                            characters[i] = ' ';
                        }
                    }
                }

                source = "// <auto-generated/>\n#nullable enable\n"
                    + string.Join("\n", root.Usings.Select(directive =>
                    {
                        FileLinePositionSpan mapped = directive.GetLocation().GetMappedLineSpan();
                        return "#line " + (mapped.StartLinePosition.Line + 1) + " \"" + Escape(mapped.Path) + "\"\n"
                            + directive.WithoutTrivia().ToString() + "\n#line default";
                    }))
                    + "\nnamespace Lumyte.Documentation.Examples;\n"
                    + "/// <summary>An executable example defined in Markdown.</summary>\npublic static class " + name + "\n{\n"
                    + "    /// <summary>Creates fresh local state and executes the example.</summary>\n"
                    + "    public static async global::System.Threading.Tasks.Task RunAsync()\n    {\n"
                    + "        await global::System.Threading.Tasks.Task.CompletedTask;\n"
                    + new string(characters) + "\n    }\n}\n";
            }

            output.AddSource(name + ".g.cs", SourceText.From(source, Encoding.UTF8));
        }
    }

    private static bool IsClosing(string line, string fence)
    {
        string value = line.TrimEnd();
        return value.Length >= fence.Length && value.All(character => character == fence[0]);
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string GetName(string path, string id)
    {
        string normalized = path.Replace('\\', '/');
        int docs = normalized.LastIndexOf("/docs/", StringComparison.Ordinal);
        string logical = (docs >= 0 ? normalized.Substring(docs + 6) : normalized) + ":" + id;
        ulong hash = 14695981039346656037UL;
        foreach (char character in logical)
        {
            hash = unchecked((hash ^ character) * 1099511628211UL);
        }

        return "Example_" + Regex.Replace(logical, "[^a-zA-Z0-9_]", "_") + "_" + hash.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
    }
}

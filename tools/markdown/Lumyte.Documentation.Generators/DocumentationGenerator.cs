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
        "LMDOC002", "Invalid documentation mode", "LumyteDocumentationMode must be Examples, Programs, Declarations, Tests or ProgramTests", "Lumyte.Documentation", DiagnosticSeverity.Error, true);

    private static readonly Regex _exampleMarker = new("^<!-- lumyte:example id=([a-z][a-z0-9-]*)( kind=(drawing2d|signals))?( lane=(cpu|integration|gpu))? -->$", RegexOptions.CultureInvariant);

    private static readonly Regex _fence = new("^(`{3,}|~{3,})([^`\\r\\n]*)$", RegexOptions.CultureInvariant);

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<(string Path, SourceText? Text, bool DeclarationsOnly, bool CatalogOnly, bool PreviewsOnly)> documents = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select((input, token) => (input.Left.Path, input.Left.GetText(token),
                input.Right.GetOptions(input.Left).TryGetValue("build_metadata.AdditionalFiles.LumyteDocumentationDeclarationsOnly", out string? declarations) && declarations == "true",
                input.Right.GetOptions(input.Left).TryGetValue("build_metadata.AdditionalFiles.LumyteDocumentationCatalogOnly", out string? catalog) && catalog == "true",
                input.Right.GetOptions(input.Left).TryGetValue("build_metadata.AdditionalFiles.LumyteDocumentationPreviewsOnly", out string? previews) && previews == "true"));
        IncrementalValueProvider<(string Mode, bool Precompiled, string Category, bool LocalOnly)> mode = context.AnalyzerConfigOptionsProvider.Select((options, _) =>
            (options.GlobalOptions.TryGetValue("build_property.LumyteDocumentationMode", out string? value) ? value : string.Empty,
             options.GlobalOptions.TryGetValue("build_property.LumyteDocumentationDeclarationsPrecompiled", out string? precompiled) && precompiled == "true",
             options.GlobalOptions.TryGetValue("build_property.LumyteTestCategory", out string? category) ? category : string.Empty,
             options.GlobalOptions.TryGetValue("build_property.LumyteSamplePlatform", out string? platform) && platform is "Aot" or "Helper" or "Probe"));
        context.RegisterSourceOutput(documents.Collect().Combine(mode), (output, input) =>
        {
            if (input.Right.Mode is not ("Examples" or "Programs" or "Declarations" or "Tests" or "ProgramTests"))
            {
                output.ReportDiagnostic(Diagnostic.Create(_invalidMode, Location.None));
                return;
            }

            var factories = new List<(string Key, string Name, string Kind)>();
            foreach ((string path, SourceText? text, bool declarationsOnly, bool catalogOnly, bool previewsOnly) in input.Left)
            {
                factories.AddRange(Generate(output, path, text, catalogOnly ? "CatalogOnly" : declarationsOnly ? "Declarations" : input.Right.Mode, input.Right.Precompiled || (declarationsOnly && input.Right.Mode is "Tests" or "ProgramTests"), input.Right.Category, previewsOnly, input.Right.LocalOnly));
            }

            if (input.Right.Mode == "Programs")
            {
                (string Key, string Name, string Kind)[] programs = factories.ToArray();
                string keys = string.Join(", ", programs.Select(value => "\"" + Escape(value.Key) + "\""));
                string browserKeys = string.Join(", ", programs.Where(value => value.Kind != "program").Select(value => "\"" + Escape(value.Key) + "\""));
                string previewKinds = string.Join("\n", programs.Where(value => value.Kind is "signals" or "drawing2d")
                    .Select(value => "        \"" + Escape(value.Key) + "\" => \"" + value.Kind + "\","));
                string browserOnlyKeys = string.Join(", ", programs.Where(value => value.Kind == "browser-only").Select(value => "\"" + Escape(value.Key) + "\""));
                string cases = string.Join("\n", programs.Select(value => "        \"" + Escape(value.Key) + "\" => " + (value.Kind == "browser-only"
                    ? "throw new global::System.PlatformNotSupportedException(\"This sample requires the Browser host.\"),"
                    : value.Kind == "program" ? value.Name + ".RunAsync(args)," : "CompleteAsync(" + value.Name + ".RunAsync()),")));
                output.AddSource("SampleProgramCatalog.g.cs", SourceText.From(
                    "// <auto-generated/>\n#nullable enable\nnamespace Lumyte.Documentation.Examples;\n"
                    + "/// <summary>Documented programs, addressed by stable document and example IDs.</summary>\n"
                    + "public static class SampleProgramCatalog\n{\n"
                    + "    /// <summary>Lists all compiled program IDs.</summary>\n"
                    + "    public static global::System.Collections.Generic.IReadOnlyList<string> Keys { get; } = new string[] { " + keys + " };\n"
                    + "    /// <summary>Lists samples requiring the interactive Browser host.</summary>\n"
                    + "    public static global::System.Collections.Generic.IReadOnlyList<string> BrowserKeys { get; } = new string[] { " + browserKeys + " };\n"
                    + "    /// <summary>Lists platform-specific Browser programs.</summary>\n"
                    + "    public static global::System.Collections.Generic.IReadOnlyList<string> BrowserOnlyKeys { get; } = new string[] { " + browserOnlyKeys + " };\n"
                    + "    /// <summary>Returns the preview host for an embedded sample, or null for normal programs.</summary>\n"
                    + "    public static string? PreviewKind(string id) => id switch\n    {\n" + previewKinds + "\n        _ => null,\n    };\n"
                    + "    /// <summary>Runs the exact documented code without reflection or child projects.</summary>\n"
                    + "    public static global::System.Threading.Tasks.Task RunAsync(string id) => RunAsync(id, global::System.Array.Empty<string>());\n"
                    + "    /// <summary>Runs a documented program with host arguments.</summary>\n"
                    + "    public static global::System.Threading.Tasks.Task<int> RunAsync(string id, string[] args) => id switch\n    {\n" + cases
                    + "\n        _ => throw new global::System.ArgumentException(\"Unknown documented sample ID.\", nameof(id)),\n    };\n    private static async global::System.Threading.Tasks.Task<int> CompleteAsync(global::System.Threading.Tasks.Task task) { await task.ConfigureAwait(false); return 0; }\n}\n",
                    Encoding.UTF8));
            }

            if (input.Right.Mode is "Examples" or "Programs")
            {
                foreach (string kind in new[] { "drawing2d", "signals" })
                {
                    (string Key, string Name, string Kind)[] selected = factories.Where(value => value.Kind == kind).ToArray();
                    if (selected.Length == 0)
                    {
                        continue;
                    }

                    string type = kind == "drawing2d" ? "DrawingExample2D" : "SignalPreview";
                    string catalog = kind == "drawing2d" ? "DrawingExampleCatalog" : "SignalPreviewCatalog";
                    string cases = string.Join("\n", selected.Select(value => "            \"" + Escape(value.Key) + "\" => " + value.Name + ".Create(),"));
                    output.AddSource(catalog + ".g.cs", SourceText.From(
                        "// <auto-generated/>\nnamespace Lumyte.Documentation.Examples;\n"
                        + "/// <summary>Direct, reflection-free factories for documented examples.</summary>\npublic static class " + catalog + "\n{\n"
                        + "    /// <summary>Creates independent state for a document and example key.</summary>\n"
                        + "    public static " + type + " Create(string key) => key switch\n    {\n" + cases
                        + "\n        _ => throw new global::System.ArgumentException(\"Unknown example.\", nameof(key)),\n    };\n}\n",
                        Encoding.UTF8));
                }
            }
        });
    }

    private static List<(string Key, string Name, string Kind)> Generate(SourceProductionContext output, string path, SourceText? text, string mode, bool precompiledDeclarations, string category = "", bool previewsOnly = false, bool localOnly = false)
    {
        var factories = new List<(string Key, string Name, string Kind)>();
        if (text is null)
        {
            output.ReportDiagnostic(Diagnostic.Create(_invalidDocument, Location.None, "Cannot read " + path));
            return factories;
        }

        var examples = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        var verifications = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        var testArguments = new Dictionary<string, string>(StringComparer.Ordinal);
        bool specifyingArguments = false;
        var lanes = new Dictionary<string, string>(StringComparer.Ordinal);
        var declarations = new List<string>();
        bool declaring = false;
        bool verifying = false;
        string current = "default";
        bool pending = false;
        int index = 0;
        string? error = null;
        while (index < text.Lines.Count)
        {
            output.CancellationToken.ThrowIfCancellationRequested();
            string line = text.Lines[index].ToString();
            Match marker = _exampleMarker.Match(line);
            if (marker.Success || line is "<!-- lumyte:run -->" or "<!-- lumyte:verify -->" or "<!-- lumyte:declarations -->" or "<!-- lumyte:arguments -->")
            {
                if (pending)
                {
                    error = "A run marker must be followed by a C# fence, not another marker.";
                    break;
                }

                declaring = line == "<!-- lumyte:declarations -->";
                specifyingArguments = line == "<!-- lumyte:arguments -->";
                if (marker.Success)
                {
                    current = marker.Groups[1].Value;
                    if (examples.ContainsKey(current))
                    {
                        error = "Duplicate example id: " + current;
                        break;
                    }

                    examples.Add(current, new StringBuilder());
                    if (marker.Groups[5].Success)
                    {
                        string lane = marker.Groups[5].Value;
                        lanes.Add(current, char.ToUpperInvariant(lane[0]) + lane.Substring(1));
                    }

                    verifying = false;
                    if (marker.Groups[2].Success)
                    {
                        kinds.Add(current, marker.Groups[3].Value);
                    }
                }

                if (line == "<!-- lumyte:verify -->")
                {
                    if (!kinds.ContainsKey(current))
                    {
                        error = "Verification blocks require a drawing2d or signals example.";
                        break;
                    }

                    verifying = true;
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

                    if (specifyingArguments)
                    {
                        if (!examples.ContainsKey(current) || testArguments.ContainsKey(current) ||
                            SyntaxFactory.ParseExpression(code.ToString(), options: new CSharpParseOptions(LanguageVersion.Preview)).ContainsDiagnostics)
                        {
                            error = "Test arguments require an existing example and one valid C# expression.";
                            break;
                        }

                        testArguments.Add(current, "#line " + (first + 1) + " \"" + Escape(path) + "\"\n" + code + "\n#line default\n");
                        pending = false;
                        specifyingArguments = false;
                        index++;
                        continue;
                    }

                    if (declaring)
                    {
                        declarations.Add("#line " + (first + 1) + " \"" + Escape(path) + "\"\n" + code + "\n#line default\n");
                        pending = false;
                        declaring = false;
                        index++;
                        continue;
                    }

                    Dictionary<string, StringBuilder> destination = verifying ? verifications : examples;
                    if (!destination.TryGetValue(current, out StringBuilder? body))
                    {
                        body = new StringBuilder();
                        destination.Add(current, body);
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

        if (kinds.Keys.Any(id => !verifications.ContainsKey(id)))
        {
            error ??= "Every interactive example requires an explicit verification block.";
        }

        error ??= pending ? "Dangling run marker." : examples.Count == 0 && declarations.Count == 0 ? "No executable examples in this document." : null;
        if (error is not null)
        {
            int line = Math.Min(index, text.Lines.Count - 1);
            TextSpan span = text.Lines[line].Span;
            output.ReportDiagnostic(Diagnostic.Create(_invalidDocument, Location.Create(path, span, text.Lines.GetLinePositionSpan(span)), error));
            return factories;
        }

        if (mode == "CatalogOnly")
        {
            foreach (string id in examples.Keys)
            {
                factories.Add((LogicalPath(path) + "#" + id, GetName(path, id), "browser-only"));
            }

            return factories;
        }

        if (mode is not ("Tests" or "ProgramTests") && !precompiledDeclarations)
        {
            for (int declaration = 0; declaration < declarations.Count; declaration++)
            {
                output.AddSource(GetName(path, "declarations") + declaration + ".Declarations.g.cs", SourceText.From(
                    "// <auto-generated/>\n#nullable enable\n" + declarations[declaration], Encoding.UTF8));
            }
        }

        if (mode == "Declarations")
        {
            return factories;
        }

        foreach (KeyValuePair<string, StringBuilder> example in examples)
        {
            // Mixed guides keep their native workflow and independent Wasm cards together.
            if ((previewsOnly && !kinds.ContainsKey(example.Key)) || (localOnly && kinds.ContainsKey(example.Key)))
            {
                continue;
            }

            string name = GetName(path, example.Key);
            string source;
            if (mode is "Tests" or "ProgramTests")
            {
                string executionCategory = lanes.TryGetValue(example.Key, out string? selectedLane) ? selectedLane : "Cpu";
                if (category.Length != 0 && category != executionCategory)
                {
                    continue;
                }

                source = "// <auto-generated/>\n#nullable enable\nnamespace Lumyte.Documentation.Tests;\n"
                    + "/// <summary>Executes the documented example.</summary>\npublic sealed class " + name + "Tests\n{\n"
                    + "    /// <summary>Verifies the expectations written in Markdown.</summary>\n"
                    + (lanes.TryGetValue(example.Key, out string? lane) ? "    [global::Xunit.Trait(\"Execution\", \"" + lane + "\")]\n" : string.Empty)
                    + "    [global::Xunit.Fact]\n    public async global::System.Threading.Tasks.Task RunAsync()\n    {\n"
                    + (mode == "ProgramTests" && !kinds.ContainsKey(example.Key)
                        ? "        global::Xunit.Assert.Equal(0, await global::Lumyte.Documentation.Examples." + name + ".RunAsync(\n"
                            + (testArguments.TryGetValue(example.Key, out string? arguments) ? arguments : "global::System.Array.Empty<string>()") + "\n        ));\n"
                        : "        await global::Lumyte.Documentation.Examples." + name + ".RunAsync();\n") + "    }\n}\n";
            }
            else
            {
                bool interactive = kinds.TryGetValue(example.Key, out string? kind);
                string factoryType = kind == "signals" ? "SignalPreview" : "DrawingExample2D";
                string body = example.Value.ToString();
                if (interactive)
                {
                    factories.Add((LogicalPath(path) + "#" + example.Key, name, kind!));
                }

                if (!interactive)
                {
                    factories.Add((LogicalPath(path) + "#" + example.Key, name, "program"));
                }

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

                string executableBody = new string(characters);
                if (mode == "Programs")
                {
                    var programBody = new StringBuilder(executableBody);
                    foreach (Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax statement in root.DescendantNodes()
                        .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax>()
                        .Where(statement => statement.Expression is null && !statement.Ancestors().Any(ancestor => ancestor is Microsoft.CodeAnalysis.CSharp.Syntax.LocalFunctionStatementSyntax or Microsoft.CodeAnalysis.CSharp.Syntax.AnonymousFunctionExpressionSyntax))
                        .OrderByDescending(statement => statement.SemicolonToken.SpanStart))
                    {
                        programBody.Insert(statement.SemicolonToken.SpanStart, " 0");
                    }

                    executableBody = programBody.ToString();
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
                    + (interactive
                        ? "    public static " + factoryType + " Create()\n    {\n" + (kind == "signals" ? "        var preview = new SignalPreview();\n        try\n        {\n" : string.Empty)
                            + new string(characters)
                            + (kind == "signals" ? "\n        return preview;\n        }\n        catch { preview.Dispose(); throw; }\n" : string.Empty) + "\n    }\n"
                            + "    /// <summary>Executes the documented scenario against fresh state.</summary>\n"
                            + "    public static async global::System.Threading.Tasks.Task RunAsync()\n    {\n"
                            + "        await global::System.Threading.Tasks.Task.CompletedTask;\n"
                            + (kind == "signals" ? "        using var preview = new SignalPreview();\n" + new string(characters) : "        using " + factoryType + " example = Create();\n")
                            + verifications[example.Key] + "\n    }\n}\n"
                        : "    public static async global::System.Threading.Tasks.Task" + (mode == "Programs" ? "<int>" : string.Empty) + " RunAsync(" + (mode == "Programs" ? "string[]? args = null" : string.Empty) + ")\n    {\n"
                            + "        await global::System.Threading.Tasks.Task.CompletedTask;\n"
                            + (mode == "Programs" ? "        args ??= global::System.Array.Empty<string>();\n" : string.Empty)
                            + executableBody + (mode == "Programs" ? "\n#line default\n#pragma warning disable CS0162\n        return 0;\n#pragma warning restore CS0162\n" : string.Empty) + "\n    }\n}\n");
            }

            output.AddSource(name + ".g.cs", SourceText.From(source, Encoding.UTF8));
        }

        return factories;
    }

    private static bool IsClosing(string line, string fence)
    {
        string value = line.TrimEnd();
        return value.Length >= fence.Length && value.All(character => character == fence[0]);
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string LogicalPath(string path)
    {
        string normalized = path.Replace('\\', '/');
        int docs = normalized.LastIndexOf("/docs/", StringComparison.Ordinal);
        return docs >= 0 ? normalized.Substring(docs + 6) : normalized;
    }

    private static string GetName(string path, string id)
    {
        string logical = LogicalPath(path) + ":" + id;
        ulong hash = 14695981039346656037UL;
        foreach (char character in logical)
        {
            hash = unchecked((hash ^ character) * 1099511628211UL);
        }

        return "Example_" + Regex.Replace(logical, "[^a-zA-Z0-9_]", "_") + "_" + hash.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
    }
}

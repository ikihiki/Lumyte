using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Lumyte.Documentation.Generators;

/// <summary>Builds typed editors from Canvas2D lessons.</summary>
public sealed partial class ControlsGenerator
{
    // Bind only the typed locals before Draw. Keep the rest of the lesson (including
    // pointer handling) intact and use syntax spans, not text substitution, for C#.
    private static void GenerateDrawing(SourceProductionContext output, Compilation compilation, string name, string source)
    {
        CompilationUnitSyntax unit = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        StatementSyntax[] statements = unit.Members.OfType<GlobalStatementSyntax>().Select(s => s.Statement).ToArray();
        LocalFunctionStatementSyntax draw = statements.OfType<LocalFunctionStatementSyntax>().FirstOrDefault(f => f.Identifier.ValueText == "Draw")
            ?? throw new InvalidOperationException("Expected void Draw(Canvas2D canvas) after the drawing parameters.");
        if (draw.Body is null || statements.LastOrDefault() is not ReturnStatementSyntax result)
        {
            throw new InvalidOperationException("Expected a Draw block and a returned DrawingExample2D.");
        }

        // Typed locals are controls. An optional setup block (var engine = ...,
        // using var font = ...) is created once and retained by the full example.
        StatementSyntax[] parameters = statements.TakeWhile(s => s != draw
            && s is not LocalDeclarationStatementSyntax { Declaration.Type.IsVar: true }).ToArray();
        var fields = new List<string>();
        var apply = new List<string>();
        var capture = new List<string>();
        var template = new StringBuilder(source);
        foreach (StatementSyntax statement in Enumerable.Reverse(parameters))
        {
            if (statement is not LocalDeclarationStatementSyntax local || local.Declaration.Variables.Count != 1
                || local.Declaration.Variables[0] is not { Initializer.Value: { } seed } variable)
            {
                throw new InvalidOperationException("Use one initialized local per drawing control.");
            }

            string key = variable.Identifier.ValueText;
            string type = local.Declaration.Type.ToString();
            string choices = "[]";
            (string kind, string read) = type switch
            {
                "string" => ("text", $"args.Text({Quote(key)})"),
                "int" => ("number", $"args.Integer({Quote(key)})"),
                "float" => ("number", $"args.Number({Quote(key)})"),
                "bool" => ("boolean", $"args.Boolean({Quote(key)})"),
                "SRgba<float>" => ("color", $"args.Color({Quote(key)})"),
                _ when compilation.GetTypeByMetadataName("Lumyte.Graphics.Drawing2D." + type)?.TypeKind == TypeKind.Enum
                    || compilation.GetTypeByMetadataName("Lumyte.Graphics.Text.Parley." + type)?.TypeKind == TypeKind.Enum =>
                    ("enum", $"global::System.Enum.Parse<{type}>(args.Text({Quote(key)}))"),
                _ => throw new InvalidOperationException("Unsupported drawing parameter: " + type),
            };
            if (kind == "enum")
            {
                choices = $"global::System.Enum.GetNames<{type}>()";
            }

            fields.Insert(0, $"new({Quote(key)}, {Quote(type)}, \"Drawing\", {Quote(kind)}, false, true, false, null, Playground.Format(({type})({seed})), {choices})");
            apply.Add($"@{key} = {read};");
            capture.Add($"args.Change({Quote(key)}, @{key});");
            template.Remove(seed.SpanStart, seed.Span.Length).Insert(seed.SpanStart, "__LUMYTE_" + key + "__");
        }

        if (fields.Count == 0)
        {
            throw new InvalidOperationException("Missing drawing parameters.");
        }

        string full = template.ToString();
        string declarations = full.Substring(statements[0].SpanStart, draw.SpanStart + full.Length - source.Length - statements[0].SpanStart);
        string body = source.Substring(draw.Body.OpenBraceToken.Span.End, draw.Body.CloseBraceToken.SpanStart - draw.Body.OpenBraceToken.Span.End);

        // The standalone snippet borrows the named resources; the full version
        // shows how the runner opens and disposes them. Keep local path/packet setup.
        ExpressionSyntax? creation = result.Expression;
        if (creation is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WithInput" } input })
        {
            creation = input.Expression;
        }

        if (creation is ObjectCreationExpressionSyntax factory
            && factory.ArgumentList?.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText is "texture" or "dispose") == true)
        {
            declarations = full.Substring(statements[0].SpanStart, statements[parameters.Length].SpanStart + full.Length - source.Length - statements[0].SpanStart);
        }

        string snippet = declarations.TrimEnd() + "\n\n" + body.Replace("\n    ", "\n").Trim();
        string usings = source.Substring(0, statements[0].SpanStart);
        string code = source.Substring(statements[0].SpanStart, result.SpanStart - statements[0].SpanStart);
        var file = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
        file.AppendLine(usings);
        file.AppendLine("using Lumyte.Documentation.Examples;\nnamespace " + Host + ";");
        file.AppendLine($"internal static class {name}Story\n{{");
        file.AppendLine($"    internal static PlaygroundStory Describe() => new(\"Canvas2D\", false, {Quote(full)}, {Quote(snippet)}, [], [");
        file.AppendLine("        " + string.Join(",\n        ", fields) + "]);");
        file.AppendLine("    internal static DrawingExample2D Create(Playground args)\n    {");
        file.AppendLine(code);
        file.AppendLine("        args.BindDrawing(() => { " + string.Join(" ", apply) + " }, () => { " + string.Join(" ", capture) + " });");
        file.AppendLine(result.ToString());
        file.AppendLine("    }\n}");
        output.AddSource(name + "Story.g.cs", SourceText.From(file.ToString(), Encoding.UTF8));
    }
}

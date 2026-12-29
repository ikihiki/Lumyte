using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Runs real Markdown declarations through ordinary SDK compilation and the shared cache hook.</summary>
public sealed class DeclarationHookIntegrationTests
{
    /// <summary>Restores declarations, tracks a tool runtime input, and removes stale generated declarations.</summary>
    [GenerationHookFact]
    public async Task OrdinarySdkBuildRestoresRealDeclarationsAndTracksRuntimeAsync()
    {
        using var fixture = new GenerationHookFixture();
        string original = fixture.RequireFile("LUMYTE_TEST_DECLARATION_TOOL",
            fixture.Repository + "/tools/markdown/Lumyte.Documentation.Compiler/bin/Release/net10.0/Lumyte.Documentation.Compiler.dll",
            Path.Combine(Path.GetDirectoryName(fixture.Repository)!, "Lumyte/tools/markdown/Lumyte.Documentation.Compiler/bin/Release/net10.0/Lumyte.Documentation.Compiler.dll"));
        string originalDirectory = Path.GetDirectoryName(original)!;
        string privateDirectory = Path.Combine(fixture.Root, "tools/private-documentation-compiler");
        Directory.CreateDirectory(privateDirectory);
        foreach (string file in Directory.EnumerateFiles(originalDirectory, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(privateDirectory, Path.GetRelativePath(originalDirectory, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
        string compiler = Path.Combine(privateDirectory, Path.GetFileName(original));
        const string Document = """
            # Real declaration fixture
            <!-- lumyte:declarations -->
            ```csharp
            public static class GeneratedDeclaration { public const int Value = 17; }
            ```
            """;
        fixture.Write("docs/Fixture.md", Document);
        fixture.WriteProject("tools/markdown/Documentation.Declarations.targets",
            $"<LumyteDocumentationCompilerAssembly>{GenerationHookFixture.Xml(compiler)}</LumyteDocumentationCompilerAssembly>",
            "<AdditionalFiles Include='docs/Fixture.md' />",
            "public sealed class Entry { public int Value => GeneratedDeclaration.Value; }");
        string first = await fixture.BuildAsync();
        Assert.Contains("Execute stage: documentation-declarations-v1", first);
        string output = Path.Combine(fixture.Root, "obj/Release/net10.0/DocumentationDeclarations");
        string generated = Assert.Single(Directory.GetFiles(output, "*.Declarations.g.cs"));
        string initial = await File.ReadAllTextAsync(generated);
        Assert.Contains("GeneratedDeclaration", initial);
        Assert.True(File.Exists(Path.Combine(fixture.Root, "bin/Release/net10.0/HookFixture.dll")));
        Directory.Delete(output, true);
        string warm = await fixture.BuildAsync();
        Assert.Contains("Stage cache hit: documentation-declarations-v1", warm);
        Assert.DoesNotContain("Execute stage: documentation-declarations-v1", warm);
        Assert.Equal(initial, await File.ReadAllTextAsync(generated));

        string runtimeConfiguration = Path.Combine(privateDirectory, "Lumyte.Documentation.Compiler.runtimeconfig.json");
        Assert.True(File.Exists(runtimeConfiguration));
        // Valid JSON whitespace changes identity without corrupting the real runtime dependency.
        await File.AppendAllTextAsync(runtimeConfiguration, "\n ");
        string runtimeChanged = await fixture.BuildAsync();
        Assert.Contains("Execute stage: documentation-declarations-v1", runtimeChanged);

        await File.WriteAllTextAsync(Path.Combine(output, "Stale.Declarations.g.cs"), "// stale");
        fixture.Write("docs/Fixture.md", Document.Replace("Value = 17", "Value = 29", StringComparison.Ordinal));
        string changed = await fixture.BuildAsync();
        Assert.Contains("Execute stage: documentation-declarations-v1", changed);
        Assert.False(File.Exists(Path.Combine(output, "Stale.Declarations.g.cs")));
        Assert.Contains("Value = 29", await File.ReadAllTextAsync(generated));
        await fixture.AssertBootstrapGuardsAsync();
    }
}

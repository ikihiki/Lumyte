using System.Reflection;
using Lumyte.Documentation.Examples;
using Lumyte.Documentation.Generators;
using Lumyte.Input.Abstractions;
using Lumyte.UI;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Lumyte.Documentation.Tests.Generators;

/// <summary>Compiles the real priority-control stories against real UI factories.</summary>
public sealed partial class GeneratorTests
{
    /// <summary>Every added story generates and records a valid default tree with its real slots.</summary>
    [Fact]
    public void PriorityControlStoriesGenerateAndDraw()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(System.IO.Path.Combine(root.FullName, "Lumyte.slnx")))
        {
            if (Directory.Exists(System.IO.Path.Combine(root.FullName, "samples/Lumyte.Documentation.Runner/Host")))
            {
                break;
            }

            root = root.Parent;
        }

        Assert.NotNull(root);
        string host = System.IO.Path.Combine(root.FullName, "samples/Lumyte.Documentation.Runner/Host/Browser/Drawing2D");
        string[] slugs = ["autocomplete", "date-picker", "time-picker", "text-area", "password-box", "form-field", "validation-message", "split-view", "color-picker", "search-box", "tag-input", "breadcrumb", "pagination", "stepper"];

        // Reuse the actual parameter readers, not a fake implementation of the UI.
        string readers = File.ReadAllText(System.IO.Path.Combine(host, "Playground.cs"));
        readers = readers[..readers.IndexOf("    internal void Update(", StringComparison.Ordinal)]
            + "internal void Observe(string name, object? value) { }\n}";
        string records = File.ReadAllText(System.IO.Path.Combine(host, "PlaygroundField.cs"))
            + File.ReadAllText(System.IO.Path.Combine(host, "PlaygroundStory.cs")).Replace("namespace Lumyte.Documentation.Drawing2D.Browser;", string.Empty, StringComparison.Ordinal);
        string[] globals = ["System", "System.Collections.Generic", "System.Linq"];
        IEnumerable<SyntaxTree> trees = new[] { readers, records, string.Join("\n", globals.Select(n => "global using " + n + ";")) }
            .Select(s => CSharpSyntaxTree.ParseText(s));
        IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(System.IO.Path.PathSeparator)
            .Concat(Directory.GetFiles(AppContext.BaseDirectory, "Lumyte*.dll"))
            .Append(typeof(UiPreview).Assembly.Location)
            .Distinct(StringComparer.Ordinal)
            .Select(path => MetadataReference.CreateFromFile(path));
        var input = CSharpCompilation.Create(
            "PriorityStories" + Guid.NewGuid().ToString("N"),
            trees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        AdditionalText[] stories = slugs.Select(slug => (AdditionalText)new Markdown(System.IO.Path.Combine(host, slug + ".story"), File.ReadAllText(System.IO.Path.Combine(host, slug + ".story")))).ToArray();
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new ControlsGenerator().AsSourceGenerator()],
            additionalTexts: stories);
        driver = driver.RunGeneratorsAndUpdateCompilation(input, out Compilation output, out _);
        Assert.Empty(driver.GetRunResult().Diagnostics);
        Assert.Equal(slugs.Length + 1, driver.GetRunResult().GeneratedTrees.Length);
        Assembly assembly = Emit(output);
        Type playground = assembly.GetType("Lumyte.Documentation.Drawing2D.Browser.Playground", throwOnError: true)!;
        foreach (string slug in slugs)
        {
            object state = Activator.CreateInstance(
                playground,
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                args: ["playground:" + slug, ModernThemes.Dark],
                culture: null)!;
            using var example = (DrawingExample2D)playground.GetMethod("Create", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(state, ["playground:" + slug])!;
            using DrawingExample2D gallery = UiPreview.WithTheme(ModernThemes.Dark, () =>
                (DrawingExample2D)playground.GetMethod("CreateGallery", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(state, ["playground:" + slug])!);
            Assert.True(gallery.Record().Count > 0, "Expected themed gallery drawing: " + slug);
            Assert.True(example.Record().Count > 0, "Expected drawing: " + slug);
            example.MovePointer(new(160, 40));
            example.Click();
            Assert.True(example.Record().Count > 0, "Expected drawing: " + slug);
            if (slug == "autocomplete")
            {
                example.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(160, 40)));
                example.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(160, 40)));
                example.Dispatch(new UiKeyInput(Key.ArrowDown, true));
                example.Dispatch(new UiKeyInput(Key.ArrowDown, false));
                Assert.True(example.Record().Count > 0, "Expected drawing: " + slug);
                example.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(80, 70)));
                example.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(80, 70)));
                Assert.True(example.Record().Count > 0, "Expected drawing: " + slug);
            }
        }
    }
}

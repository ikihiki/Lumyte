using Lumyte.Documentation.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Lumyte.Documentation.Tests.Generators;

/// <summary>Checks generated optional settings controls.</summary>
public sealed partial class GeneratorTests
{
    /// <summary>Optional scalar settings are expanded by type, without a component-specific registry.</summary>
    /// <param name="settings">The settings declaration.</param>
    /// <param name="expanded">Whether the constructor can be safely regenerated.</param>
    [Theory]
    [InlineData("public sealed record Options { public Options(Axes axes = Axes.Both, double speed = 0.0025) { Axes = axes; Speed = speed; } public Axes Axes { get; } public double Speed { get; } }", true)]
    [InlineData("public sealed record Options(double speed) { public double Speed { get; } = speed; }", false)]
    [InlineData("public sealed record Options(System.Action? changed = null) { public System.Action? Changed { get; } = changed; }", false)]
    [InlineData("public sealed record Options { public Options(double speed = 1) { Other = speed; } public double Other { get; } }", false)]
    [InlineData("public sealed record Options { public Options() : this(1) { } public Options(double speed = 1) { Speed = speed; } public double Speed { get; } }", false)]
    [InlineData("public sealed record Options { public Options(Axes axes = Axes.Both, double speed = 0.0025) { Axes = axes; Speed = speed; } public Options(System.Action changed, Axes axes = Axes.Both, double speed = 0.0025) : this(axes, speed) { } public Axes Axes { get; } public double Speed { get; } }", true)]
    [InlineData("public sealed record Options { public Options(Axes axes = Axes.Both, double speed = 0.0025) { Axes = axes; Speed = speed; } public Options(string label = \"\") : this(Axes.Both, 0.0025) { } public Axes Axes { get; } public double Speed { get; } }", false)]
    public void ControlsExpandOnlyUnambiguousOptionalSettings(string settings, bool expanded)
    {
        string stub = """
            #nullable enable
            namespace Lumyte.Composition {
                public sealed class ComposableAttribute : System.Attribute { }
                public sealed class ComposeParameterAttribute : System.Attribute { }
            }
            namespace Demo {
                public enum Axes { None, X, Y, Both }
                SETTINGS
                public static class Preview {
                    public static Lumyte.Documentation.Examples.DrawingExample2D Show(System.Func<Compose.Definitions.Foo> build) => new();
                }
                public static class Compose {
                    public static Definitions.Foo Foo(Options? settings = null) => new() { Settings = settings };
                    public static class Definitions {
                        [Lumyte.Composition.Composable] public sealed class Foo {
                            [Lumyte.Composition.ComposeParameter] public Options? Settings { get; set; }
                        }
                    }
                }
            }
            namespace Lumyte.Documentation.Examples { public sealed class DrawingExample2D { } }
            namespace Lumyte.Documentation.Drawing2D.Browser {
                internal sealed record PlaygroundField(string Name, string Type, string Owner, string Kind, bool Nullable, bool Explicit, bool Required, string? Default, string? Initial, string[] Choices);
                internal sealed record PlaygroundStory(string Name, bool Light, string Source, string Component, string[] Fixed, PlaygroundField[] Fields);
                internal sealed partial class Playground {
                    internal static string? Format(object? value) => System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
                    internal bool IsNull(string key) => true;
                    internal string Text(string key) => "Both";
                    internal double Real(string key) => 0.0025;
                }
            }
            """.Replace("SETTINGS", settings, StringComparison.Ordinal);
        CSharpCompilation input = CreateCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(stub));
        const string Story = "using Demo;\nusing static Demo.Compose;\nreturn Preview.Show(() => Foo());";
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new ControlsGenerator().AsSourceGenerator()],
            additionalTexts: [new Markdown("/repo/foo.story", Story)]);
        driver = driver.RunGeneratorsAndUpdateCompilation(input, out Compilation output, out _);
        Assert.Empty(driver.GetRunResult().Diagnostics);
        string generated = string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(tree => tree.ToString()));
        Assert.Equal(expanded, generated.Contains("\"object\"", StringComparison.Ordinal));
        if (expanded)
        {
            Assert.Contains("\"settings.axes\"", generated, StringComparison.Ordinal);
            Assert.Contains("\"settings.speed\"", generated, StringComparison.Ordinal);
            Assert.Contains("args.IsNull(\"settings\")", generated, StringComparison.Ordinal);
            Assert.Contains("args.Real(\"settings.speed\")", generated, StringComparison.Ordinal);
        }

        _ = Emit(output);
    }
}

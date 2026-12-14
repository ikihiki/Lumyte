using Lumyte.Documentation.Examples;
using Lumyte.Signals;
using Xunit;

namespace Lumyte.Documentation.Tests.Signals;

/// <summary>Guards independent state ownership and graphics-independent preview APIs.</summary>
public sealed class SignalHostTests
{
    /// <summary>Factories isolate values; recreating one does not mutate another.</summary>
    [Fact]
    public void FactoriesAreIndependent()
    {
        using SignalPreview first = SignalPreviewCatalog.Create("features/signals/README.md#counter");
        using SignalPreview second = SignalPreviewCatalog.Create("features/signals/README.md#counter");
        first.Invoke("+1");
        Assert.Equal("1", first.Values["count"]);
        Assert.Equal("0", second.Values["count"]);
    }

    /// <summary>Cleanup is idempotent and disposed models reject further input.</summary>
    [Fact]
    public void DisposalRevokesTheModel()
    {
        var count = Signal.Create(0);
        int observations = 0;
        using var example = new SignalPreview();
        example.Own(Signal.Effect(() =>
        {
            _ = count.Value;
            observations++;
        }));
        example.Dispose();
        example.Dispose();
        count.Value++;
        Assert.Equal(1, observations);
        Assert.Throws<ObjectDisposedException>(() => example.Invoke("missing"));
        Assert.Throws<ObjectDisposedException>(() => example.Values);
    }

    /// <summary>The unified host has no xUnit dependency, and Signal preview APIs require no graphics types.</summary>
    [Fact]
    public void PreviewApisRemainGraphicsIndependentAndHostHasNoXunit()
    {
        Assert.DoesNotContain(typeof(SignalPreview).Assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
        IEnumerable<Type> signatureTypes = typeof(SignalPreview).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType))
            .Concat(typeof(PreviewAction).GetProperties().Select(property => property.PropertyType));
        Assert.DoesNotContain(signatureTypes, RequiresGraphics);
    }

    private static bool RequiresGraphics(Type type)
    {
        return type.Namespace?.StartsWith("Lumyte.Graphics", StringComparison.Ordinal) == true
            || (type.HasElementType && RequiresGraphics(type.GetElementType()!))
            || (type.IsGenericType && type.GetGenericArguments().Any(RequiresGraphics));
    }
}

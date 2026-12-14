using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks declaration identity independently of imported-resource deduplication.</summary>
public sealed partial class GraphicsSessionIdentityTests
{
    private static TextureDesc Description => new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };

    private static object NewAssets() => Activator.CreateInstance(typeof(GraphicsPipelineBuilder).Assembly.GetType("Lumyte.Graphics.Pipelines.GraphicsSessionAssets")!, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, [long.MaxValue, null, null], null)!;

    private static IDisposable Acquire(object assets, GraphicsPipelineBuilder builder, GraphicsPipelineResource resource, TestDevice device)
    {
        object key = Call(builder, "SessionResourceKey", resource);
        Func<IDisposable> create = () => (IDisposable)Call(resource, "Create", device);
        return (IDisposable)assets.GetType().GetMethod("Acquire", BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(typeof(IDisposable)).Invoke(assets, [key, 0L, create, false])!;
    }

    private static void Set(object target, string name, object value) => target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static object Call(object target, string name, params object?[] arguments) => target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Single(method => method.Name == name && !method.IsGenericMethod && method.GetParameters().Length == arguments.Length && method.GetParameters().Select((parameter, index) => arguments[index] is null || parameter.ParameterType.IsInstanceOfType(arguments[index])).All(matches => matches)).Invoke(target, arguments)!;
}

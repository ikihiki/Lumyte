using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Lumyte.Resources.Embedded;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies DLL-embedded revisions, independent range readers and pipeline integration.</summary>
public sealed partial class EmbeddedResourceSourceTests
{
    private const string PayloadName = "Lumyte.Resources.Tests.Embedded.Payload";
    private static readonly ResourceId _alias = new("shaders/payload.bin");

    private static EmbeddedResourceSourceOptions Options() => new()
    {
        Assembly = typeof(EmbeddedResourceSourceTests).Assembly,
        ResourceNames = new Dictionary<ResourceId, string> { [_alias] = PayloadName },
    };

    private static EmbeddedResourceSource CreateSource() => new(Options());

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (Stream Input, WeakReference Context) OpenCollectibleReader()
    {
        var context = new AssemblyLoadContext("embedded resource lifetime", isCollectible: true);
        Assembly assembly = context.LoadFromAssemblyPath(typeof(EmbeddedResourceSourceTests).Assembly.Location);
        var source = new EmbeddedResourceSource(new() { Assembly = assembly });
        ResourceSourceSnapshot snapshot = source.OpenSnapshotAsync(new(PayloadName)).GetAwaiter().GetResult();
        Stream input = snapshot.OpenReadAsync(0, 4).GetAwaiter().GetResult();
        snapshot.DisposeAsync().GetAwaiter().GetResult();
        context.Unload();
        return (input, new(context));
    }

    private sealed record TextValue(string Text);

    private sealed class TextStage : IResourceSourceStage<TextValue>
    {
        public async ValueTask<TextValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            await using Stream input = await snapshot.OpenReadAsync(cancellationToken: cancellationToken);
            using StreamReader reader = new(input);
            return new(await reader.ReadToEndAsync(cancellationToken));
        }

        public ValueTask ReleaseAsync(TextValue resource) => ValueTask.CompletedTask;
    }
}

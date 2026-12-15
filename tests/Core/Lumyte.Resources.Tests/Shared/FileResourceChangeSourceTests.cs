using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies native filesystem notifications, bounded invalidation and watcher ownership.</summary>
public sealed partial class FileResourceChangeSourceTests
{
    private static async Task ReadUntilAsync(IAsyncEnumerator<ResourceSourceChange> changes, Func<ResourceSourceChange, bool> predicate)
    {
        while (await changes.MoveNextAsync())
        {
            if (predicate(changes.Current))
            {
                return;
            }
        }

        Assert.Fail("The file watcher completed before the expected notification.");
    }

    private sealed class TextValue(string text)
    {
        internal string Text { get; } = text;
    }

    private sealed class TextStage : IResourceSourceStage<TextValue>
    {
        public async ValueTask<TextValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceSourceSnapshot input = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            await using Stream stream = await input.OpenReadAsync(cancellationToken: cancellationToken);
            using StreamReader reader = new(stream);
            return new(await reader.ReadToEndAsync(cancellationToken));
        }

        public ValueTask ReleaseAsync(TextValue resource) => ValueTask.CompletedTask;
    }

    private sealed class WatchTargets : IResourceWatchTargets
    {
        private IReadOnlySet<ResourceId> _resources = new HashSet<ResourceId>();

        public IReadOnlySet<ResourceId> Resources
        {
            get => Volatile.Read(ref _resources);
            set => Volatile.Write(ref _resources, value);
        }
    }

    private sealed class WatchDirectory : IDisposable
    {
        internal WatchDirectory()
        {
            Container = Path.Combine(Path.GetTempPath(), $"lumyte-watch-tests-{Guid.NewGuid():N}");
            Root = Path.Combine(Container, "root");
            Directory.CreateDirectory(Root);
        }

        internal string Container { get; }

        internal string Root { get; }

        public void Dispose() => Directory.Delete(Container, true);
    }
}

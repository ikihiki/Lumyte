using Lumyte.Resources.FileSystem;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies native filesystem notifications, bounded invalidation and watcher ownership.</summary>
public sealed partial class FileResourceChangeSourceTests
{
    /// <summary>The stream source alone supplies monitoring to the manager without independent watcher registration.</summary>
    /// <returns>Completion of native source-integrated reload and generation retention.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task FileSourceAutomaticallyReloadsItsOwnStreamsAsync()
    {
        using var files = new WatchDirectory();
        string path = Path.Combine(files.Root, "asset.txt");
        await File.WriteAllTextAsync(path, "before");
        var source = new FileResourceSource(new() { RootPath = files.Root });
        await using Lumyte.Memory.MemoryManager memory = new();
        await using ResourceExecutionHost execution = new();
        await using ResourceManager manager = new("files", source, [new TextStage()], memory, execution.Resources);
        using ResourceReference<TextValue> reference = await manager.RetainAsync(new ResourceKey<TextValue>("asset.txt"));
        using ResourceLease<TextValue> original = reference.Pin();
        TaskCompletionSource published = new(TaskCreationOptions.RunContinuationsAsynchronously);
        manager.Reloaded += (_, args) =>
        {
            if (args.Result.Status == ResourceReloadStatus.Published)
            {
                published.TrySetResult();
            }
        };
        await File.WriteAllTextAsync(path, "after");
        await published.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using ResourceLease<TextValue> current = reference.Pin();
        Assert.Equal("after", current.Value.Text);
        Assert.Equal("before", original.Value.Text);
        Assert.DoesNotContain(typeof(ResourceManager).GetConstructors().SelectMany(constructor => constructor.GetParameters()), parameter => parameter.Name == "changeSource");
    }
}

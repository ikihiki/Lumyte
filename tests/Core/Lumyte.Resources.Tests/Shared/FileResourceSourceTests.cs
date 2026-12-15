using Lumyte.Resources.FileSystem;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies direct file reads, metadata change detection and root confinement.</summary>
public sealed partial class FileResourceSourceTests
{
    private sealed class SourceDirectory : IDisposable
    {
        internal SourceDirectory()
        {
            Container = Path.Combine(Path.GetTempPath(), $"lumyte-resource-tests-{Guid.NewGuid():N}");
            Root = Path.Combine(Container, "root");
            Directory.CreateDirectory(Root);
        }

        internal string Container { get; }

        internal string Root { get; }

        internal string AssetPath => Path.Combine(Root, "asset.bin");

        public void Dispose() => Directory.Delete(Container, true);

        internal FileResourceSource CreateSource()
            => new(new() { RootPath = Root });
    }
}

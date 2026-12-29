using Lumyte.Build.Shaders;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks declaration cache restore and NoBuild execution suppression.</summary>
public sealed class DeclarationCacheTests
{
    /// <summary>Uses a fake leaf compiler and restores outputs without running it again.</summary>
    [Fact]
    public async Task NoBuildRequiresCacheAndRestoresDeletedOutputsAsync()
    {
        if (OperatingSystem.IsWindows()) { return; }
        string root = Path.Combine(Path.GetTempPath(), "declaration-cache-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            string exe = Path.Combine(root, "dotnet");
            await File.WriteAllTextAsync(exe, "#!/bin/sh\nprintf declaration > \"$3/Example.Declarations.g.cs\"\n");
            File.SetUnixFileMode(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            string compiler = Path.Combine(root, "compiler.dll"); await File.WriteAllTextAsync(compiler, "fixture");
            string input = Path.Combine(root, "input.md"); await File.WriteAllTextAsync(input, "# Example");
            DeclarationInput[] inputs = [new(input, "false")];
            await Assert.ThrowsAsync<InvalidOperationException>(() => DeclarationCache.ExecuteAsync(root, exe, compiler, inputs, "obj/docs", [], noBuild: true));
            Assert.False(await DeclarationCache.ExecuteAsync(root, exe, compiler, inputs, "obj/docs", []));
            Directory.Delete(Path.Combine(root, "obj/docs"), true);
            Assert.True(await DeclarationCache.ExecuteAsync(root, exe, compiler, inputs, "obj/docs", [], noBuild: true));
            Assert.True(File.Exists(Path.Combine(root, "obj/docs/Example.Declarations.g.cs")));
        }
        finally { Directory.Delete(root, true); }
    }
}

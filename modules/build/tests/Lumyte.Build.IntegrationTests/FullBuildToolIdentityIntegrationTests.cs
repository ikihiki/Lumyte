using System.Security.Cryptography;
using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks that product-only Git revision changes do not invalidate the cache coordinator binaries.</summary>
public sealed class FullBuildToolIdentityIntegrationTests
{
    /// <summary>Identical engine/tool source produces identical DLL bytes under different source revisions.</summary>
    [NativeRunnerFact]
    public async Task EngineAndCoordinatorIgnoreProductOnlyRevisionIdentityAsync()
    {
        string repository = FindRepository();
        string artifacts = Path.Combine(Path.GetTempPath(), "lumyte-tool-identity-" + Guid.NewGuid().ToString("N"));
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(artifacts);
        try
        {
            foreach (string project in new[] { "modules/build/src/Lumyte.Build/Lumyte.Build.csproj", "build/_build.csproj" })
            {
                string[] common = [project, "-nologo", "-p:Configuration=Release", "-p:UseArtifactsOutput=true", "-p:ArtifactsPath=" + artifacts];
                string? firstHash = null;
                foreach (string revision in new[] { new string('1', 40), new string('2', 40) })
                {
                    await ProcessRunner.RunAsync(dotnet, new[] { "build" }.Concat(common).Concat(["-target:Rebuild", "-p:SourceRevisionId=" + revision]), repository, default);
                    string target = (await ProcessRunner.RunAsync(dotnet, new[] { "msbuild" }.Concat(common).Concat(["-getProperty:TargetPath", "-p:SourceRevisionId=" + revision]), repository, default)).Trim();
                    Assert.True(File.Exists(target), "Evaluated tool output is missing: " + target);
                    string hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(target)));
                    if (firstHash is null) { firstHash = hash; }
                    else { Assert.Equal(firstHash, hash); }
                }
            }
        }
        finally { Directory.Delete(artifacts, true); }
    }

    private static string FindRepository()
    {
        string directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "build/_build.csproj")))
        {
            directory = Path.GetDirectoryName(directory) ?? throw new DirectoryNotFoundException("Repository build coordinator not found.");
        }
        return directory;
    }
}

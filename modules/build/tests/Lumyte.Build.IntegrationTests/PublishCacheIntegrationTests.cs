using System.Diagnostics;
using Lumyte.Build.Stages;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises real SDK distribution outputs with persistent profile-separated artifacts.</summary>
public sealed class PublishCacheIntegrationTests
{
    /// <summary>Profiles miss independently, exact publications restore, and cache-only misses never invoke dotnet.</summary>
    [Fact]
    public async Task RealPublicationRestoresAndProfileMissCannotBuildInCacheOnlyModeAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "publish-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "Tiny.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(root, "Class.cs"), "public class Tiny {}");
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            int calls = 0;
            async Task PublishAsync(CancellationToken token)
            {
                calls++;
                var info = new ProcessStartInfo(dotnet) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (string argument in new[] { "publish", "Tiny.csproj", "-c", "Release", "-o", Path.Combine(root, "artifacts/publish") }) { info.ArgumentList.Add(argument); }
                using Process process = Process.Start(info)!;
                Task<string> stdout = process.StandardOutput.ReadToEndAsync(token);
                Task<string> stderr = process.StandardError.ReadToEndAsync(token);
                await process.WaitForExitAsync(token);
                Assert.True(process.ExitCode == 0, await stdout + await stderr);
            }
            CachedBuildStage Stage(string profile) => new("publish:Tiny", ["Tiny.csproj", "Class.cs"], ["artifacts/publish"],
                new Dictionary<string, string> { ["Profile"] = profile, ["SDK"] = dotnet });
            var cache = new BuildStageCache(root);
            Assert.False(await cache.ExecuteAsync(Stage("first"), PublishAsync));
            Assert.True(File.Exists(Path.Combine(root, "artifacts/publish/Tiny.dll")));
            Directory.Delete(Path.Combine(root, "artifacts/publish"), true);
            Assert.True(await new BuildStageCache(root).ExecuteAsync(Stage("first"), PublishAsync, requireCached: true));
            Assert.True(File.Exists(Path.Combine(root, "artifacts/publish/Tiny.dll")));
            Assert.Equal(1, calls);
            await Assert.ThrowsAsync<InvalidOperationException>(() => cache.ExecuteAsync(Stage("second"), PublishAsync, requireCached: true));
            Assert.Equal(1, calls);
            Assert.False(await cache.ExecuteAsync(Stage("second"), PublishAsync));
            Assert.Equal(2, calls);
        }
        finally { Directory.Delete(root, true); }
    }
}

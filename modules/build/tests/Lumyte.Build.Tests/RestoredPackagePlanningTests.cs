using System.Text.Json;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Only exact restored package membership authorizes excluded native content inputs.</summary>
public sealed class RestoredPackagePlanningTests
{
    /// <summary>Pack-only assets remain fingerprinted without authorizing build or publish deployment.</summary>
    [Fact]
    public async Task PackOnlyNativeAssetIsTrackedButDeploymentStillRequiresProducerAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string root = fixture.Root;
        Directory.CreateDirectory(Path.Combine(root, "artifacts/package"));
        string asset = Path.Combine(root, "artifacts/package/native.so");
        File.WriteAllText(asset, "first");
        string project = Path.Combine(root, "a.csproj");
        const string Xml = "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultNoneItems>false</EnableDefaultNoneItems></PropertyGroup><ItemGroup><None Include='artifacts/package/native.so' Pack='true' PackagePath='runtimes/linux-arm64/native'/></ItemGroup></Project>";
        File.WriteAllText(project, Xml);
        await BuildPlanner.RunAsync("git", root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", root, default, "add", ".");
        await BuildPlanner.RunAsync("git", root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "pack fixture");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        var planner = new BuildPlanner(root, dotnet, new GitBuildSource(root));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        { BuildAll = true, Roots = ["a.csproj"], NoRestore = true };
        BuildPlan before = await planner.CreateAsync(request, default);
        Assert.Contains(before.Inputs, input => input.Path == "artifacts/package/native.so");
        File.WriteAllText(asset, "second");
        BuildPlan after = await planner.CreateAsync(request, default);
        Assert.NotEqual(Assert.Single(before.Actions).InputKey, Assert.Single(after.Actions).InputKey);
        foreach (string metadata in new[] { "CopyToOutputDirectory", "CopyToPublishDirectory" })
        {
            File.WriteAllText(project, Xml.Replace("Pack='true'", "Pack='true' " + metadata + "='PreserveNewest'", StringComparison.Ordinal));
            await Assert.ThrowsAsync<NotSupportedException>(() => planner.CreateAsync(request, default));
        }
    }

    /// <summary>Package-native assets are fingerprinted without waiving undeclared neighboring files.</summary>
    [Fact]
    public async Task ExactPackageAssetIsTrackedAndUnlistedSiblingRejectedAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string root = fixture.Root;
        string packageRoot = Path.Combine(root, "artifacts/packages");
        string package = Path.Combine(packageRoot, "fixture/1.0.0");
        Directory.CreateDirectory(package);
        string native = Path.Combine(package, "native.so");
        File.WriteAllText(native, "native payload");
        string assets = Path.Combine(root, "fixture.assets.json");
        File.WriteAllText(assets, JsonSerializer.Serialize(new
        {
            version = 3,
            targets = new Dictionary<string, object>(),
            libraries = new Dictionary<string, object> { ["Fixture/1.0.0"] = new { type = "package", path = "fixture/1.0.0", files = new[] { "native.so" } } },
            packageFolders = new Dictionary<string, object> { [packageRoot + Path.DirectorySeparatorChar] = new { } }
        }));
        string project = Path.Combine(root, "a.csproj");
        string xml = "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultNoneItems>false</EnableDefaultNoneItems><ProjectAssetsFile>" + assets + "</ProjectAssetsFile></PropertyGroup><ItemGroup><None Include='artifacts/packages/fixture/1.0.0/native.so'/></ItemGroup></Project>";
        File.WriteAllText(project, xml);
        await BuildPlanner.RunAsync("git", root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", root, default, "add", ".");
        await BuildPlanner.RunAsync("git", root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "package fixture");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        var planner = new BuildPlanner(root, dotnet, new GitBuildSource(root));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        { BuildAll = true, Roots = ["a.csproj"], NoRestore = true };
        BuildPlan before = await planner.CreateAsync(request, default);
        Assert.Contains(before.Inputs, input => input.Path == "artifacts/packages/fixture/1.0.0/native.so");
        File.WriteAllText(native, "changed native payload");
        BuildPlan after = await planner.CreateAsync(request, default);
        Assert.NotEqual(Assert.Single(before.Actions).InputKey, Assert.Single(after.Actions).InputKey);
        File.WriteAllText(Path.Combine(package, "unlisted.so"), "not restored");
        File.WriteAllText(project, xml.Replace("</ItemGroup>", "<None Include='artifacts/packages/fixture/1.0.0/unlisted.so'/></ItemGroup>", StringComparison.Ordinal));
        NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => planner.CreateAsync(request, default));
        Assert.Contains("unlisted.so", error.Message);
    }
}

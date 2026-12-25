using System.IO.Compression;
using System.Text.Json;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Restored-package exemptions require an exact SDK inventory entry.</summary>
public sealed class RestoredPackageInputTests
{
    /// <summary>Only existing, explicitly inventoried package files are accepted.</summary>
    [Fact]
    public void ExactInventoryDoesNotAuthorizeNeighbors()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string packages = Path.Combine(fixture.Root, "packages");
        string package = Path.Combine(packages, "example/1.0");
        Directory.CreateDirectory(package);
        string declared = Path.Combine(package, "native.dll");
        string neighbor = Path.Combine(package, "other.dll");
        File.WriteAllText(declared, "native");
        File.WriteAllText(neighbor, "unlisted");
        string assets = WriteAssets(fixture.Root, packages, "example/1.0", ["native.dll", "missing.dll"]);
        var inputs = RestoredPackageInputs.Read(assets);
        Assert.True(inputs.Contains(declared));
        Assert.False(inputs.Contains(neighbor));
        Assert.False(inputs.Contains(Path.Combine(package, "missing.dll")));
    }

    /// <summary>Neither package locations nor their file inventories may escape their declared roots.</summary>
    [Theory]
    [InlineData("../escape", "native.dll")]
    [InlineData("example/1.0", "../native.dll")]
    [InlineData("example/1.0", "/native.dll")]
    [InlineData("example/1.0", "C:\\native.dll")]
    [InlineData("example/1.0", "sub/../../native.dll")]
    [InlineData("example/1.0", "sub\\..\\native.dll")]
    public void EscapingInventoryFails(string package, string file)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string assets = WriteAssets(fixture.Root, Path.Combine(fixture.Root, "packages"), package, [file]);
        Assert.Throws<InvalidDataException>(() => RestoredPackageInputs.Read(assets));
    }

    /// <summary>Actual SDK restore inventories authorize package-native assets, not neighboring files.</summary>
    [Fact]
    public async Task SdkRestoreProducesRecognizedInventoryAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string feed = Path.Combine(fixture.Root, "feed");
        Directory.CreateDirectory(feed);
        string archive = Path.Combine(feed, "Cache.Native.Fixture.1.0.0.nupkg");
        using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("Cache.Native.Fixture.nuspec").Open()))
            {
                writer.Write("<package><metadata><id>Cache.Native.Fixture</id><version>1.0.0</version><authors>Fixture</authors><description>Local inventory fixture</description></metadata></package>");
            }
            using (var writer = new StreamWriter(zip.CreateEntry("native/native.dll").Open()))
            {
                writer.Write("native bytes");
            }
        }
        string packages = Path.Combine(fixture.Root, "packages");
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><PackageReference Include='Cache.Native.Fixture' Version='1.0.0'/></ItemGroup></Project>");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        await BuildPlanner.RunAsync(dotnet, fixture.Root, default, "restore", project, "--source", feed, "--packages", packages, "--nologo");
        var inputs = RestoredPackageInputs.Read(Path.Combine(fixture.Root, "obj/project.assets.json"));
        string native = Path.Combine(packages, "cache.native.fixture/1.0.0/native/native.dll");
        Assert.True(inputs.Contains(native));
        string neighbor = Path.Combine(Path.GetDirectoryName(native)!, "unlisted.dll");
        File.WriteAllText(neighbor, "unlisted");
        Assert.False(inputs.Contains(neighbor));
    }

    private static string WriteAssets(string root, string packages, string package, string[] files)
    {
        string path = Path.Combine(root, "project.assets.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            packageFolders = new Dictionary<string, object> { [packages] = new { } },
            libraries = new Dictionary<string, object> { ["example/1.0"] = new { type = "package", path = package, files } }
        }));
        return path;
    }
}

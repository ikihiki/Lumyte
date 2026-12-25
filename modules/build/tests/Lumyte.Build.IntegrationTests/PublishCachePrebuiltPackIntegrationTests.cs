using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks receipt-free packaging of supplied binaries in a fresh packaging job.</summary>
public sealed class PublishCachePrebuiltPackIntegrationTests
{
    /// <summary>Bin-only prepared inputs pack without compilation, preserve NoRestore, and restore warm package artifacts.</summary>
    [NativeRunnerFact]
    public async Task BinOnlyInputsPackWithoutBuildReceiptsOrCompilationAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-prebuilt-pack-" + Guid.NewGuid().ToString("N"));
        string donor = root + "-donor";
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(root); Directory.CreateDirectory(donor);
        const string Project = "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><Version>1.2.3</Version><DefaultItemExcludes>$(DefaultItemExcludes);artifacts/**</DefaultItemExcludes></PropertyGroup></Project>";
        try
        {
            File.WriteAllText(Path.Combine(donor, "Tiny.csproj"), Project);
            File.WriteAllText(Path.Combine(donor, "Class.cs"), "public class Tiny {}");
            await ProcessRunner.RunAsync(dotnet, ["build", "Tiny.csproj", "-c", "Release"], donor, default);
            string[] rids = ["linux-x64", "linux-arm64", "win-x64", "win-arm64", "osx-x64", "osx-arm64"];
            foreach (string rid in rids)
            {
                string native = Path.Combine(root, "assets/runtimes", rid, "native/asset.bin");
                Directory.CreateDirectory(Path.GetDirectoryName(native)!);
                File.WriteAllText(native, rid);
            }
            string packageTargets = """
                <ItemGroup><None Include="assets/runtimes/**/*" Pack="true" PackagePath="runtimes/%(RecursiveDir)%(Filename)%(Extension)" />
                <RequiredNativeAsset Include="assets/runtimes/linux-x64/native/asset.bin;assets/runtimes/linux-arm64/native/asset.bin;assets/runtimes/win-x64/native/asset.bin;assets/runtimes/win-arm64/native/asset.bin;assets/runtimes/osx-x64/native/asset.bin;assets/runtimes/osx-arm64/native/asset.bin" /></ItemGroup>
                <Target Name="ValidateNativeAssets" BeforeTargets="GenerateNuspec"><Error Condition="!Exists('%(RequiredNativeAsset.Identity)')" Text="Missing tested native package asset: %(RequiredNativeAsset.Identity)" /></Target>
                <Target Name="RejectCompile" BeforeTargets="CoreCompile"><Error Text="Compilation is forbidden in the packaging fixture." /></Target>
                """;
            File.WriteAllText(Path.Combine(root, "Tiny.csproj"), Project.Replace("</Project>", packageTargets + "</Project>", StringComparison.Ordinal));
            foreach (string source in Directory.GetFiles(Path.Combine(donor, "bin"), "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(root, "bin", Path.GetRelativePath(Path.Combine(donor, "bin"), source));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Copy(source, destination);
            }
            string output = Path.Combine(root, "artifacts/nuget");
            string[] arguments = [runner, "--target", "PackPrebuilt", "--root", root, "--repository-root", root, "--project", root, "--dotnet-path", dotnet, "--no-build", "--output", output];
            try { await ProcessRunner.RunAsync(dotnet, arguments.Concat(["--no-restore"]), root, default); }
            catch (InvalidOperationException error) { Assert.Contains("NETSDK1004", error.Message); }
            Assert.Empty(Directory.GetFiles(root, "project.assets.json", SearchOption.AllDirectories));
            string cold = await ProcessRunner.RunAsync(dotnet, arguments, root, default);
            Assert.DoesNotContain("Execute Build:", cold);
            Assert.Single(Directory.GetFiles(output, "*.nupkg"));
            Assert.True(File.Exists(Path.Combine(root, "obj/project.assets.json")));
            Directory.Delete(output, true);
            Directory.Delete(Path.Combine(root, "artifacts/pack"), true);
            string warm = await ProcessRunner.RunAsync(dotnet, arguments.Concat(["--no-restore"]), root, default);
            Assert.Contains("Stage cache hit: pack-prebuilt:", warm);
            Assert.DoesNotContain("Execute Build:", warm);
            Assert.Single(Directory.GetFiles(output, "*.nupkg"));
            string changedNative = Path.Combine(root, "assets/runtimes/linux-arm64/native/asset.bin");
            File.Delete(changedNative);
            InvalidOperationException missingNative = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet, arguments.Concat(["--no-restore"]), root, default));
            Assert.Contains("Missing tested native package asset", missingNative.Message);
            File.WriteAllText(changedNative, "updated-arm64");
            string changed = await ProcessRunner.RunAsync(dotnet, arguments.Concat(["--no-restore"]), root, default);
            Assert.Contains("Execute stage: pack-prebuilt:", changed);
            using (System.IO.Compression.ZipArchive package = System.IO.Compression.ZipFile.OpenRead(Assert.Single(Directory.GetFiles(output, "*.nupkg"))))
            using (var reader = new StreamReader(package.GetEntry("runtimes/linux-arm64/native/asset.bin")!.Open()))
            { Assert.Equal("updated-arm64", await reader.ReadToEndAsync()); }
            Directory.Delete(Path.Combine(root, "obj"), true);
            File.Delete(Path.Combine(root, "bin/Release/net10.0/Tiny.dll"));
            InvalidOperationException missing = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet, arguments, root, default));
            Assert.Contains("Prepared managed assembly is required", missing.Message);
            Assert.Empty(Directory.GetFiles(root, "project.assets.json", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(root, true); Directory.Delete(donor, true); }
    }
}

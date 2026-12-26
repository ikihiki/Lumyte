using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Cache restoration permits SDK metadata without permitting any product compiler or native producer.</summary>
public sealed class PrebuiltMetadataRestoreTests
{
    /// <summary>The actual repository guard accepts only the explicit metadata-restore scope.</summary>
    [NativeRunnerFact]
    public async Task ScopedRestoreDoesNotAuthorizeProductOrNativeCompilationAsync()
    {
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string repository = Path.GetFullPath("../../../..", Path.GetDirectoryName(runner)!);
        string root = Path.Combine(repository, "tests/Fixtures/MetadataRestore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string project = Path.Combine(root, "Fixture.csproj");
            File.WriteAllText(project, """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
                <Target Name="BuildLumyteParleyNative"><Error Text="Native sentinel must never run"/></Target></Project>
                """);
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            var environment = new Dictionary<string, string> { ["LUMYTE_PREBUILT_CONSUMER"] = "1" };
            string[] scope = ["-p:NoBuild=true", "-p:LumyteNativeSkip=true", "-p:LumyteCacheMetadataRestore=true"];
            InvalidOperationException denied = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet,
                ["restore", project, "--no-dependencies"], repository, default, environment));
            Assert.Contains("explicitly scoped SDK metadata restoration", denied.Message);
            await ProcessRunner.RunAsync(dotnet, new[] { "restore", project, "--no-dependencies" }.Concat(scope), repository, default, environment);
            InvalidOperationException compiler = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet,
                new[] { "msbuild", project, "-target:CoreCompile", "-nologo" }.Concat(scope), repository, default, environment));
            Assert.Contains("Prebuilt consumer attempted product compilation", compiler.Message);
            InvalidOperationException native = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet,
                new[] { "msbuild", project, "-target:BuildLumyteParleyNative", "-nologo" }.Concat(scope), repository, default, environment));
            Assert.Contains("Prebuilt consumer attempted product restoration or native source build", native.Message);
            Assert.DoesNotContain("Native sentinel must never run", native.Message);
        }
        finally { Directory.Delete(root, true); }
    }
}

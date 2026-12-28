using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Quality workspaces must prepare SDK metadata for references outside the solution.</summary>
public sealed class QualityIndirectReferenceTests
{
    /// <summary>Cold host preparation supplies metadata and outputs for an indirect project, not just solution entries.</summary>
    [NativeRunnerFact]
    public async Task ColdHostWorkspaceRestoresIndirectReferencesAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "quality-indirect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            void Write(string path, string text)
            {
                string full = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, text);
            }
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write(".fallout/parameters.json", "{}");
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            Write("A/A.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../B/B.csproj'/></ItemGroup></Project>");
            Write("A/Api.cs", "public class A { public B Value => new(); }\n");
            Write("B/B.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../C/C.csproj'/></ItemGroup></Project>");
            Write("B/Api.cs", "public class B { public C Value => new(); }\n");
            Write("C/C.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "</Project>");
            Write("C/Api.cs", "public class C {}\n");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='A/A.csproj'/><Project Path='B/B.csproj'/><Project Path='C/C.csproj'/></Solution>");
            Write("Selected.slnx", "<Solution><Project Path='A/A.csproj'/></Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "cold indirect references"], root, default);
            await ProcessRunner.RunAsync(dotnet, [runner, "--target", "PrepareBuildCache", "--solution", "Selected.slnx",
                "--host-only", "--repository-root", root, "--root", root], root, default);
            foreach (string project in new[] { "A", "B", "C" })
            {
                Assert.True(File.Exists(Path.Combine(root, project, "obj/project.assets.json")), "Missing SDK assets: " + project);
                Assert.True(File.Exists(Path.Combine(root, project, "bin/Release/net10.0", project + ".dll")), "Missing SDK output: " + project);
            }
        }
        finally { Directory.Delete(root, true); }
    }
}

using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Quality workspaces must prepare SDK metadata for references outside the solution.</summary>
public sealed class QualityIndirectReferenceTests
{
    /// <summary>The public prepare and formatter entries accept the same exhaustive workspace shard selection.</summary>
    [NativeRunnerFact]
    public async Task PublicQualityEntriesUseMatchingWorkspaceShardsAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "quality-shards-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            File.WriteAllText(Path.Combine(root, ".gitignore"), "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            string[] projects = Enumerable.Range(0, 4).Select(index => "P" + index).ToArray();
            foreach (string project in projects)
            {
                Directory.CreateDirectory(Path.Combine(root, project));
                File.WriteAllText(Path.Combine(root, project, project + ".csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup></Project>");
                File.WriteAllText(Path.Combine(root, project, "Api.cs"), "public class " + project + "\n{\n}\n");
            }
            File.WriteAllText(Path.Combine(root, "Module.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties>" + string.Concat(projects.Select(project => "<Project Path='" + project + "/" + project + ".csproj'/>")) + "</Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "workspace shards"], root, default);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < 2; index++)
            {
                string[] common = ["--solution", "Module.slnx", "--host-only", "--repository-root", root, "--root", root,
                    "--workspace-shard-count", "2", "--workspace-shard-index", index.ToString(System.Globalization.CultureInfo.InvariantCulture)];
                string output = await ProcessRunner.RunAsync(dotnet, [runner, "--target", "PrepareBuildCache", .. common], root, default);
                Assert.Contains($"Host workspace shard {index + 1}/2: 2/4", output);
                string name = (OperatingSystem.IsWindows() ? "Windows" : "Linux") + ".quality-" + index + "-of-2.slnx";
                var selected = System.Xml.Linq.XDocument.Load(Path.Combine(root, "artifacts/ci", name));
                foreach (System.Xml.Linq.XElement project in selected.Descendants("Project"))
                { Assert.True(seen.Add(project.Attribute("Path")!.Value)); }
                await ProcessRunner.RunAsync(dotnet, [runner, "--target", "CheckManagedFormat", .. common, "--no-build", "--no-restore"], root, default);
            }
            Assert.Equal(4, seen.Count);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>SDK roots are planned explicitly instead of choosing one of several indirect variants.</summary>
    [NativeRunnerFact]
    public async Task ColdHostWorkspacePlansCanonicalRootsForIndirectVariantsAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "quality-indirect-variants-" + Guid.NewGuid().ToString("N"));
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
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            foreach (string project in new[] { "A", "B" })
            {
                Write(project + "/" + project + ".csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties
                    + "<ItemGroup><ProjectReference Include='../C/C.csproj' AdditionalProperties='Flavor=" + project + "'/></ItemGroup></Project>");
                Write(project + "/Api.cs", "public class " + project + " { public C Value => new(); }\n");
            }
            Write("C/C.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties
                + "<PropertyGroup Condition=\"'$(Flavor)' != ''\"><DefineConstants>$(DefineConstants);SPECIAL</DefineConstants></PropertyGroup></Project>");
            Write("C/Api.cs", "public class C\n{\n#if SPECIAL\n    public int Value => 1;\n#endif\n}\n");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='A/A.csproj'/><Project Path='B/B.csproj'/><Project Path='C/C.csproj'/></Solution>");
            Write("Selected.slnx", "<Solution><Project Path='A/A.csproj'/><Project Path='B/B.csproj'/></Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "indirect variants"], root, default);
            string[] common = ["--solution", "Selected.slnx", "--host-only", "--repository-root", root, "--root", root];
            await ProcessRunner.RunAsync(dotnet, [runner, "--target", "PrepareBuildCache", .. common], root, default);
            string[] variants = Directory.GetFiles(Path.Combine(root, "artifacts/build/variants"), "C.dll", SearchOption.AllDirectories)
                .Where(path => path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    && File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "C.deps.json"))).ToArray();
            Assert.Equal(3, variants.Length);
            string canonical = Path.Combine(root, "C/bin/Release/net10.0/C.dll");
            Assert.True(File.Exists(Path.Combine(root, "C/obj/project.assets.json")));
            int special = 0;
            foreach (string path in variants)
            {
                var context = new System.Runtime.Loader.AssemblyLoadContext("reference-variant", isCollectible: true);
                try { if (context.LoadFromAssemblyPath(path).GetType("C")!.GetProperty("Value") is not null) { special++; } }
                finally { context.Unload(); }
            }
            Assert.Equal(2, special);
            var canonicalContext = new System.Runtime.Loader.AssemblyLoadContext("canonical-sdk-root", isCollectible: true);
            try { Assert.Null(canonicalContext.LoadFromAssemblyPath(canonical).GetType("C")!.GetProperty("Value")); }
            finally { canonicalContext.Unload(); }
        }
        finally { Directory.Delete(root, true); }
    }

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
            string preparation = await ProcessRunner.RunAsync(dotnet, [runner, "--target", "PrepareBuildCache", "--solution", "Selected.slnx",
                "--host-only", "--repository-root", root, "--root", root], root, default, new Dictionary<string, string> { ["GITHUB_ACTIONS"] = "true" });
            foreach (string phase in new[] { "planning", "execution", "SDK projection", "final validation" })
            { Assert.Contains("::notice title=Build preparation::Build preparation " + phase + " finished:", preparation); }
            foreach (string project in new[] { "A", "B", "C" })
            {
                Assert.True(File.Exists(Path.Combine(root, project, "obj/project.assets.json")), "Missing SDK assets: " + project);
                Assert.True(File.Exists(Path.Combine(root, project, "bin/Release/net10.0", project + ".dll")), "Missing SDK output: " + project);
            }
        }
        finally { Directory.Delete(root, true); }
    }
}

using System.Text.Json;
using Lumyte.Build.Native;
using Lumyte.Build.Shaders;
using Lumyte.Build.Stages;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks shader bundle cache behavior with a persistent fake compiler fixture.</summary>
public sealed class ShaderCacheTests
{
    /// <summary>Windows PATH lookup resolves the actual executable rather than requiring an extensionless file.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WindowsToolLookupUsesExecutableExtension(bool absolute)
    {
        string root = Path.Combine(Path.GetTempPath(), "shader-path-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string executable = Path.Combine(root, "dotnet.exe");
            File.WriteAllText(executable, "fixture");
            string requested = absolute ? Path.Combine(root, "dotnet") : "dotnet";
            Assert.Equal(executable, ShaderBuildAdapter.Resolve(requested, root, windows: true));
            Assert.Equal(executable, ShaderBuildAdapter.Resolve(executable, root, windows: true));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Unix lookup and missing-tool rejection do not acquire a Windows-extension fallback.</summary>
    [Fact]
    public void ToolLookupRemainsStrictForUnixAndMissingExecutables()
    {
        string root = Path.Combine(Path.GetTempPath(), "shader-unix-path-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string executable = Path.Combine(root, "dotnet.exe");
            File.WriteAllText(executable, "fixture");
            Assert.Throws<InvalidOperationException>(() => ShaderBuildAdapter.Resolve("dotnet", root, windows: false));
            Assert.Throws<InvalidOperationException>(() => ShaderBuildAdapter.Resolve("missing", root, windows: true));
            string unix = Path.Combine(root, "slangc");
            File.WriteAllText(unix, "fixture");
            Assert.Equal(unix, ShaderBuildAdapter.Resolve("slangc", root, windows: false));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Rejects malformed output names and unsupported target combinations.</summary>
    [Theory]
    [InlineData("../escape", "compute", "spirv")]
    [InlineData("safe", "mesh", "wgsl")]
    [InlineData("safe", "compute", "")]
    [InlineData("safe", "compute", "spirv;spirv")]
    public void InvalidMetadataFailsClosed(string name, string stage, string targets)
        => Assert.Throws<InvalidDataException>(() => ShaderNativeWorker.Validate(new("shader.slang", name, "main", stage, targets, [])));

    /// <summary>Finds the verified private DXC plugin without hashing its parent repository.</summary>
    [Fact]
    public void DiscoversPrivateDxcWithoutUnboundedParentScan()
    {
        string root = Path.Combine(Path.GetTempPath(), "shader-dxc-" + Guid.NewGuid());
        string bin = Path.Combine(root, "sdk/bin");
        string lib = Path.Combine(root, "artifacts/dev-env/dxc/lib");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(Path.Combine(root, "sdk/lib"));
        Directory.CreateDirectory(lib);
        try
        {
            string compiler = Path.Combine(bin, "slangc");
            string plugin = Path.Combine(lib, "libdxcompiler.so");
            File.WriteAllText(compiler, "fixture");
            File.WriteAllText(plugin, "fixture");
            string[] inputs = ShaderToolInputs.Discover(compiler, compiler, canonicalRoot: root);
            Assert.Contains(plugin, inputs);
            Assert.DoesNotContain(root, inputs);
            Assert.DoesNotContain(Path.Combine(root, "sdk"), inputs);
            ShaderToolInputs.ValidateDxil(inputs);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Windows-style private SDK bin plugins and their membership participate in shader identity.</summary>
    [Fact]
    public void DiscoversPrivateBinDxcAndTracksAddedPlugins()
    {
        string root = Path.Combine(Path.GetTempPath(), "shader-bin-dxc-" + Guid.NewGuid().ToString("N"));
        string bin = Path.Combine(root, "sdk/bin");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(Path.Combine(root, "sdk/lib"));
        try
        {
            string compiler = Path.Combine(bin, "slangc.exe");
            File.WriteAllText(compiler, "fixture");
            File.WriteAllText(Path.Combine(bin, "dxcompiler.dll"), "fixture");
            string[] inputs = ShaderToolInputs.Discover(compiler, compiler);
            ShaderToolInputs.ValidateDxil(inputs);
            Assert.Contains(bin, inputs);
            string project = Path.Combine(root, "fixture.csproj");
            File.WriteAllText(project, "<Project />");
            var definition = new NativeBuildDefinition("shader-tool", "Command", root, project, root, "Release", "",
                new Dictionary<string, string> { ["Executable"] = compiler, ["Arguments"] = "[]", ["ToolInputs"] = JsonSerializer.Serialize(inputs) }, [], [], []);
            string key = NativeBuildWorker.GetInputKey(definition);
            File.WriteAllText(Path.Combine(bin, "new-plugin.dll"), "new member");
            Assert.NotEqual(key, NativeBuildWorker.GetInputKey(definition));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>SDK imports are external tool inputs while source roots remain portable across snapshot depth.</summary>
    [Fact]
    public async Task ShaderAdapterSeparatesSdkImportsFromRepositoryInputsAsync()
    {
        string parent = Path.Combine(Path.GetTempPath(), "shader-sdk-rebase-" + Guid.NewGuid().ToString("N"));
        string snapshot = Path.Combine(parent, "snapshot", "tree");
        string root = Path.Combine(parent, "canonical");
        try
        {
            foreach (string directory in new[] { snapshot, root })
            {
                foreach (string relative in new[] { "src/Consumer", "tools/shaders/include", "src/Graphics/Lumyte.Graphics.Shaders", "src/Graphics/Lumyte.Graphics.Abstractions" })
                { Directory.CreateDirectory(Path.Combine(directory, relative)); }
                File.WriteAllText(Path.Combine(directory, "src/Consumer/Consumer.csproj"), "<Project/>");
                File.WriteAllText(Path.Combine(directory, "src/Consumer/shader.slang"), "// shader");
                File.WriteAllText(Path.Combine(directory, "tools/shaders/include/lumyte.slang"), "// include");
            }
            string tools = Path.Combine(parent, "sdk");
            Directory.CreateDirectory(Path.Combine(tools, "bin")); Directory.CreateDirectory(Path.Combine(tools, "lib"));
            string tool = Path.Combine(tools, "bin/tool"); File.WriteAllText(tool, "fixture");
            string import = Path.Combine(tools, "ImportAfter.targets"); File.WriteAllText(import, "<Project/>");
            JsonElement evaluation = JsonSerializer.SerializeToElement(new
            {
                Properties = new Dictionary<string, string> { ["DotNetHostPath"] = tool, ["SlangCompilerPath"] = tool, ["MSBuildAllProjects"] = import },
                Items = new { SlangShader = new[] { new { Identity = "shader.slang", ResourceName = "fixture", Targets = "wgsl" } } }
            });
            NativeBuildDefinition definition = Assert.Single(await ShaderBuildAdapter.ReadAsync(snapshot, "src/Consumer/Consumer.csproj", new Dictionary<string, string>(), evaluation, default));
            NativeBuildDefinition rebased = NativeBuildWorker.Rebase(definition, root);
            Assert.DoesNotContain(definition.Inputs.SelectMany(input => input.Files), path => path == import);
            Assert.Contains(import, JsonSerializer.Deserialize<string[]>(definition.Options["ToolInputs"])!);
            string key = NativeBuildWorker.GetInputKey(definition);
            Assert.Equal(key, NativeBuildWorker.GetInputKey(rebased));
            NativeBuildDefinition working = Assert.Single(await ShaderBuildAdapter.ReadAsync(root, "src/Consumer/Consumer.csproj", new Dictionary<string, string>(), evaluation, default));
            Assert.Equal(key, NativeBuildWorker.GetInputKey(working));
            File.AppendAllText(import, "<!-- SDK update -->");
            Assert.NotEqual(key, NativeBuildWorker.GetInputKey(rebased));
        }
        finally { if (Directory.Exists(parent)) { Directory.Delete(parent, true); } }
    }

    /// <summary>Restores a deleted bundle and misses when an include or shadow file changes.</summary>
    [Fact]
    public async Task BundleRestoreAndIncludeDiscoveryAsync()
    {
        if (OperatingSystem.IsWindows()) { return; }
        string root = Path.Combine(Path.GetTempPath(), "shader-cache-" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(root, "src"));
        try
        {
            string source = Path.Combine(root, "src/test.slang"); await File.WriteAllTextAsync(source, "#include \"common.slang\"");
            string include = Path.Combine(root, "src/common.slang"); await File.WriteAllTextAsync(include, "first");
            string tool = Path.Combine(root, "tool.dll"); await File.WriteAllTextAsync(tool, "fixture");
            string exe = Path.Combine(root, "fake-dotnet");
            await File.WriteAllTextAsync(exe, "#!/bin/sh\nprintf packed > \"$3\"\nprintf code > \"${3%.lshader}.spv\"\nprintf '{}' > \"${3%.lshader}.spv.reflection.json\"\n");
            File.SetUnixFileMode(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var definition = new NativeBuildDefinition("fixture", "Command", root, source, Path.Combine(root, "src"), "Release", "",
                new Dictionary<string, string>
                {
                    ["Executable"] = exe,
                    ["ShaderToolAssembly"] = tool,
                    ["SlangCompilerPath"] = exe,
                    ["ShaderInvocations"] = JsonSerializer.Serialize(new[] { new ShaderInvocation(source, "fixture", "main", "compute", "spirv", []) })
                }, [], [], []);
            var stage = new CachedBuildStage("shader-fixture", [exe, tool], ["obj/shader"], definition.Options) { InputDirectories = ["src"] };
            var cache = new BuildStageCache(root);
            int runs = 0;
            async Task Leaf(CancellationToken token) { runs++; await new ShaderNativeWorker().ExecuteAsync(definition, Path.Combine(root, "obj/shader"), token); }
            Assert.False(await cache.ExecuteAsync(stage, Leaf));
            Directory.Delete(Path.Combine(root, "obj/shader"), true);
            Assert.True(await cache.ExecuteAsync(stage, Leaf));
            Assert.Equal(1, runs);
            Assert.True(File.Exists(Path.Combine(root, "obj/shader/shader-bundle/fixture.lshader")));
            await File.WriteAllTextAsync(include, "second");
            Assert.False(await cache.ExecuteAsync(stage, Leaf));
            await File.WriteAllTextAsync(Path.Combine(root, "src/shadow.slang"), "new");
            Assert.False(await cache.ExecuteAsync(stage, Leaf));
            Assert.Equal(3, runs);
        }
        finally { Directory.Delete(root, true); }
    }
}

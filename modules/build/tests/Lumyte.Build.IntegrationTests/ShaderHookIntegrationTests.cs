using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security;
using System.Security.Cryptography;
using Lumyte.Build.Shaders;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Runs the real shader compiler through ordinary SDK resource embedding and target hooks.</summary>
public sealed class ShaderHookIntegrationTests
{
    /// <summary>Restores a complete shader bundle and invalidates it after an included constant changes.</summary>
    [GenerationHookFact]
    public async Task OrdinarySdkBuildRestoresRealShaderAndTracksIncludesAsync()
    {
        using var fixture = new GenerationHookFixture();
        string compiler = fixture.RequireFile("LUMYTE_TEST_SLANGC",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/mise/installs/http-slang/2026.19/bin/slangc"));
        string shaderTool = fixture.RequireFile("LUMYTE_TEST_SHADER_TOOL",
            fixture.Repository + "/tools/shaders/Lumyte.ShaderCompiler/bin/Release/net10.0/Lumyte.ShaderCompiler.dll",
            Path.Combine(Path.GetDirectoryName(fixture.Repository)!, "Lumyte/tools/shaders/Lumyte.ShaderCompiler/bin/Release/net10.0/Lumyte.ShaderCompiler.dll"));
        string dxc = Environment.GetEnvironmentVariable("LUMYTE_TEST_DXC_LIB") ?? Path.Combine(Path.GetDirectoryName(fixture.Repository)!, "Lumyte/artifacts/dev-env/dxc/lib");
        Assert.True(Directory.Exists(dxc), "Set LUMYTE_TEST_DXC_LIB to the prepared DXC plugin directory.");
        fixture.LibraryPath = dxc;
        fixture.Write("src/constants.slang", "#define FIXTURE_VALUE 17\n");
        fixture.Write("src/tiny.slang", """
            #include "constants.slang"
            RWStructuredBuffer<uint> outputBuffer;
            [shader("compute")]
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID) { outputBuffer[id.x] = FIXTURE_VALUE; }
            """);
        fixture.Write("src/Entry.cs", "public sealed class Entry {}");
        fixture.WriteProject("tools/shaders/Slang.targets",
            $"<SlangCompilerPath>{GenerationHookFixture.Xml(compiler)}</SlangCompilerPath><LumyteShaderToolPath>{GenerationHookFixture.Xml(shaderTool)}</LumyteShaderToolPath>",
            "<SlangShader Include='src/tiny.slang' ResourceName='Fixture.RealShader' Targets='wgsl;spirv;dxil' />");
        string first = await fixture.BuildAsync();
        Assert.Contains("Execute stage: msbuild-shader-bundle-v1", first);
        string bundle = Path.Combine(fixture.Root, "obj/Release/net10.0/Slang");
        string[] suffixes = ["lshader", "wgsl", "wgsl.reflection.json", "spv", "spv.reflection.json", "dxil", "dxil.reflection.json"];
        foreach (string suffix in suffixes) { Assert.True(File.Exists(Path.Combine(bundle, "Fixture.RealShader." + suffix))); }
        byte[] original = await File.ReadAllBytesAsync(Path.Combine(bundle, "Fixture.RealShader.lshader"));
        Assert.NotEmpty(original);
        string binary = Path.Combine(fixture.Root, "bin/Release/net10.0/HookFixture.dll");
        var context = new AssemblyLoadContext("shader-hook-inspection", true);
        try
        {
            using Stream stream = File.OpenRead(binary);
            Assembly assembly = context.LoadFromStream(stream);
            Assert.Contains("Fixture.RealShader.lshader", assembly.GetManifestResourceNames());
            using Stream resource = assembly.GetManifestResourceStream("Fixture.RealShader.lshader")!;
            using var bytes = new MemoryStream();
            await resource.CopyToAsync(bytes);
            Assert.Equal(original, bytes.ToArray());
        }
        finally { context.Unload(); }
        Directory.Delete(bundle, true);
        string warm = await fixture.BuildAsync();
        Assert.Contains("Stage cache hit: msbuild-shader-bundle-v1", warm);
        Assert.DoesNotContain("Execute stage: msbuild-shader-bundle-v1", warm);
        Assert.Equal(original, await File.ReadAllBytesAsync(Path.Combine(bundle, "Fixture.RealShader.lshader")));
        fixture.Write("src/constants.slang", "#define FIXTURE_VALUE 29\n");
        string changed = await fixture.BuildAsync();
        Assert.Contains("Execute stage: msbuild-shader-bundle-v1", changed);
        Assert.NotEqual(Convert.ToHexString(SHA256.HashData(original)),
            Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(bundle, "Fixture.RealShader.lshader")))));
        Directory.Delete(bundle, true);
        (int code, string noBuild) = await fixture.CommandAsync(["msbuild", "HookFixture.csproj", "-t:CompileSlangShaders", "-p:NoBuild=true", "-nologo"]);
        Assert.True(code == 0, noBuild);
        Assert.DoesNotContain("Execute stage:", noBuild);
        Assert.False(Directory.Exists(bundle));
        await fixture.AssertBootstrapGuardsAsync();
    }
}

/// <summary>Opt-in boundary for tests requiring already-built repository generation tools and the real Slang SDK.</summary>
public sealed class GenerationHookFactAttribute : FactAttribute
{
    /// <summary>Requires explicit external-tool integration opt-in; enabled runs never substitute fake tools.</summary>
    public GenerationHookFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LUMYTE_RUN_GENERATION_HOOK_TESTS") != "1")
        { Skip = "Set LUMYTE_RUN_GENERATION_HOOK_TESTS=1 and provide prepared generation tools."; }
    }
}

internal sealed class GenerationHookFixture : IDisposable
{
    internal string Root { get; } = Path.Combine(Path.GetTempPath(), "real-generation-hook-" + Guid.NewGuid().ToString("N"));
    internal string Repository { get; }
    internal string? LibraryPath { get; set; }
    private readonly string _dotnet;

    internal GenerationHookFixture()
    {
        string directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "build/Targets/BuildCache.targets")))
        { directory = Path.GetDirectoryName(directory) ?? throw new DirectoryNotFoundException("Repository generation targets not found."); }
        Repository = directory;
        _dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(Root);
        foreach (string relative in new[] { "build/Targets/BuildCache.targets", "tools/shaders/Slang.targets", "tools/markdown/Documentation.Declarations.targets", "global.json" })
        { Write(relative, File.ReadAllText(Path.Combine(Repository, relative))); }
        Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
        // Cold bootstrap guard probes must fingerprint valid local source, but must never build it.
        Write("modules/build/src/Guard.cs", "// Deliberately no engine project: bootstrap is forbidden in guard probes.");
    }

    internal string RequireFile(string variable, params string[] candidates)
    {
        string? configured = Environment.GetEnvironmentVariable(variable);
        string? path = new[] { configured }.Concat(candidates).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
        Assert.True(path is not null, "Provide the already-built tool through " + variable + ".");
        return Path.GetFullPath(path!);
    }

    internal void Write(string relative, string text)
    {
        string file = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    internal void WriteProject(string import, string settings, string items, string? source = null)
    {
        if (source is not null) { Write("src/Entry.cs", source); }
        Write("HookFixture.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework><AssemblyName>HookFixture</AssemblyName>
                <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                <LumyteBuildRepositoryRoot>{Xml(Root)}</LumyteBuildRepositoryRoot>
                <LumyteBuildCacheAssembly>{Xml(typeof(GenerationCacheBridge).Assembly.Location)}</LumyteBuildCacheAssembly>
                <DotNetHostPath>{Xml(_dotnet)}</DotNetHostPath>{settings}
              </PropertyGroup>
              <ItemGroup><Compile Include="src/Entry.cs" />{items}</ItemGroup>
              <Import Project="{import}" />
              <ItemGroup><ProjectReference Remove="@(ProjectReference)" /></ItemGroup>
            </Project>
            """);
    }

    internal async Task<string> BuildAsync()
    {
        (int code, string output) = await CommandAsync(["build", "HookFixture.csproj", "-c", "Release", "--nologo", "-v:minimal"]);
        Assert.True(code == 0, output);
        return output;
    }

    internal async Task AssertBootstrapGuardsAsync()
    {
        (int queryCode, string query) = await CommandAsync(["msbuild", "HookFixture.csproj", "-getProperty:LumyteBuildCacheAssembly", "-p:LumyteBuildCacheAssembly=", "-nologo"]);
        Assert.True(queryCode == 0, query);
        Assert.False(Directory.Exists(Path.Combine(Root, "artifacts/build/cache-engine")));
        foreach (string guard in new[] { "-p:NoBuild=true", "-p:LUMYTE_PREBUILT_CONSUMER=1" })
        {
            (int code, string output) = await CommandAsync(["msbuild", "HookFixture.csproj", "-t:PrepareLumyteBuildCache", "-p:LumyteBuildCacheAssembly=", guard, "-nologo"]);
            Assert.NotEqual(0, code);
            Assert.Contains("NoBuild/prebuilt consumers cannot bootstrap", output);
            Assert.False(Directory.Exists(Path.Combine(Root, "artifacts/build/cache-engine")));
        }
    }

    internal async Task<(int Code, string Output)> CommandAsync(string[] arguments)
    {
        var start = new ProcessStartInfo(_dotnet) { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
        if (LibraryPath is not null)
        {
            string variable = OperatingSystem.IsMacOS() ? "DYLD_LIBRARY_PATH" : "LD_LIBRARY_PATH";
            start.Environment[variable] = LibraryPath + Path.PathSeparator + (Environment.GetEnvironmentVariable(variable) ?? "");
        }
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch
        {
            if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); }
            throw;
        }
        return (process.ExitCode, await stdout + await stderr);
    }

    internal static string Xml(string value) => SecurityElement.Escape(value)!;

    public void Dispose() => Directory.Delete(Root, true);
}

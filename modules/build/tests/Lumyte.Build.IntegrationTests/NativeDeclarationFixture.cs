using System.Text.Json;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;

namespace Lumyte.Build.IntegrationTests;

internal static class NativeDeclarationFixture
{
    internal static string Repository
    {
        get
        {
            string? path = AppContext.BaseDirectory;
            while (path is not null && !File.Exists(Path.Combine(path, "build/_build.csproj"))) { path = Path.GetDirectoryName(path); }
            return path ?? throw new DirectoryNotFoundException();
        }
    }

    internal static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    internal static async Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string project, IReadOnlyDictionary<string, string>? properties = null)
    {
        string[] kinds = ["LumyteCargoBuild", "LumyteCMakeBuild", "LumytePythonBuild", "LumyteNativeInput", "LumyteNativeEnvironment", "LumyteNativeOutput"];
        string path = Path.GetFullPath(project, Repository);
        var args = new List<string> { "msbuild", path, "-nologo", "-getItem:" + string.Join(',', kinds), "-getProperty:Configuration,RuntimeIdentifier,PublishAot,WasmBuildNative" };
        if (properties is not null) { args.AddRange(properties.Select(pair => MSBuildWorker.PropertyArgument(pair.Key, pair.Value))); }
        string output = await ProcessRunner.RunAsync(Dotnet, args, Repository, default);
        using var document = JsonDocument.Parse(output);
        JsonElement data = document.RootElement;
        IEnumerable<EvaluatedNativeItem> items = data.GetProperty("Items").EnumerateObject().SelectMany(kind => kind.Value.EnumerateArray()
            .Select(item => new EvaluatedNativeItem(kind.Name, item.GetProperty("Identity").GetString()!, item.EnumerateObject()
                .Where(pair => pair.Name != "Identity").ToDictionary(pair => pair.Name, pair => pair.Value.GetString() ?? ""))));
        string Property(string name) => data.GetProperty("Properties").GetProperty(name).GetString() ?? "";
        return NativeDeclarationReader.Read(Repository, path, Property("Configuration") is { Length: > 0 } configuration ? configuration : "Release",
            Property("RuntimeIdentifier") is { Length: > 0 } runtime ? runtime : null, items,
            Property("PublishAot") == "true" || Property("WasmBuildNative") == "true");
    }
}

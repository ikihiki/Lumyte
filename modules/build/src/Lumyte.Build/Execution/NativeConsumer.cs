using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Execution;

internal static class NativeConsumer
{
    public static NativeBuildResult[] Results(BuildPlan plan, PlannedAction action)
    {
        if (action.Payload == null)
        {
            return [];
        }

        NativeBuildDefinition[] definitions = JsonSerializer.Deserialize<NativeBuildDefinition[]>(action.Payload) ?? throw new InvalidDataException("Invalid native consumer payload");
        return definitions.Select(definition => NativeBuildWorker.ReadResult(NativeBuildWorker.Rebase(definition, plan.RepositoryRoot))).ToArray();
    }
    public static string? WriteProps(string root, BuildPlan plan, PlannedAction action)
    {
        NativeBuildResult[] results = Results(plan, action);
        if (results.Length == 0)
        {
            return null;
        }

        string path = ArtifactPaths.Resolve(root, "artifacts/build/native-consumers/" + Fingerprint.Hash(action.Id + action.InputKey) + ".props");
        NativeOutputProjectWriter.Write(path, results.Select(r => new NativeBuildResult(r.Outputs.Select(o => o with { Usage = o.Usage.Where(u => u is "Compile" or "Link").ToArray() }).ToArray())), MSBuildWorker.Runtime(plan, action) is { Length: > 0 } runtime ? runtime : "any");
        var document = XDocument.Load(path);
        var group = new XElement("ItemGroup");
        foreach (XElement output in document.Descendants("LumyteResolvedNativeOutput"))
        {
            group.Add(new XElement(output.Element("Usage")!.Value == "Compile" ? "Compile" : "NativeLibrary", new XAttribute("Include", output.Attribute("Include")!.Value)));
        }

        document.Root!.Add(group); document.Save(path);
        return path;
    }
    public static async Task<string> DeploymentRootAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, CancellationToken token)
    {
        if (action.Kind == ActionKind.Publish)
        {
            return ArtifactPaths.Resolve(root, action.OutputDirectories[0]);
        }

        var args = new List<string> { "msbuild", ArtifactPaths.Resolve(root, action.ProjectPath), "-getProperty:TargetDir", "-p:Configuration=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Configuration(plan, action)), "-p:LumyteNativeSkip=true" };
        foreach (KeyValuePair<string, string> p in action.Properties.Where(p => p.Key is not "Configuration" and not "RuntimeIdentifier"))
        {
            args.Add("-p:" + p.Key + "=" + MSBuildWorker.EscapeProperty(p.Value));
        }

        if (MSBuildWorker.Runtime(plan, action) is { } runtime)
        {
            args.Add("-p:RuntimeIdentifier=" + MSBuildWorker.EscapeProperty(runtime));
        }

        string target = (await ProcessRunner.RunAsync(dotnet, args, root, token)).Trim();
        string relative = Path.GetRelativePath(root, Path.GetFullPath(target)).Replace('\\', '/').TrimEnd('/');
        string full = ArtifactPaths.Resolve(root, relative);
        if (!action.OutputDirectories.Any(d => relative == d || relative.StartsWith(d + "/", StringComparison.Ordinal)))
        {
            throw new InvalidDataException("TargetDir outside authorized outputs");
        }

        return full;
    }
    public static async Task PlaceAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, bool remove, CancellationToken token)
    {
        if (action.Worker != "MSBuild" || action.Kind == ActionKind.Verify)
        {
            return;
        }

        NativeBuildResult[] results = Results(plan, action);
        if (results.Length == 0)
        {
            return;
        }

        string target = await DeploymentRootAsync(root, dotnet, plan, action, token);
        string role = action.Kind == ActionKind.Publish ? "Publish" : "Runtime";
        var destinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (NativeResolvedOutput? output in results.SelectMany(r => r.Outputs).Where(o => o.Present && (o.Usage.Contains(role) || (remove && action.Kind == ActionKind.Publish && o.Usage.Contains("Runtime")))))
        {
            string source = ArtifactPaths.Resolve(root, Path.GetRelativePath(root, output.Path!).Replace('\\', '/'));
            string destination = ArtifactPaths.Resolve(target, output.Destination ?? Path.GetFileName(source));
            if (destinations.TryGetValue(destination, out string? prior) && prior != source)
            {
                throw new InvalidDataException("Native destination collision");
            }

            destinations[destination] = source;
        }
        foreach ((string? destination, string? source) in destinations)
        {
            token.ThrowIfCancellationRequested();
            if (remove) { if (File.Exists(destination)) { File.Delete(destination); } continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            string temporary = destination + ".native-" + Guid.NewGuid().ToString("N");
            try { File.Copy(source, temporary); File.Move(temporary, destination, true); }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }
    }
}

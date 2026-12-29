namespace Lumyte.Build;

internal sealed partial class Build
{
    private Task PackAsync() => PackAsync(requirePrebuilt: false);

    private async Task PackAsync(bool requirePrebuilt)
    {
        string output = Path.GetFullPath(Output ?? Path.Combine(ArtifactRoot, "nuget"));
        Directory.CreateDirectory(output);
        string[] projects = (Project is not null ? new[] { ResolveManagedProject(Project) } : Directory.EnumerateFiles(Path.Combine(RootDirectory, "src"), "*.csproj", SearchOption.AllDirectories))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(path => !HostOnly || IsHostProject(path))
            .Where(path => !SkipParleyPackage || Path.GetFileName(path) != "Lumyte.Graphics.Text.Parley.csproj")
            .Where(path => !SkipWgpuPackage || Path.GetFileName(path) != "Lumyte.Graphics.Wgpu.csproj")
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (projects.Length == 0)
        {
            return;
        }

        foreach (string project in projects)
        {
            string relative = Path.GetRelativePath(RepositoryDirectory, project).Replace('\\', '/');
            string staging = Path.Combine(ArtifactRoot, "pack", Planning.Fingerprint.Hash(relative));
            Directory.CreateDirectory(staging);
            var arguments = new List<string> { "pack", project, "--configuration", Configuration, "--no-build", "--no-restore", "--output", staging };
            if (Runtime is not null) { arguments.Add("-p:RuntimeIdentifier=" + Runtime); }
            if (requirePrebuilt || PreparedOutputDirectory is not null)
            {
                await PackPreparedProjectAsync(project, staging).ConfigureAwait(false);
            }
            else
            {
                await CachedProjectDistributionAsync(project, "pack", arguments, staging, invocationNoBuild: NoBuild).ConfigureAwait(false);
            }
            foreach (string package in Directory.EnumerateFiles(staging, "*.nupkg").Concat(Directory.EnumerateFiles(staging, "*.snupkg")))
            { File.Copy(package, Path.Combine(output, Path.GetFileName(package)), true); }
        }
    }
}

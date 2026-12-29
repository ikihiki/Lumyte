namespace Lumyte.Build;

/// <summary>Validates selected native project paths against the canonical repository.</summary>
internal static class NativeProjectScope
{
    /// <summary>Resolves a project without allowing a selected path or symlink to escape the canonical tree.</summary>
    public static string CanonicalProject(string root, string project)
    {
        root = Path.GetFullPath(root);
        string path = Path.GetFullPath(project, root);
        string relative = Path.GetRelativePath(root, path);
        if (Escapes(relative)) { throw new ArgumentException("Native declaration evaluation requires a canonical repository project.", nameof(project)); }
        string physicalRoot = new DirectoryInfo(root).ResolveLinkTarget(true)?.FullName ?? root;
        string physical = physicalRoot;
        foreach (string segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            physical = Path.Combine(physical, segment);
            FileSystemInfo info = Directory.Exists(physical) ? new DirectoryInfo(physical) : new FileInfo(physical);
            if (info.Exists && info.LinkTarget is not null) { physical = info.ResolveLinkTarget(true)!.FullName; }
            if (Escapes(Path.GetRelativePath(physicalRoot, physical)))
            { throw new ArgumentException("Native declaration evaluation cannot traverse a project link outside the canonical tree.", nameof(project)); }
        }
        static bool Escapes(string relativePath) => relativePath == ".." || relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relativePath);
        return path;
    }
}

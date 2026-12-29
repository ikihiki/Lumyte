namespace Lumyte.Build.ArchitectureTests;

internal static class Repository
{
    public static string Root { get; } = FindRoot();
    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Lumyte.slnx")) && Directory.Exists(Path.Combine(directory.FullName, "modules")))
            {
                return directory.FullName;
            }
        }
        throw new DirectoryNotFoundException("The checked-out repository is required for architecture tests.");
    }
}

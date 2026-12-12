using System.Diagnostics;
using Lumyte.Documentation.Site;

string root = Directory.GetCurrentDirectory();
string? commit = Environment.GetEnvironmentVariable("DOCS_COMMIT");
string? browser = null;
string? signalsBrowser = null;
bool publish = false;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--publish-browser")
    {
        publish = true;
        continue;
    }

    if (i + 1 >= args.Length)
    {
        throw new ArgumentException("Expected --root, --commit or --browser-root followed by a value.");
    }

    switch (args[i])
    {
        case "--root": root = Path.GetFullPath(args[++i]); break;
        case "--commit": commit = args[++i]; break;
        case "--browser-root": browser = Path.GetFullPath(args[++i]); break;
        case "--signals-browser-root": signalsBrowser = Path.GetFullPath(args[++i]); break;
        default: throw new ArgumentException("Unknown argument: " + args[i]);
    }
}

if (commit is null)
{
    using Process git = Process.Start(new ProcessStartInfo("git", "rev-parse HEAD") { WorkingDirectory = root, RedirectStandardOutput = true })!;
    commit = git.StandardOutput.ReadToEnd().Trim();
    git.WaitForExit();
    if (git.ExitCode != 0)
    {
        throw new InvalidOperationException("Cannot determine source commit.");
    }
}

if (publish)
{
    if (browser is not null || signalsBrowser is not null)
    {
        throw new ArgumentException("Use --publish-browser or --browser-root, not both.");
    }

    string publication = Path.Combine(root, "artifacts", "documentation-browser");
    if (Directory.Exists(publication))
    {
        if ((File.GetAttributes(publication) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Browser publication must not be a symbolic link.");
        }

        Directory.Delete(publication, true);
    }

    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = root, UseShellExecute = false };
    foreach (string value in new[] { "publish", "samples/Lumyte.Documentation.Drawing2D.Browser", "-c", "Release", "-o", publication })
    {
        start.ArgumentList.Add(value);
    }

    using Process child = Process.Start(start)!;
    child.WaitForExit();
    if (child.ExitCode != 0)
    {
        return child.ExitCode;
    }

    browser = Path.Combine(publication, "wwwroot");
    string signalsPublication = Path.Combine(root, "artifacts", "documentation-signals-browser");
    if (Directory.Exists(signalsPublication))
    {
        if ((File.GetAttributes(signalsPublication) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Signals publication must not be a symbolic link.");
        }

        Directory.Delete(signalsPublication, true);
    }

    var signalsStart = new ProcessStartInfo("dotnet") { WorkingDirectory = root, UseShellExecute = false };
    foreach (string value in new[] { "publish", "samples/Lumyte.Documentation.Signals.Browser", "-c", "Release", "-o", signalsPublication })
    {
        signalsStart.ArgumentList.Add(value);
    }

    using Process signalsChild = Process.Start(signalsStart)!;
    signalsChild.WaitForExit();
    if (signalsChild.ExitCode != 0)
    {
        return signalsChild.ExitCode;
    }

    signalsBrowser = Path.Combine(signalsPublication, "wwwroot");
}

SiteBuilder.Build(root, commit, browser, signalsBrowser);
Console.WriteLine("Built documentation site: " + Path.Combine(root, "artifacts", "documentation-site"));
return 0;

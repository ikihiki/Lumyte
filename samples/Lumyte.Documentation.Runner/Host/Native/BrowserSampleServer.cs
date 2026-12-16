using System.Diagnostics;
using Lumyte.Documentation.Examples;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace Lumyte.Documentation.Runner;

/// <summary>Publishes the Browser profile of this same project and serves its ID-selected page.</summary>
internal static class BrowserSampleServer
{
    internal static async Task<int> RunAsync(string id, string[] arguments)
    {
        int port = 8000;
        if (arguments.Length != 0)
        {
            if (arguments is not ["--port", string value] || !int.TryParse(value, out port) || port is < 1024 or > 65535)
            {
                Console.Error.WriteLine("Browser usage: --id <id> [--port 8000]. Browser samples use page controls, not console arguments.");
                return 1;
            }
        }

        string root = FindRoot();
        string publication = Path.Combine(root, "artifacts", "documentation-browser");
        string? prebuilt = Environment.GetEnvironmentVariable("LUMYTE_DOCUMENTATION_BROWSER_ROOT");
        if (prebuilt is null)
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_PREBUILT_CONSUMER") == "1")
            {
                throw new InvalidOperationException("A prebuilt consumer must supply LUMYTE_DOCUMENTATION_BROWSER_ROOT; it may not compile the Browser profile.");
            }

            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = root, UseShellExecute = false };
            foreach (string argument in new[] { "publish", "samples/Lumyte.Documentation.Runner", "-c", "Release", "-p:LumyteSamplePlatform=Browser", "-m:1", "-o", publication })
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start)!;
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
            {
                return process.ExitCode;
            }
        }

        string wwwroot = prebuilt is null ? Path.Combine(publication, "wwwroot") : Path.GetFullPath(prebuilt);
        if (!File.Exists(Path.Combine(wwwroot, "index.html")) || !File.Exists(Path.Combine(wwwroot, "_framework", "dotnet.js")))
        {
            throw new DirectoryNotFoundException("The unified Browser publication is missing.");
        }

        string origin = "http://127.0.0.1:" + port;
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], ContentRootPath = wwwroot });
        builder.WebHost.UseUrls(origin);
        await using WebApplication application = builder.Build();
        using var files = new PhysicalFileProvider(wwwroot);
        application.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            ContentTypeProvider = new FileExtensionContentTypeProvider(),
        });
        string page = SampleProgramCatalog.BrowserOnlyKeys.Contains(id, StringComparer.Ordinal)
            ? id.Substring("features/".Length).Split('#')[0].Replace(".md", "/index.html", StringComparison.Ordinal)
            : "index.html";
        string kind = SampleProgramCatalog.PreviewKind(id) is string preview ? "&kind=" + preview : string.Empty;
        Console.WriteLine("Sample: " + origin + "/" + page + "?example=" + Uri.EscapeDataString(id) + kind);
        Console.WriteLine("Press Ctrl+C to stop.");
        await application.RunAsync();
        return 0;
    }

    private static string FindRoot()
    {
        foreach (string candidate in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? directory = new(candidate); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "samples", "Lumyte.Documentation.Runner", "Lumyte.Documentation.Runner.csproj")))
                {
                    return directory.FullName;
                }
            }
        }

        throw new DirectoryNotFoundException("Run samples from a Lumyte checkout.");
    }
}

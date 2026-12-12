using Lumyte.Graphics.Text;
using Lumyte.Maps;
using Lumyte.Maps.Mvt;
using Lumyte.Maps.Sample;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop;
using Lumyte.UI.Application.Headless;
using Microsoft.Extensions.DependencyInjection;

if (args.FirstOrDefault() == "--moving-text")
{
    TextRenderingQuality2D quality = TextRenderingQuality2D.Auto;
    if (args.Length is < 5 or > 7
        || (args.Length >= 6 && args[5] is not ("fixed" or "variable"))
        || (args.Length == 7 && (!Enum.TryParse(args[6], true, out quality) || !Enum.IsDefined(quality)))
        || !int.TryParse(args[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int labels)
        || !int.TryParse(args[4], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int frames))
    {
        throw new ArgumentException("Use --moving-text <font-file> <output-directory> <label-count> <moving-frames> [fixed|variable] [auto|fast|high].");
    }

    await MovingTextSample.RunAsync(args[1], args[2], labels, frames, args.Length >= 6 && args[5] == "variable", quality);
    return;
}

if (args.Length == 2 && args[0] == "--fill-comparison")
{
    await FillMethodBenchmark.RunAsync(args[1], backend: Environment.GetEnvironmentVariable("LUMYTE_FILL_BACKEND") ?? "Wgpu");
    return;
}

if (args.Contains("--openfreemap", StringComparer.Ordinal))
{
    await OpenFreeMapSample.RunAsync(args);
    return;
}

bool desktop = args.Contains("desktop", StringComparer.Ordinal);
if (args.Any(argument => argument is not "headless" and not "desktop"))
{
    throw new ArgumentException("Use headless (bounded record-only smoke) or desktop (interactive).");
}

string directory = Path.Combine(Path.GetTempPath(), $"lumyte-maps-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
try
{
    string file = Path.Combine(directory, "fixture.mvt");
    await File.WriteAllBytesAsync(file, LocalFixture.CreateTile());
    var files = new Dictionary<MapTileId, string>();
    for (int zoom = 0; zoom <= 2; zoom++)
    {
        int count = 1 << zoom;
        for (int x = 0; x < count; x++)
        {
            for (int y = 0; y < count; y++)
            {
                files.Add(new(zoom, x, y), file);
            }
        }
    }

    var registration = new LocalMvtRegistration("handmade", "v1", new MapTileLoadProfile("sample"), files);
    UiApplicationBuilder builder = UiApplication.CreateBuilder();
    if (desktop)
    {
        builder.UseDesktop(new() { Title = "Lumyte Maps — hand-authored fixture (no OSM data)", ClientSize = new(512, 256) });
    }
    else
    {
        builder.UseHeadless(new() { ClientSize = new(512, 256) });
    }

    builder.Services.AddMemoryManagement();
    builder.Services.AddSingleton(registration);
    builder.Services.AddResources(resources => resources.UseSource<LocalMvtSource>().AddSourcePipeline<MapTileContent, MvtResourceStage>());
    MapSampleContent? content = null;
    builder.UseContent(services => content = new MapSampleContent(services.GetRequiredService<ResourceManager>(), registration));
    await using UiApplication app = builder.Build();
    Task run = app.RunAsync();
    if (!desktop)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await app.Dispatcher.InvokeAsync(() => content?.AdvanceSmokePath() == true, deadline.Token))
        {
            await Task.Delay(1, deadline.Token);
        }

        await app.StopAsync();
    }

    await run;
    Console.WriteLine(desktop ? "Map sample stopped cleanly." : "Map sample headless spatial path completed: actual tile arrivals, manager reclamation and orderly stop; record-only, no GPU pixel claim.");
}
finally
{
    Directory.Delete(directory, recursive: true);
}

using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Diagnostics.Tests;

/// <summary>Verifies collection from standard .NET instrumentation and scope isolation.</summary>
public sealed partial class TelemetryTests
{
    private static ServiceProvider Build(int capacity = 1024, double ratio = 1)
    {
        var services = new ServiceCollection();
        services.AddLumyteDiagnostics(options =>
        {
            options.Enabled = true;
            options.QueueCapacity = capacity;
            options.TraceSampleRatio = ratio;
            options.AllowedMeterNames = ["Lumyte.Test"];
            options.AllowedActivitySourceNames = ["Lumyte.Test"];
            options.AllowedLogCategoryPrefixes = ["Lumyte.Test"];
        });
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static List<DiagnosticEvent> Drain(DiagnosticTelemetry collector)
    {
        var events = new List<DiagnosticEvent>();
        while (collector.TryRead(out DiagnosticEvent? item))
        {
            events.Add(item!);
        }

        return events;
    }
}

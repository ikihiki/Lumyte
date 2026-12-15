using System.Diagnostics;
using Lumyte.Diagnostics.Sample;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Diagnostics.Tests;

/// <summary>Tests real generated operations, scoped sharing, validation and lifecycle.</summary>
public sealed partial class OperationTests
{
    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddScoped<InputOverrideService>();
        services.AddDiagnosticExecutionPoint<BeforeInputProcessing>("input");
        services.AddDiagnosticSubsystem<InputDiagnostics, BeforeInputProcessing>(new("input", "Input", 1));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static DiagnosticRequest Request() => new(
        "input",
        "override-button",
        new(Guid.NewGuid(), Guid.NewGuid(), default, "developer", null, default),
        new Dictionary<string, DiagnosticValue>
        {
            ["button"] = DiagnosticValue.From("Jump"),
            ["pressed"] = DiagnosticValue.From(true),
            ["duration-ms"] = DiagnosticValue.From(200L),
        },
        new HashSet<DiagnosticPermission> { DiagnosticPermission.OverrideInput },
        Stopwatch.GetTimestamp() + (10 * Stopwatch.Frequency));

    private sealed class ManualClock : TimeProvider
    {
        public long Timestamp { get; set; }

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => Timestamp;
    }
}

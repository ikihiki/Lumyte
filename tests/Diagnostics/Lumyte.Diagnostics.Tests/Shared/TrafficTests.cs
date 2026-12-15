using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Diagnostics.Tests;

/// <summary>Verifies reserved scheduling, trusted traffic classes and bounded deduplication.</summary>
public sealed partial class TrafficTests
{
    private static ServiceProvider Build(ManualClock clock)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddScoped(_ => new TrafficContributor());
        services.AddDiagnosticExecutionPoint<ExecutionPoint>("point");
        services.AddDiagnosticSubsystem<TrafficContributor, ExecutionPoint>(new("traffic", "Traffic", 1));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static DiagnosticRequest Request(string operation, ManualClock clock) => new(
        "traffic",
        operation,
        new(Guid.NewGuid(), Guid.NewGuid(), default, "actor", null, default),
        new Dictionary<string, DiagnosticValue>(),
        new HashSet<DiagnosticPermission> { DiagnosticPermission.Observe },
        clock.Timestamp + 1000);

    private sealed class ExecutionPoint;

    private sealed class TrafficContributor : IDiagnosticContributor
    {
        public List<string> Executed { get; } = [];

        public Action? BeforeReturn { get; set; }

        public void Configure(DiagnosticBuilder builder)
        {
            foreach (DiagnosticOperationTraffic traffic in Enum.GetValues<DiagnosticOperationTraffic>())
            {
                string id = traffic.ToString().ToLowerInvariant();
                builder.Operation(new(id, id, DiagnosticPermission.Observe, [], [], Traffic: traffic), (_, _) =>
                {
                    Executed.Add(id);
                    BeforeReturn?.Invoke();
                    return DiagnosticOperationResult.Success(new Dictionary<string, DiagnosticValue>());
                });
            }
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        public long Timestamp { get; set; }

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => Timestamp;
    }
}

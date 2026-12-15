using Lumyte.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.UI.Navigation.Tests;

/// <summary>Checks real diagnostic jobs and metadata across one capacity-preserving publication.</summary>
public sealed partial class DiagnosticsTests
{
    private static void Capture<T>(IServiceCollection services, Action<T> capture)
        where T : class
    {
        ServiceDescriptor descriptor = services.Single(item => item.ServiceType == typeof(T));
        services.Remove(descriptor);
        services.AddScoped(provider =>
        {
            var instance = (T)descriptor.ImplementationFactory!(provider);
            capture(instance);
            return instance;
        });
    }

    private static Task<DiagnosticOperationResult> CallAsync(NavigationHarness harness, DiagnosticOperationSet operations, Guid session, string operation, Dictionary<string, DiagnosticValue> arguments) => harness.App.Dispatcher.InvokeAsync(() => Call(operations, session, operation, arguments)).AsTask();

    private static DiagnosticOperationResult Call(DiagnosticOperationSet operations, Guid session, string operation, Dictionary<string, DiagnosticValue> arguments) => operations.Invoke(operation, arguments, new(Guid.NewGuid(), session, new(0, 0), "operator", null, CancellationToken.None), new HashSet<DiagnosticPermission> { DiagnosticPermission.Observe, DiagnosticPermission.OverrideInput });

    private static Dictionary<string, DiagnosticValue> Args(params (string Name, object Value)[] arguments) => arguments.ToDictionary(pair => pair.Name, pair => pair.Value is string text ? DiagnosticValue.From(text) : DiagnosticValue.From((long)pair.Value));

    private static IReadOnlyDictionary<string, DiagnosticValue> Success(DiagnosticOperationResult result)
    {
        Assert.True(result.Status == "success", result.Code + ": " + result.Message);
        return result.Values!;
    }
}

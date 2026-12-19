using System.Diagnostics;
using System.Text.Json;
using Lumyte.Diagnostics.Sample;
using Lumyte.Diagnostics.Settings;
using Lumyte.Diagnostics.Transport;
using Lumyte.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Diagnostics.IntegrationTests;

/// <summary>Checks settings operations against an in-memory settings store.</summary>
public sealed partial class SettingsDiagnosticsTests
{
    private static readonly Guid _session = Guid.NewGuid();
    private static readonly HashSet<DiagnosticPermission> _permissions = [DiagnosticPermission.Observe, DiagnosticPermission.Edit];

    private static async Task<ServiceProvider> CreateAsync(Store store)
    {
        PersistedSettingsSource source = await PersistedSettingsSource.LoadAsync(store);
        var services = new ServiceCollection();
        RegisterSettings(services, source);
        Expose(services);
        return services.BuildServiceProvider();
    }

    private static void RegisterSettings(IServiceCollection services, PersistedSettingsSource source)
    {
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddPersistedSettings(source).Build());
        services.AddLumyteDiagnostics(_ => { });
        services.AddSettings(source);
        services.AddPersistedOptions<SettingsDiagnosticModel>("audio")
            .Validate(model => model.Volume is >= 0 and <= 1, "Secret validation details")
            .UseJsonTypeInfo(SettingsDiagnosticJsonContext.Default.SettingsDiagnosticModel);
        services.AddDiagnosticExecutionPoint<BeforeInputProcessing>("input.before-processing");
    }

    private static void Expose(IServiceCollection services)
        => services.AddSettingsDiagnostics<SettingsDiagnosticModel, BeforeInputProcessing>("audio", fields => fields
            .Double("volume", model => model.Volume, (model, value) => model.Volume = value)
            .Boolean("enabled", model => model.Enabled, (model, value) => model.Enabled = value)
            .Int64("count", model => model.Count, (model, value) => model.Count = value)
            .String("device", model => model.Device));

    private static Dictionary<string, DiagnosticValue> Edit() => new()
    {
        ["volume"] = DiagnosticValue.From(0.8),
        ["enabled"] = DiagnosticValue.From(false),
        ["count"] = DiagnosticValue.From(9007199254740993L),
    };

    private static DiagnosticOperationResult Invoke(DiagnosticOperationSet set, string operation, Dictionary<string, DiagnosticValue>? arguments = null, long? revision = null, HashSet<DiagnosticPermission>? permissions = null, CancellationToken cancellationToken = default, Guid? session = null)
        => set.Invoke(operation, arguments ?? [], new(Guid.NewGuid(), session ?? _session, new(0, Stopwatch.GetTimestamp()), "test", revision, cancellationToken), permissions ?? _permissions);

    private static DiagnosticOperationResult Poll(DiagnosticOperationSet set, string id) => Invoke(set, "save-result", new() { ["job-id"] = DiagnosticValue.From(id) });

    private static async Task<DiagnosticOperationResult> WaitAsync(DiagnosticOperationSet set, string id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        DiagnosticOperationResult result;
        do
        {
            result = Poll(set, id);
            if (result.Values!["write-status"].String == "Pending")
            {
                await Task.Delay(5, timeout.Token);
            }
        }
        while (result.Values!["write-status"].String == "Pending");
        return result;
    }

    private static async Task<DiagnosticOperationResult> RemoteInvokeAsync(HttpClient client, Guid session, string operation, Dictionary<string, DiagnosticValue> arguments, long? revision = null)
    {
        var invocation = new OperationInvocation(Guid.NewGuid(), "settings.audio", operation, arguments, revision);
        using var body = new StringContent(JsonSerializer.Serialize(invocation, DiagnosticJson.Context.OperationInvocation), System.Text.Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync($"diagnostics/v1/sessions/{session}/operations", body);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(), DiagnosticJson.Context.DiagnosticOperationResult)!;
    }

    private sealed class Store(byte[]? initial = null) : ISettingsStore
    {
        public byte[]? Bytes { get; private set; } = initial;

        public TaskCompletionSource? Gate { get; init; }

        public bool Fail { get; set; }

        public ValueTask<byte[]?> ReadAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(Bytes);

        public async ValueTask WriteAtomicallyAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
        {
            if (Gate != null)
            {
                await Gate.Task.WaitAsync(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (Fail)
            {
                throw new IOException("Secret storage path");
            }

            Bytes = data.ToArray();
        }
    }
}

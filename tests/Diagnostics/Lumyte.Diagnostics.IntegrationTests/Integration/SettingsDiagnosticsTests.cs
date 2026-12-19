using System.Net.Http.Headers;
using System.Text.Json;
using Lumyte.Diagnostics.Server;
using Lumyte.Diagnostics.Transport;
using Lumyte.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Diagnostics.IntegrationTests;

/// <summary>Checks opt-in settings fields, asynchronous saves and real transport round trips.</summary>
public sealed partial class SettingsDiagnosticsTests
{
    /// <summary>Checks both game transports use the same settings API against a running server.</summary>
    /// <param name="magicOnion">Whether to use StreamingHub.</param>
    /// <returns>The integration test.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsRoundTripAsync(bool magicOnion)
    {
        string gameToken = Guid.NewGuid().ToString("N");
        string operatorToken = Guid.NewGuid().ToString("N");
        await using WebApplication server = DiagnosticServerApplication.Create([], options =>
        {
            options.HttpPort = 0;
            options.MagicOnionPort = 0;
            options.GameToken = gameToken;
            options.OperatorToken = operatorToken;
        });
        await server.StartAsync();
        Uri[] endpoints = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Select(address => new Uri(address)).ToArray();
        var store = new Store();
        PersistedSettingsSource source = await PersistedSettingsSource.LoadAsync(store);
        await using var game = new RemoteGame(endpoints[magicOnion ? 1 : 0], gameToken, magicOnion, services =>
        {
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddPersistedSettings(source).Build());
            services.AddSettings(source);
            services.AddPersistedOptions<SettingsDiagnosticModel>("audio").UseJsonTypeInfo(SettingsDiagnosticJsonContext.Default.SettingsDiagnosticModel);
            Expose(services);
        });
        Guid session = await game.ReadyAsync();
        using var client = new HttpClient { BaseAddress = endpoints[0], Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", operatorToken);
        DiagnosticOperationResult before = await RemoteInvokeAsync(client, session, "read", []);
        Assert.Equal(0.5, before.Values!["volume"].Double);
        Assert.False(before.Values.ContainsKey("secret"));
        DiagnosticOperationResult receipt = await RemoteInvokeAsync(client, session, "save", Edit(), before.Revision);
        string id = receipt.Values!["job-id"].String!;
        DiagnosticOperationResult result;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        do
        {
            result = await RemoteInvokeAsync(client, session, "save-result", new() { ["job-id"] = DiagnosticValue.From(id) });
            if (result.Values!["write-status"].String == "Pending")
            {
                await Task.Delay(10, timeout.Token);
            }
        }
        while (result.Values!["write-status"].String == "Pending");
        Assert.Equal("Saved", result.Values["write-status"].String);
        DiagnosticOperationResult after = await RemoteInvokeAsync(client, session, "read", []);
        Assert.Equal(0.8, after.Values!["volume"].Double);
        Assert.Equal(9007199254740993L, after.Values["count"].Int64);
        Assert.Equal(1, after.Revision);
        Assert.Equal("conflict", (await RemoteInvokeAsync(client, session, "save", Edit(), before.Revision)).Status);
        Assert.Contains("not-for-diagnostics", System.Text.Encoding.UTF8.GetString(store.Bytes!), StringComparison.Ordinal);
        DiagnosticEvent[] events;
        do
        {
            using HttpResponseMessage response = await client.GetAsync($"diagnostics/v1/sessions/{session}/telemetry", timeout.Token);
            response.EnsureSuccessStatusCode();
            events = JsonSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync(timeout.Token), DiagnosticJson.Context.DiagnosticEventArray)!;
            if (!events.Any(item => item.Name == "Settings.save" && item.Fields.GetValueOrDefault("settings.status").String == "Saved"))
            {
                await Task.Delay(20, timeout.Token);
            }
        }
        while (!events.Any(item => item.Name == "Settings.save" && item.Fields.GetValueOrDefault("settings.status").String == "Saved"));
        DiagnosticEvent span = Assert.Single(events, item => item.Name == "Settings.save" && item.Fields.GetValueOrDefault("settings.status").String == "Saved");
        Assert.Contains(events, item => item.Kind == "log" && item.Name == SettingsTelemetry.LogCategoryName && item.TraceId == span.TraceId);
        Assert.Contains(events, item => item.Name == "settings.operations" && item.Fields.GetValueOrDefault("settings.operation").String == "save" && item.Fields.GetValueOrDefault("settings.status").String == "Saved");
        Assert.Contains(events, item => item.Name == "settings.operation.duration");
        Assert.Contains(events, item => item.Name == "settings.write.wait.duration");
        Assert.Contains(events, item => item.Name == "settings.writes.active");
        Assert.Contains(events, item => item.Name == "settings.operations" && item.Fields.GetValueOrDefault("settings.operation").String == "document-load");
        Assert.All(events.Where(item => item.Fields.ContainsKey("settings.operation")), item => Assert.Equal(span.Fields["lumyte.instance.id"].String, item.Fields["lumyte.instance.id"].String));
        Assert.DoesNotContain(events, item => item.Fields.Values.Any(value => value.String?.Contains("not-for-diagnostics", StringComparison.Ordinal) == true));
        store.Fail = true;
        DiagnosticOperationResult failedReceipt = await RemoteInvokeAsync(client, session, "save", Edit(), after.Revision);
        string failedId = failedReceipt.Values!["job-id"].String!;
        do
        {
            result = await RemoteInvokeAsync(client, session, "save-result", new() { ["job-id"] = DiagnosticValue.From(failedId) });
            if (result.Values!["write-status"].String == "Pending")
            {
                await Task.Delay(10, timeout.Token);
            }
        }
        while (result.Values!["write-status"].String == "Pending");
        Assert.Equal("StorageFailure", result.Values["write-status"].String);
        do
        {
            using HttpResponseMessage response = await client.GetAsync($"diagnostics/v1/sessions/{session}/telemetry", timeout.Token);
            response.EnsureSuccessStatusCode();
            events = JsonSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync(timeout.Token), DiagnosticJson.Context.DiagnosticEventArray)!;
            if (!events.Any(item => item.Name == "Settings.save" && item.Fields.ContainsKey("exception.type")))
            {
                await Task.Delay(20, timeout.Token);
            }
        }
        while (!events.Any(item => item.Name == "Settings.save" && item.Fields.ContainsKey("exception.type")));
        DiagnosticEvent failure = Assert.Single(events, item => item.Name == "Settings.save" && item.Fields.ContainsKey("exception.type"));
        Assert.Equal("Error", failure.Value.String);
        Assert.Equal(typeof(IOException).FullName, failure.Fields["exception.type"].String);
        Assert.Equal("Secret storage path", failure.Fields["exception.message"].String);
        Assert.Contains(nameof(Store.WriteAtomicallyAsync), failure.Fields["exception.stacktrace"].String, StringComparison.Ordinal);
        Assert.Contains(events, item => item.Kind == "log" && item.TraceId == failure.TraceId && item.Fields.GetValueOrDefault("exception.message").String == "Secret storage path" && item.Fields.ContainsKey("exception.stacktrace"));
    }
}

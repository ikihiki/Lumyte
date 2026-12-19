using System.Text.Json;
using Lumyte.Diagnostics.Transport;
using Lumyte.Diagnostics.Transport.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Diagnostics.IntegrationTests;

/// <summary>Checks the boundaries between collection, public results and transport implementations.</summary>
public sealed partial class ApiContractTests
{
    /// <summary>Checks malformed responses consistently use the common transport exception.</summary>
    /// <param name="publication">Whether the malformed response is a publication receipt.</param>
    /// <returns>The asynchronous transport check.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MalformedHttpResponsesUseTransportExceptionAsync(bool publication)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using WebApplication app = builder.Build();
        var welcome = new SessionWelcome(Guid.NewGuid(), "secret", [DiagnosticPermission.Observe]);
        app.MapPost("/diagnostics/v1/sessions", () => Results.Json(welcome, DiagnosticJson.Context.SessionWelcome));
        app.MapGet("/diagnostics/v1/sessions/{id}/commands", () => Results.Text("{", "application/json"));
        app.MapPost("/diagnostics/v1/sessions/{id}/messages", () => Results.Text("{", "application/json"));
        app.MapDelete("/diagnostics/v1/sessions/{id}", () => Results.NoContent());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await app.StartAsync(timeout.Token);
        var services = new ServiceCollection();
        services.AddHttpDiagnosticTransport(options =>
        {
            options.BaseAddress = new Uri(app.Urls.Single());
            options.GameToken = "token";
        });
        using ServiceProvider provider = services.BuildServiceProvider();
        IDiagnosticTransportFactory factory = provider.GetRequiredService<IDiagnosticTransportFactory>();
        await using IDiagnosticConnection connection = await factory.OpenAsync(new(Guid.NewGuid(), 1, []), timeout.Token);
        DiagnosticTransportException error;
        if (publication)
        {
            error = await Assert.ThrowsAsync<DiagnosticTransportException>(() => connection.PublishAsync(new(Guid.NewGuid(), welcome.SessionId, DiagnosticMessageKind.Heartbeat, null, null, []), timeout.Token).AsTask());
        }
        else
        {
            await using IAsyncEnumerator<DiagnosticCommand> commands = connection.ReadCommandsAsync(timeout.Token).GetAsyncEnumerator();
            error = await Assert.ThrowsAsync<DiagnosticTransportException>(() => commands.MoveNextAsync().AsTask());
        }

        Assert.IsType<JsonException>(error.InnerException);
    }
}

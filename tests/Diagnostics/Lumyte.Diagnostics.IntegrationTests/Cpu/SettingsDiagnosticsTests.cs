using Lumyte.Diagnostics.Sample;
using Lumyte.Diagnostics.Settings;
using Lumyte.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Diagnostics.IntegrationTests;

/// <summary>Checks settings operations against an in-memory settings store.</summary>
public sealed partial class SettingsDiagnosticsTests
{
    /// <summary>Checks read-only fields and secrets stay out of save schemas.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task PublishesOnlyExplicitFieldsAsync()
    {
        var store = new Store();
        await using ServiceProvider provider = await CreateAsync(store);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        OperationDescriptor read = Assert.Single(set.Catalog, operation => operation.Id == "read");
        OperationDescriptor readTree = Assert.Single(set.Catalog, operation => operation.Id == "read-tree");
        Assert.Equal(1_048_576, Assert.Single(readTree.Results, field => field.Id == "document").MaxLength);
        string document = Invoke(set, "read-tree").Values!["document"].String!;
        Assert.Contains("\"secret\":\"not-for-diagnostics\"", document, StringComparison.Ordinal);
        Assert.Contains("\"sampleRate\":48000", document, StringComparison.Ordinal);
        Assert.DoesNotContain(read.Results, field => field.Id == "secret");
        Assert.Contains(read.Results, field => field.Id == "device");
        Assert.DoesNotContain(Assert.Single(set.Catalog, operation => operation.Id == "save").Arguments, field => field.Id == "device");
        DiagnosticOperationResult snapshot = Invoke(set, "read");
        Assert.IsAssignableFrom<DiagnosticOutputValues>(snapshot.Values);
        Assert.Equal(9007199254740993L, snapshot.Values!["count"].Int64);
        Assert.Equal("Defaults", snapshot.Values["load-status"].String);
        Assert.Equal(0, snapshot.Revision);
        Assert.Equal("forbidden", Invoke(set, "read", permissions: []).Code);
        Assert.Equal("revision-required", Invoke(set, "save", Edit()).Code);
        Assert.Equal("forbidden", Invoke(set, "save", Edit(), 0, [DiagnosticPermission.Observe]).Code);
        Assert.Equal("conflict", Invoke(set, "save", Edit(), 99).Status);
        Assert.Null(store.Bytes);
    }

    /// <summary>Checks a complete nested document can be validated and saved with revision protection.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task SavesCompleteTreeAsync()
    {
        var store = new Store();
        await using ServiceProvider provider = await CreateAsync(store);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        string document = Invoke(set, "read-tree").Values!["document"].String!
            .Replace("\"sampleRate\":48000", "\"sampleRate\":96000", StringComparison.Ordinal)
            .Replace("\"headphones\"", "\"speakers\"", StringComparison.Ordinal);
        var arguments = new Dictionary<string, DiagnosticValue> { ["document"] = DiagnosticValue.From(document) };
        Assert.Equal("invalid-document", Invoke(set, "save-tree", new() { ["document"] = DiagnosticValue.From("{") }, 0).Code);
        Assert.Equal("conflict", Invoke(set, "save-tree", arguments, 2).Status);
        DiagnosticOperationResult receipt = Invoke(set, "save-tree", arguments, 0);
        Assert.Equal("Saved", (await WaitAsync(set, receipt.Values!["job-id"].String!)).Values!["write-status"].String);
        SettingsDiagnosticModel saved = provider.GetRequiredService<IEditableOptions<SettingsDiagnosticModel>>().Current.Value;
        Assert.Equal(96000, saved.Nested.SampleRate);
        Assert.Equal("speakers", saved.Profiles[1]);
    }

    /// <summary>Checks pending saves do not block, bound jobs, preserve hidden fields and cancel before commit.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task PendingSavesAreBoundedAndCancellableAsync()
    {
        var store = new Store { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using ServiceProvider provider = await CreateAsync(store);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        using var cancellation = new CancellationTokenSource();
        DiagnosticOperationResult receipt = Invoke(set, "save", Edit(), 0, cancellationToken: cancellation.Token);
        string id = receipt.Values!["job-id"].String!;
        Assert.Equal("Pending", Poll(set, id).Values!["write-status"].String);
        Assert.Equal("busy", Invoke(set, "save", Edit(), 0).Code);
        Assert.Equal(0.5, Invoke(set, "read").Values!["volume"].Double);
        Assert.Equal("not-found", Invoke(set, "save-result", new() { ["job-id"] = DiagnosticValue.From(id) }, session: Guid.NewGuid()).Code);
        cancellation.Cancel();
        Assert.Equal("Cancelled", (await WaitAsync(set, id)).Values!["write-status"].String);
        Assert.Null(store.Bytes);
        store.Gate.SetResult();
        receipt = Invoke(set, "save", Edit(), 0);
        Assert.Equal("Saved", (await WaitAsync(set, receipt.Values!["job-id"].String!)).Values!["write-status"].String);
        Assert.Equal("not-found", Poll(set, id).Code);
        DiagnosticOperationResult saved = Invoke(set, "read");
        Assert.Equal(0.8, saved.Values!["volume"].Double);
        Assert.Equal(1, saved.Revision);
        Assert.Contains("not-for-diagnostics", System.Text.Encoding.UTF8.GetString(store.Bytes!), StringComparison.Ordinal);
        Assert.Equal("default", saved.Values["device"].String);
        Assert.Equal(0, receipt.Revision);
    }

    /// <summary>Checks failed validation and storage never publish candidate values or error details.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task FailedWritesKeepCommittedSettingsAsync()
    {
        var store = new Store();
        await using ServiceProvider provider = await CreateAsync(store);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        Dictionary<string, DiagnosticValue> invalid = Edit();
        invalid["volume"] = DiagnosticValue.From(2.0);
        DiagnosticOperationResult receipt = Invoke(set, "save", invalid, 0);
        Assert.Equal("ValidationFailed", (await WaitAsync(set, receipt.Values!["job-id"].String!)).Values!["write-status"].String);
        store.Fail = true;
        receipt = Invoke(set, "save", Edit(), 0);
        DiagnosticOperationResult failure = await WaitAsync(set, receipt.Values!["job-id"].String!);
        Assert.Equal("StorageFailure", failure.Values!["write-status"].String);
        Assert.Null(failure.Message);
        Assert.Equal(0, failure.Revision);
        Assert.Equal(0.5, Invoke(set, "read").Values!["volume"].Double);
        Assert.Null(store.Bytes);
    }

    /// <summary>Checks a queued save still detects another writer's committed revision.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task QueuedSaveReportsConflictAsync()
    {
        var store = new Store { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using ServiceProvider provider = await CreateAsync(store);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IEditableOptions<SettingsDiagnosticModel> settings = provider.GetRequiredService<IEditableOptions<SettingsDiagnosticModel>>();
        SettingsEdit<SettingsDiagnosticModel> edit = settings.BeginEdit();
        edit.Value.Volume = 0.9;
        Task<SettingsSaveResult<SettingsDiagnosticModel>> external = settings.SaveAsync(edit);
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        DiagnosticOperationResult receipt = Invoke(set, "save", Edit(), 0);
        Assert.Equal("Pending", Poll(set, receipt.Values!["job-id"].String!).Values!["write-status"].String);
        store.Gate.SetResult();
        Assert.Equal(SettingsSaveStatus.Saved, (await external).Status);
        DiagnosticOperationResult result = await WaitAsync(set, receipt.Values["job-id"].String!);
        Assert.Equal("Conflict", result.Values!["write-status"].String);
        Assert.Equal(1, result.Revision);
        Assert.Equal(0.9, Invoke(set, "read").Values!["volume"].Double);
    }

    /// <summary>Checks game scope disposal cancels incomplete persistence.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task ScopeDisposalCancelsSaveAsync()
    {
        var store = new Store { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using ServiceProvider provider = await CreateAsync(store);
        AsyncServiceScope scope = provider.CreateAsyncScope();
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        DiagnosticOperationResult receipt = Invoke(set, "save", Edit(), 0);
        Assert.Equal("Pending", Poll(set, receipt.Values!["job-id"].String!).Values!["write-status"].String);
        await scope.DisposeAsync();
        Assert.Null(store.Bytes);
        Assert.Equal(0, provider.GetRequiredService<IEditableOptions<SettingsDiagnosticModel>>().Revision);
    }

    /// <summary>Checks protected documents require explicit recovery and are not overwritten.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task ProtectedDocumentRemainsUntouchedAsync()
    {
        byte[] original = System.Text.Encoding.UTF8.GetBytes("{\"documentVersion\":99,\"sections\":{}}");
        var store = new Store(original);
        await using ServiceProvider provider = await CreateAsync(store);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        Assert.Equal("UnsupportedVersion", Invoke(set, "read").Values!["load-status"].String);
        DiagnosticOperationResult receipt = Invoke(set, "save", Edit(), 0);
        Assert.Equal("RecoveryRequired", (await WaitAsync(set, receipt.Values!["job-id"].String!)).Values!["write-status"].String);
        Assert.Equal(original, store.Bytes);
    }

    /// <summary>Checks read-only registrations and rejected definitions.</summary>
    /// <returns>The test completion.</returns>
    [Fact]
    public async Task ReadOnlyAndInvalidDefinitionsAsync()
    {
        var store = new Store();
        PersistedSettingsSource source = await PersistedSettingsSource.LoadAsync(store);
        var services = new ServiceCollection();
        RegisterSettings(services, source);
        services.AddSettingsDiagnostics<SettingsDiagnosticModel, BeforeInputProcessing>("audio", fields => fields.Double("volume", model => model.Volume));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var set = new DiagnosticOperationSet(scope.ServiceProvider.GetRequiredService<SettingsDiagnostics<SettingsDiagnosticModel>>());
        Assert.Equal(["read-tree", "save-tree", "save-result", "read"], set.Catalog.Select(operation => operation.Id));
        Assert.Throws<ArgumentException>(() => services.AddSettingsDiagnostics<SettingsDiagnosticModel, BeforeInputProcessing>("other", fields => fields.Double("volume", model => model.Volume)));
        var fields = new SettingsDiagnosticFields<SettingsDiagnosticModel>();
        Assert.Throws<ArgumentException>(() => fields.String("load-status", model => model.Device));
        fields.Double("volume", model => model.Volume);
        Assert.Throws<ArgumentException>(() => fields.Boolean("volume", model => model.Enabled));
        fields.Seal();
        Assert.Throws<ArgumentException>(() => fields.Boolean("enabled", model => model.Enabled));
    }
}

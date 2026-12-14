using System.Collections.Concurrent;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;
using Lumyte.Input.Processing;
using Lumyte.Input.Settings;
using Lumyte.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies input settings against the real persistence service.</summary>
public sealed partial class SettingsIntegrationTests
{
    private static async Task SaveRebindAndRestartAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            using ServiceProvider provider = CreateProvider(path);
            IEditableOptions<InputActionSettings> options = provider.GetRequiredService<IEditableOptions<InputActionSettings>>();
            var actions = new ActionSystem(InputSettingsConverter.BuildProfile(options.Current.Value));
            var correction = new CorrectingInputSource(new EmptySource(), _ => [], () => TimeSpan.Zero);
            var coordinator = new InputSettingsCoordinator(provider.GetRequiredService<IEditableOptions<InputProcessingSettings>>(), options, correction, actions);
            coordinator.QueueCommittedSettings();
            actions.QueueContextActivation("game");
            actions.Advance(ReadOnlyMemory<InputRecord>.Empty, TimeSpan.Zero);
            RebindSession session = actions.BeginRebind("jump-key", new RebindOptions(TimeSpan.FromSeconds(5)));
            actions.Advance(new[] { new InputRecord(new InputDeviceId(1), 1, TimeSpan.Zero, new KeyData(Key.J, true, false)) }, TimeSpan.Zero);
            SettingsSaveResult<InputActionSettings> result = await coordinator.SaveRebindAsync(session, RebindConflictPolicy.Reject);
            Assert.Equal(SettingsSaveStatus.Saved, result.Status);
            Assert.Equal(InputControl.ForKey(Key.Space), actions.ExportProfile().Bindings[0].Control);
            coordinator.QueueCommittedSettings();
            Assert.Equal(InputControl.ForKey(Key.Space), actions.ExportProfile().Bindings[0].Control);
            actions.Advance(ReadOnlyMemory<InputRecord>.Empty, TimeSpan.Zero);
            Assert.Equal(InputControl.ForKey(Key.J), actions.ExportProfile().Bindings[0].Control);
            Assert.True(session.IsComplete);
            using ServiceProvider restarted = CreateProvider(path);
            InputActionSettings restored = restarted.GetRequiredService<IEditableOptions<InputActionSettings>>().Current.Value;
            Assert.Equal("J", restored.Bindings[0].Control);
            Assert.Equal(InputControl.ForKey(Key.J), InputSettingsConverter.BuildProfile(restored).Bindings[0].Control);
            Assert.DoesNotContain("DeviceId", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static Task RunAffineAsync(Func<Task> test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            using var queue = new BlockingCollection<(SendOrPostCallback Callback, object? State)>();
            SynchronizationContext.SetSynchronizationContext(new InputSynchronizationContext(queue));
            try
            {
                Task execution = test();
                _ = execution.ContinueWith(_ => queue.CompleteAdding(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                foreach ((SendOrPostCallback Callback, object? State) work in queue.GetConsumingEnumerable())
                {
                    work.Callback(work.State);
                }

                execution.GetAwaiter().GetResult();
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        })
        { IsBackground = true };
        thread.Start();
        return completion.Task;
    }

    private static ServiceProvider CreateProvider(string path)
    {
        var configuration = new ConfigurationManager();
        var source = new PersistedJsonFileSource(path);
        configuration.AddPersistedJsonFile(source);
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddSettings(source);
        services.AddInputSettings();
        services.Configure<InputActionSettings>(settings =>
        {
            settings.Actions.Add(new ActionSettings { Id = "jump" });
            settings.Contexts.Add(new ContextSettings { Id = "game" });
            settings.Bindings.Add(new BindingSettings { Id = "jump-key", ActionId = "jump", ContextId = "game" });
        });
        ServiceProvider provider = services.BuildServiceProvider();
        provider.GetRequiredService<ISettingsDocument>().ValidateRegisteredSettings();
        return provider;
    }

    private sealed class InputSynchronizationContext(BlockingCollection<(SendOrPostCallback Callback, object? State)> queue) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) => queue.Add((callback, state));
    }

    private sealed class EmptySource : IInputSource
    {
        public void Initialize(IInputDeviceRegistry registry)
        {
        }

        public void Update()
        {
        }

        public void Shutdown()
        {
        }

        public void Dispose()
        {
        }
    }
}

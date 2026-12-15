using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;
using Lumyte.Input.Processing;
using Lumyte.Input.Settings;
using Lumyte.Settings;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies input settings against the real persistence service.</summary>
public sealed partial class SettingsIntegrationTests
{
    /// <summary>Verifies saved rebinds apply on a tick and survive restart.</summary>
    /// <returns>The affine input-thread test.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public Task SavedRebindAppliesAtBoundaryAndSurvivesRestartAsync()
        => RunAffineAsync(SaveRebindAndRestartAsync);

    /// <summary>Verifies a capture cannot overwrite settings committed by another editor.</summary>
    /// <returns>The asynchronous affine test.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public Task RebindRefusesAChangedCommittedRevisionAsync()
        => RunAffineAsync(async () =>
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                using ServiceProvider provider = CreateProvider(Path.Combine(directory, "settings.json"));
                IEditableOptions<InputActionSettings> options = provider.GetRequiredService<IEditableOptions<InputActionSettings>>();
                var actions = new ActionSystem(InputSettingsConverter.BuildProfile(options.Current.Value));
                var source = new CorrectingInputSource(new EmptySource(), _ => [], () => TimeSpan.Zero);
                var coordinator = new InputSettingsCoordinator(provider.GetRequiredService<IEditableOptions<InputProcessingSettings>>(), options, source, actions);
                coordinator.QueueCommittedSettings();
                actions.QueueContextActivation("game");
                actions.Advance(ReadOnlyMemory<InputRecord>.Empty, TimeSpan.Zero);
                RebindSession session = actions.BeginRebind("jump-key", new RebindOptions(TimeSpan.FromSeconds(1)));
                actions.Advance(new[] { new InputRecord(new InputDeviceId(1), 1, TimeSpan.Zero, new KeyData(Key.J, true, false)) }, TimeSpan.Zero);
                SettingsEdit<InputActionSettings> edit = options.BeginEdit();
                edit.Value.Bindings[0].Control = "K";
                Assert.Equal(SettingsSaveStatus.Saved, (await options.SaveAsync(edit)).Status);
                Assert.Equal(SettingsSaveStatus.Conflict, (await coordinator.SaveRebindAsync(session, RebindConflictPolicy.Allow)).Status);
                Assert.Equal("K", options.Current.Value.Bindings[0].Control);
                Assert.Equal(InputControl.ForKey(Key.Space), actions.ExportProfile().Bindings[0].Control);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        });

    /// <summary>Verifies queued or applied settings cannot be overwritten by an older capture.</summary>
    /// <param name="applyBeforeSave">Whether to apply the replacement before saving the stale capture.</param>
    /// <returns>The asynchronous affine test.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RebindRefusesReplacedSourceProfileAsync(bool applyBeforeSave)
        => RunAffineAsync(async () =>
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "settings.json");
            try
            {
                using ServiceProvider provider = CreateProvider(path);
                IEditableOptions<InputActionSettings> options = provider.GetRequiredService<IEditableOptions<InputActionSettings>>();
                var actions = new ActionSystem(InputSettingsConverter.BuildProfile(options.Current.Value));
                var source = new CorrectingInputSource(new EmptySource(), _ => [], () => TimeSpan.Zero);
                var coordinator = new InputSettingsCoordinator(provider.GetRequiredService<IEditableOptions<InputProcessingSettings>>(), options, source, actions);
                coordinator.QueueCommittedSettings();
                actions.QueueContextActivation("game");
                actions.Advance(ReadOnlyMemory<InputRecord>.Empty, TimeSpan.Zero);
                RebindSession stale = actions.BeginRebind("jump-key", new RebindOptions(TimeSpan.FromSeconds(1)));
                actions.Advance(new[] { new InputRecord(new InputDeviceId(1), 1, TimeSpan.Zero, new KeyData(Key.J, true, false)) }, TimeSpan.Zero);

                SettingsEdit<InputActionSettings> edit = options.BeginEdit();
                edit.Value.Actions[0].Sensitivity = 0.75f;
                edit.Value.Bindings[0].Control = "K";
                Assert.Equal(SettingsSaveStatus.Saved, (await options.SaveAsync(edit)).Status);
                long revision = options.Revision;
                string savedDocument = File.ReadAllText(path);
                coordinator.QueueCommittedSettings();
                Assert.Equal(1, actions.ExportProfile().Actions[0].Sensitivity);
                if (applyBeforeSave)
                {
                    actions.Advance(ReadOnlyMemory<InputRecord>.Empty, TimeSpan.Zero);
                }

                Assert.Equal(SettingsSaveStatus.Conflict, (await coordinator.SaveRebindAsync(stale, RebindConflictPolicy.Allow)).Status);
                Assert.Equal(revision, options.Revision);
                Assert.Equal(savedDocument, File.ReadAllText(path));
                Assert.Equal(0.75f, options.Current.Value.Actions[0].Sensitivity);
                Assert.Equal("K", options.Current.Value.Bindings[0].Control);

                actions.Advance(ReadOnlyMemory<InputRecord>.Empty, TimeSpan.Zero);
                Assert.True(stale.IsComplete);
                Assert.Equal(0.75f, actions.ExportProfile().Actions[0].Sensitivity);
                RebindSession current = actions.BeginRebind("jump-key", new RebindOptions(TimeSpan.FromSeconds(1)));
                actions.Advance(
                    new[]
                    {
                        new InputRecord(new InputDeviceId(1), 2, TimeSpan.Zero, new KeyData(Key.J, false, false)),
                        new InputRecord(new InputDeviceId(1), 3, TimeSpan.Zero, new KeyData(Key.J, true, false)),
                    },
                    TimeSpan.Zero);
                Assert.Equal(SettingsSaveStatus.Saved, (await coordinator.SaveRebindAsync(current, RebindConflictPolicy.Allow)).Status);
                Assert.Equal(0.75f, options.Current.Value.Actions[0].Sensitivity);
                Assert.Equal("J", options.Current.Value.Bindings[0].Control);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        });
}

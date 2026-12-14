using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;
using Lumyte.Input.Settings;
using Lumyte.Settings;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies input settings against the real persistence service.</summary>
public sealed partial class SettingsIntegrationTests
{
    /// <summary>Verifies invalid saves leave revision, file and runtime unchanged.</summary>
    /// <returns>The asynchronous save operation.</returns>
    [Fact]
    public async Task InvalidSaveLeavesCommittedProfileUnchangedAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            using ServiceProvider provider = CreateProvider(path);
            IEditableOptions<InputActionSettings> options = provider.GetRequiredService<IEditableOptions<InputActionSettings>>();
            SettingsEdit<InputActionSettings> edit = options.BeginEdit();
            edit.Value.Bindings[0].Control = "999";
            long revision = options.Revision;
            SettingsSaveResult<InputActionSettings> result = await options.SaveAsync(edit);
            Assert.Equal(SettingsSaveStatus.ValidationFailed, result.Status);
            Assert.Equal(revision, options.Revision);
            Assert.Equal("Space", options.Current.Value.Bindings[0].Control);
            Assert.False(File.Exists(path));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Verifies calibration and gesture dimensions are independently persisted.</summary>
    /// <returns>The asynchronous save operation.</returns>
    [Fact]
    public async Task ProcessingSettingsSaveAndReloadAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            using ServiceProvider provider = CreateProvider(path);
            IEditableOptions<InputProcessingSettings> options = provider.GetRequiredService<IEditableOptions<InputProcessingSettings>>();
            SettingsEdit<InputProcessingSettings> edit = options.BeginEdit();
            edit.Value.DeviceProfiles["Controller"] = new DeviceCorrectionSettings
            {
                DeadZone = 0.3f,
                CenterX = 0.1f,
            };
            edit.Value.TouchRadius = 120;
            Assert.Equal(SettingsSaveStatus.Saved, (await options.SaveAsync(edit)).Status);
            using ServiceProvider restarted = CreateProvider(path);
            InputProcessingSettings restored = restarted.GetRequiredService<IEditableOptions<InputProcessingSettings>>().Current.Value;
            Assert.Equal(120, restored.TouchRadius);
            Assert.Equal(0.3f, restored.DeviceProfiles["Controller"].DeadZone);
            Assert.Equal("Space", restarted.GetRequiredService<IEditableOptions<InputActionSettings>>().Current.Value.Bindings[0].Control);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Verifies inherited local definitions survive persistence and invalid cycles cannot be saved.</summary>
    /// <returns>The asynchronous persistence operation.</returns>
    [Fact]
    public async Task ContextInheritanceSaveAndReloadAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            using ServiceProvider provider = CreateProvider(path);
            IEditableOptions<InputActionSettings> options = provider.GetRequiredService<IEditableOptions<InputActionSettings>>();
            SettingsEdit<InputActionSettings> edit = options.BeginEdit();
            edit.Value.Actions.Clear();
            edit.Value.Contexts =
            [
                new ContextSettings { Id = "common", Actions = [new ActionSettings { Id = "jump" }] },
                new ContextSettings { Id = "game", ParentId = "common" },
            ];
            edit.Value.Bindings[0].ContextId = "common";
            SettingsSaveResult<InputActionSettings> saved = await options.SaveAsync(edit);
            Assert.Equal(SettingsSaveStatus.Saved, saved.Status);
            long revision = options.Revision;
            string committed = await File.ReadAllTextAsync(path);
            SettingsEdit<InputActionSettings> invalid = options.BeginEdit();
            invalid.Value.Contexts[0].ParentId = "game";
            SettingsSaveResult<InputActionSettings> rejected = await options.SaveAsync(invalid);
            Assert.Equal(SettingsSaveStatus.ValidationFailed, rejected.Status);
            Assert.Equal(revision, options.Revision);
            Assert.Equal(committed, await File.ReadAllTextAsync(path));
            using ServiceProvider restarted = CreateProvider(path);
            InputActionSettings current = restarted.GetRequiredService<IEditableOptions<InputActionSettings>>().Current.Value;
            Assert.Equal("common", current.Contexts[1].ParentId);
            ActionProfile profile = InputSettingsConverter.BuildProfile(current);
            var system = new ActionSystem(profile);
            system.QueueContextActivation("game");
            system.Advance(new InputRecord[] { new(new InputDeviceId(1), 1, TimeSpan.Zero, new KeyData(Key.Space, true, false)) }, TimeSpan.Zero);
            Assert.Equal(1, system.GetState("jump").Value.X);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}

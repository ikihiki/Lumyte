using System.Collections.Immutable;
using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Exercises declared leaf producers and prepared consumer output projection.</summary>
public sealed class CommandProducerTests
{
    /// <summary>Ignores generated Python caches while preserving actual tool source identities.</summary>
    [Fact]
    public async Task ToolIdentityExcludesPythonBytecodeButIncludesSourceAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-tool-inputs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string tool = Path.Combine(root, "tool.py");
            await File.WriteAllTextAsync(tool, "print(1)");
            var definition = new NativeBuildDefinition("python", "Command", root, Path.Combine(root, "consumer.csproj"), root, "Release", "",
                new Dictionary<string, string> { ["Executable"] = tool, ["ToolInputs"] = JsonSerializer.Serialize(new[] { root }) }, [], [], []);
            string[] identity = CommandNativeWorker.ToolchainIdentity(definition).ToArray();
            Directory.CreateDirectory(Path.Combine(root, "__pycache__"));
            await File.WriteAllTextAsync(Path.Combine(root, "__pycache__/tool.pyc"), "generated");
            await File.WriteAllTextAsync(Path.Combine(root, "tool.pyc"), "generated");
            Assert.Equal(identity, CommandNativeWorker.ToolchainIdentity(definition));
            await File.AppendAllTextAsync(tool, "\nprint(2)");
            Assert.NotEqual(identity, CommandNativeWorker.ToolchainIdentity(definition));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Rejects changed tool bytes after a native worker exits and before storing artifacts.</summary>
    [Fact]
    public async Task NativeToolMutationCannotPopulateOriginalKeyAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-mutating-tool-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        try
        {
            string tool = Path.Combine(root, "producer");
            await File.WriteAllTextAsync(tool, "original tool");
            var definition = new NativeBuildDefinition("mutating", "Command", root, Path.Combine(root, "src/consumer.csproj"), Path.Combine(root, "src"), "Release", "",
                new Dictionary<string, string> { ["Executable"] = tool }, [], [], []);
            string key = NativeBuildWorker.GetInputKey(definition);
            var action = new PlannedAction("native:" + key, ActionKind.Build, "src/consumer.csproj", "Release", key, [], [])
            { Worker = "Command", Payload = JsonSerializer.Serialize(definition), OutputDirectories = ["artifacts/output"] };
            var plan = new BuildPlan(1, "manual", "manual", Fingerprint.Compute([]), [action]) { RepositoryRoot = root };
            await Assert.ThrowsAsync<InvalidDataException>(() => new PlanExecutor(root, nativeWorker: new MutatingToolWorker(root, tool)).ExecuteAsync(plan, [action.Id], default));
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/build/cache/entries", key)));
        }
        finally { Directory.Delete(root, true); }
    }
    /// <summary>Absolute host tools keep their identity when a snapshot is rebased into the tool's canonical checkout.</summary>
    [Fact]
    public void AbsoluteHostToolsKeepIdentityAcrossSnapshotRebase()
    {
        string parent = Path.Combine(Path.GetTempPath(), "command-rebase-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(parent, "canonical");
        string snapshot = Path.Combine(parent, "snapshot", "deep", "tree");
        try
        {
            foreach (string directory in new[] { root, snapshot })
            {
                Directory.CreateDirectory(Path.Combine(directory, "src"));
                File.WriteAllText(Path.Combine(directory, "src/Consumer.csproj"), "<Project/>");
                File.WriteAllText(Path.Combine(directory, "src/input"), "same input");
            }
            Directory.CreateDirectory(Path.Combine(root, "tools"));
            string tool = Path.Combine(root, "tools/host-tool");
            File.WriteAllText(tool, "host tool");
            var definition = new NativeBuildDefinition("fixture", "Command", snapshot, Path.Combine(snapshot, "src/Consumer.csproj"),
                Path.Combine(snapshot, "src"), "Release", "", new Dictionary<string, string>
                { ["Executable"] = tool, ["ToolInputs"] = JsonSerializer.Serialize(new[] { tool }) }, [], [], []);
            Assert.Equal(NativeBuildWorker.GetInputKey(definition), NativeBuildWorker.GetInputKey(NativeBuildWorker.Rebase(definition, root)));
        }
        finally { if (Directory.Exists(parent)) { Directory.Delete(parent, true); } }
    }

    private sealed class MutatingToolWorker(string root, string tool) : IBuildActionWorker
    {
        public async Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.Combine(root, "artifacts/output"));
            await File.WriteAllTextAsync(Path.Combine(root, "artifacts/output/binary"), "built", cancellationToken);
            await File.AppendAllTextAsync(tool, "changed", cancellationToken);
        }
    }

    /// <summary>Restores an executable producer without running it and rejects changed tools before reuse.</summary>
    [Theory]
    [InlineData("Command")]
    [InlineData("Python")]
    public async Task CommandCacheRestoresInventoryAndChecksActualToolsAsync(string kind)
    {
        if (OperatingSystem.IsWindows()) { return; }
        string root = Path.Combine(Path.GetTempPath(), "lumyte-command-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        try
        {
            string tool = Path.Combine(root, "producer");
            await File.WriteAllTextAsync(tool, "#!/bin/sh\nprintf built >> counter\nmkdir -p \"$1\"\nprintf helper > \"$1/helper\"\nchmod 755 \"$1/helper\"\n");
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var options = new Dictionary<string, string>
            {
                ["Executable"] = tool,
                ["Arguments"] = JsonSerializer.Serialize(new[] { "{output}" }),
                ["OutputFiles"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["helper"] = "helper" }),
                ["ConstantProperties"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["LumyteShaderPrepared"] = "true" })
            };
            var definition = new NativeBuildDefinition("helper", kind, root, Path.Combine(root, "src/consumer.csproj"), Path.Combine(root, "src"), "Release", "", options, [], [],
                [new("helper", "Artifact", ["Runtime", "Resource", "Link"], true, "helper")]);
            string key = NativeBuildWorker.GetInputKey(definition);
            var consumerOptions = options.ToDictionary(pair => pair.Key, pair => pair.Value);
            consumerOptions["OriginalOutputs"] = JsonSerializer.Serialize(new[] { "artifacts/another-consumer/helper" });
            Assert.Equal(key, NativeBuildWorker.GetInputKey(definition with { Options = consumerOptions }));
            string output = Path.GetRelativePath(root, NativeBuildWorker.GetOutputDirectory(definition)).Replace('\\', '/');
            var action = new PlannedAction("native:" + key, ActionKind.Build, "src/consumer.csproj", "Release", key, [], [])
            {
                Worker = kind,
                Payload = JsonSerializer.Serialize(definition),
                OutputDirectories = [output]
            };
            var plan = new BuildPlan(1, "manual", "manual", Fingerprint.Compute([]), [action]) { RepositoryRoot = root };
            var executor = new PlanExecutor(root, nativeWorker: new NativeBuildWorker());
            await executor.ExecuteAsync(plan, [action.Id], default);
            Directory.Delete(Path.Combine(root, output), true);
            await executor.ExecuteAsync(plan, [action.Id], default);
            Assert.Equal("built", await File.ReadAllTextAsync(Path.Combine(root, "counter")));
            NativeBuildResult restored = NativeBuildWorker.ReadResult(definition);
            Assert.True((File.GetUnixFileMode(restored.Artifacts["helper"]) & UnixFileMode.UserExecute) != 0);

            var managed = new PlannedAction("consumer", ActionKind.Build, "src/consumer.csproj", "Release", key, [action.Id], [])
            {
                Payload = JsonSerializer.Serialize(new[] { definition }),
                OutputDirectories = ["bin"],
                Properties = ImmutableDictionary<string, string>.Empty.Add("RuntimeIdentifier", "browser-wasm")
            };
            var props = XDocument.Load(NativeConsumer.WriteProps(root, plan, managed)!);
            Assert.Single(props.Descendants("NativeFileReference"));
            Assert.Equal("helper", Assert.Single(props.Descendants("EmbeddedResource")).Element("LogicalName")!.Value);
            Assert.Equal("true", Assert.Single(props.Descendants("LumyteShaderPrepared")).Value);
            PlannedAction parent = managed with
            {
                Id = "parent",
                Payload = null,
                PrerequisiteIds = [managed.Id],
                DeploymentPrerequisiteIds = [managed.Id],
                OutputDirectories = ["parent-bin"],
            };
            BuildPlan transitive = plan with { Actions = [action, managed, parent] };
            var inherited = XDocument.Load(NativeConsumer.WriteProps(root, transitive, parent)!);
            Assert.Single(inherited.Descendants("NativeFileReference"));
            Assert.Empty(inherited.Descendants("EmbeddedResource"));
            Assert.Empty(inherited.Descendants("Compile"));
            Assert.Empty(inherited.Descendants("LumyteShaderPrepared"));

            await File.AppendAllTextAsync(tool, "# changed tool\n");
            await Assert.ThrowsAsync<InvalidDataException>(() => executor.ExecuteAsync(plan, [action.Id], default));
            Assert.Equal("built", await File.ReadAllTextAsync(Path.Combine(root, "counter")));
        }
        finally { Directory.Delete(root, true); }
    }
}

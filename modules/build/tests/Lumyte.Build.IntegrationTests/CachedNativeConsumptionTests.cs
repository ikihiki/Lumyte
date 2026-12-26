using System.Text.Json;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Native artifact consumption is independent of the environment that produced its verified bytes.</summary>
public sealed class CachedNativeConsumptionTests
{
    /// <summary>Live native operations retain environment guards, while cached deployment uses the exact bound producer entry.</summary>
    [Fact]
    public async Task CachedDeploymentDoesNotReplayProducerEnvironmentOrToolsAsync()
    {
        if (OperatingSystem.IsWindows()) { return; }
        string root = Path.Combine(Path.GetTempPath(), "cached-native-consumption-" + Guid.NewGuid().ToString("N"));
        string environment = "LUMYTE_NATIVE_CONSUME_" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.Combine(root, "native"));
        Environment.SetEnvironmentVariable(environment, "producer");
        try
        {
            string project = Path.Combine(root, "Consumer.csproj"), tool = Path.Combine(root, "tool.sh");
            File.WriteAllText(project, "<Project/>");
            File.WriteAllText(Path.Combine(root, "native/input.txt"), "input");
            File.WriteAllText(tool, "#!/bin/sh\nset -eu\nprintf cached-payload > \"$1\"\n");
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var definition = new NativeBuildDefinition("producer", "Command", root, project, Path.Combine(root, "native"), "Release", "linux-x64",
                new Dictionary<string, string>
                {
                    ["Executable"] = tool,
                    ["Arguments"] = JsonSerializer.Serialize(new[] { "{output}/payload.bin" }),
                    ["OutputFiles"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["Library"] = "payload.bin" }),
                }, [], [new NativeEnvironment(environment, true, Fingerprint.Hash("producer"))],
                [new NativeOutput("Library", "Artifact", ["Runtime", "Publish"], true, "native/payload.bin")]);
            string key = NativeBuildWorker.GetInputKey(definition);
            await new NativeBuildWorker().RunAsync(definition);
            var producer = new PlannedAction("native:" + key, ActionKind.Build, "Consumer.csproj", "Release", key, [], [])
            { Worker = "Command", Payload = JsonSerializer.Serialize(definition), OutputDirectories = ["artifacts/native/" + key + "/outputs"] };
            NativeBuildDefinition alias = definition with { Id = "consumer-alias" };
            var consumer = new PlannedAction("build:consumer", ActionKind.Build, "Consumer.csproj", "Release", new string('a', 64), [producer.Id], [])
            { Payload = JsonSerializer.Serialize(new[] { alias }), HasEvaluatedDeploymentEdges = true, OutputDirectories = ["artifacts/managed"] };
            var plan = new BuildPlan(1, "base", "head", "source", [producer, consumer]) { RepositoryRoot = root };
            Environment.SetEnvironmentVariable(environment, "consumer");
            InvalidOperationException live = Assert.Throws<InvalidOperationException>(() => NativeBuildWorker.ReadResult(definition));
            Assert.Contains("Native environment changed", live.Message);
            File.Delete(tool);
            string output = Path.Combine(root, "artifacts/consume");
            await NativeDeployment.PlaceCachedPublicationAsync(root, plan, consumer, output);
            Assert.Equal("cached-payload", File.ReadAllText(Path.Combine(output, "native/payload.bin")));
            Assert.Throws<InvalidDataException>(() => NativeBuildWorker.ReadCachedResult(definition, "../escape"));
            PlannedAction wrongOutput = producer with { OutputDirectories = ["artifacts/native/" + new string('b', 64) + "/outputs"] };
            await Assert.ThrowsAsync<InvalidDataException>(() => NativeDeployment.PlaceCachedPublicationAsync(root,
                plan with { Actions = [wrongOutput, consumer] }, consumer, Path.Combine(root, "artifacts/rejected-output")));
            NativeBuildDefinition wrongDeclaration = alias with { Configuration = "Debug" };
            PlannedAction wrongConsumer = consumer with { Payload = JsonSerializer.Serialize(new[] { wrongDeclaration }) };
            await Assert.ThrowsAsync<InvalidDataException>(() => NativeDeployment.PlaceCachedPublicationAsync(root,
                plan with { Actions = [producer, wrongConsumer] }, wrongConsumer, Path.Combine(root, "artifacts/rejected-declaration")));
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/rejected-output")));
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/rejected-declaration")));
        }
        finally
        {
            Environment.SetEnvironmentVariable(environment, null);
            Directory.Delete(root, true);
        }
    }
}

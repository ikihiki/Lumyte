using System.Collections.Immutable;
using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Shares producer identity discovery only within one native consumer operation.</summary>
public sealed class NativeConsumerIdentityTests
{
    /// <summary>Repeated consumer aliases discover one producer once, while subsequent operations revalidate inputs and environment.</summary>
    [Fact]
    public void ProjectionDiscoversEachProducerOnceWithoutCachingAcrossCalls()
    {
        if (OperatingSystem.IsWindows()) { return; }
        string root = Path.Combine(Path.GetTempPath(), "native-consumer-identity-" + Guid.NewGuid().ToString("N"));
        string environment = "LUMYTE_IDENTITY_" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.Combine(root, "native"));
        Environment.SetEnvironmentVariable(environment, "prepared");
        try
        {
            string tool = Path.Combine(root, "cargo"), counter = Path.Combine(root, "metadata-count");
            File.WriteAllText(tool, "#!/bin/sh\nset -eu\nprintf x >> metadata-count\nprintf '{\"packages\":[]}'\n");
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            string input = Path.Combine(root, "native/Cargo.toml");
            File.WriteAllText(input, "fixture");
            var definition = new NativeBuildDefinition("producer", "Cargo", root, Path.Combine(root, "consumer.csproj"),
                input, "Release", "linux-x64", new Dictionary<string, string> { ["CargoExecutable"] = tool }, [],
                [new NativeEnvironment(environment, true, Fingerprint.Hash("prepared"))],
                [new NativeOutput("Library", "Artifact", ["Link"], true, "libfixture.a")]);
            string key = NativeBuildWorker.GetInputKey(definition);
            string directory = Path.Combine(root, "artifacts/native", key, "outputs");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "libfixture.a"), "prepared library");
            File.WriteAllText(Path.Combine(directory, "native-outputs.json"), JsonSerializer.Serialize(
                new NativeProducerInventory(1, new Dictionary<string, string> { ["Library"] = "libfixture.a" }, [], new Dictionary<string, string>())));
            PlannedAction[] consumers = Enumerable.Range(0, 40).Select(index =>
                new PlannedAction("consumer-" + index, ActionKind.Build, "consumer.csproj", "Release", Fingerprint.Hash("consumer-" + index), [], [])
                {
                    Payload = JsonSerializer.Serialize(new[] { definition with { Id = "alias-" + index } }),
                    OutputDirectories = ["artifacts/managed-" + index]
                }).ToArray();
            var parent = new PlannedAction("parent", ActionKind.Build, "parent.csproj", "Release", Fingerprint.Hash("parent"),
                consumers.Select(action => action.Id).ToImmutableArray(), [])
            {
                Payload = JsonSerializer.Serialize(new[] { definition }),
                DeploymentPrerequisiteIds = consumers.Select(action => action.Id).ToImmutableArray(),
                OutputDirectories = ["artifacts/parent"]
            };
            var plan = new BuildPlan(1, "base", "head", "source", consumers.Append(parent).ToImmutableArray()) { RepositoryRoot = root };
            File.WriteAllText(counter, "");
            string path = NativeConsumer.WriteProps(root, plan, parent)!;
            Assert.Single(XDocument.Load(path).Descendants("NativeLibrary"));
            Assert.Equal("x", File.ReadAllText(counter));
            NativeConsumer.WriteProps(root, plan, parent);
            Assert.Equal("xx", File.ReadAllText(counter));
            PlannedAction aliases = parent with
            {
                Payload = JsonSerializer.Serialize(new[] { definition,
                definition with { Id = "runtime", Outputs = [new NativeOutput("Library", "Artifact", ["Runtime"], true, "runtime/fixture.bin")] } })
            };
            NativeBuildResult[] results = NativeConsumer.Results(plan, aliases);
            Assert.Equal("Link", Assert.Single(Assert.Single(results[0].Outputs).Usage));
            Assert.Equal("runtime/fixture.bin", Assert.Single(results[1].Outputs).Destination);
            Assert.Equal("xxx", File.ReadAllText(counter));
            File.AppendAllText(input, "\nchanged");
            Assert.Throws<DirectoryNotFoundException>(() => NativeConsumer.WriteProps(root, plan, parent));
            Environment.SetEnvironmentVariable(environment, "changed");
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => NativeConsumer.WriteProps(root, plan, parent));
            Assert.Contains("Native environment changed", error.Message);
        }
        finally
        {
            Environment.SetEnvironmentVariable(environment, null);
            Directory.Delete(root, true);
        }
    }
}

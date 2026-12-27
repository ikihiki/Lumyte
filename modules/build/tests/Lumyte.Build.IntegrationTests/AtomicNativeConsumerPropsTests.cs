using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>SDK readers must never observe an intermediate native projection lacking required tool properties.</summary>
public sealed class AtomicNativeConsumerPropsTests
{
    /// <summary>Continuously reads the actual props file while the consumer regenerates its bound tool mappings.</summary>
    [Fact]
    public async Task ConcurrentReadersAlwaysObserveCompleteToolPropertiesAsync()
    {
        if (OperatingSystem.IsWindows()) { return; }
        string root = Path.Combine(Path.GetTempPath(), "atomic-native-props-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string tool = Path.Combine(root, "producer.sh");
            File.WriteAllText(tool, "#!/bin/sh\nprintf payload > \"$1\"\n");
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllText(tool + "-alternate", "prepared alternate tool");
            var properties = Enumerable.Range(0, 200).ToDictionary(index => "LumyteFixtureTool" + index, _ => tool);
            var definition = new NativeBuildDefinition("fixture", "Command", root, Path.Combine(root, "fixture.csproj"), root, "Release", "linux-x64",
                new Dictionary<string, string> { ["Executable"] = tool, ["Arguments"] = "[\"{output}/payload.bin\"]", ["OutputFiles"] = "{\"Library\":\"payload.bin\"}", ["ConstantProperties"] = JsonSerializer.Serialize(properties) }, [], [], []);
            await new NativeBuildWorker().RunAsync(definition);
            var action = new PlannedAction("fixture", ActionKind.Build, "fixture.csproj", "Release", Fingerprint.Hash("fixture"), [], [])
            { Payload = JsonSerializer.Serialize(new[] { definition }), OutputDirectories = ["artifacts/managed"] };
            var plan = new BuildPlan(1, "base", "head", "source", [action]) { RepositoryRoot = root };
            string path = NativeConsumer.WriteProps(root, plan, action)!;
            var alternateOptions = new Dictionary<string, string>(definition.Options)
            { ["ConstantProperties"] = JsonSerializer.Serialize(properties.ToDictionary(pair => pair.Key, pair => pair.Value + "-alternate")) };
            PlannedAction alternate = action with { Payload = JsonSerializer.Serialize(new[] { definition with { Options = alternateOptions } }) };
            using var stop = new CancellationTokenSource();
            var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int reads = 0;
            var reader = Task.Run(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    var document = XDocument.Load(stream);
                    XElement? group = document.Root!.Element("PropertyGroup");
                    Assert.NotNull(group);
                    Assert.Equal(200, group.Elements().Count());
                    string value = Assert.Single(group.Elements().Select(element => element.Value).Distinct());
                    Assert.True(value == tool || value == tool + "-alternate");
                    Interlocked.Increment(ref reads);
                    observed.TrySetResult();
                }
            });
            try
            {
                await observed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                for (int i = 0; i < 150; i++) { NativeConsumer.WriteProps(root, plan, i % 2 == 0 ? alternate : action); }
            }
            finally { await stop.CancelAsync(); await reader; }
            Assert.True(reads > 0);
        }
        finally { Directory.Delete(root, true); }
    }
}

using System.Text.Json.Nodes;

namespace Lumyte.Build.Tests;

/// <summary>Deterministic Core evaluation policy, BDN report and coverage contracts.</summary>
public sealed partial class CoreBenchmarkEvaluationTests
{
    private static JsonObject Case() => JsonNode.Parse("""{"Type":"Example.Fixture","Method":"Measure","Parameters":[],"Categories":["Screening"],"Modes":["screen"]}""")!.AsObject();

    private static JsonObject Report() => JsonNode.Parse("""{"Benchmarks":[{"FullName":"Example.Fixture.Measure","Namespace":"Example","Type":"Fixture","Method":"Measure","Parameters":"","Statistics":{"OriginalValues":[1,2,3,4],"N":4},"Memory":{"BytesAllocatedPerOperation":0},"Measurements":[{"IterationMode":"Workload","IterationStage":"Warmup","Operations":1,"Nanoseconds":999999},{"IterationMode":"Workload","IterationStage":"Result","Operations":10,"Nanoseconds":10}]}]}""")!.AsObject();

    private static string WriteReport(string directory, JsonObject report)
    {
        string file = Path.Combine(directory, "fixture-report-full.json");
        File.WriteAllText(file, report.ToJsonString());
        return file;
    }
}

using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Benchmark.Tests;

/// <summary>Deterministic public model/resource/hosting workload checks; no timing or allocation thresholds.</summary>
public sealed partial class ModelResourceHostingCpuTests
{
    private static int TransferSize<T>()
        where T : struct, IShaderArguments => T.TransferSize;
}

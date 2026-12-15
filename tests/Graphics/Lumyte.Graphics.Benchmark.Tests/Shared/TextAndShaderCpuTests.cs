using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Benchmark.Tests;

/// <summary>Functional public-API coverage, independent of benchmark timing or allocation budgets.</summary>
public sealed partial class TextAndShaderCpuTests
{
    private static int SizeOf<T>()
        where T : struct, IShaderArguments => T.TransferSize;

    private static int ReferencesOf<T>()
        where T : struct, IShaderArguments => T.ReferenceCount;
}

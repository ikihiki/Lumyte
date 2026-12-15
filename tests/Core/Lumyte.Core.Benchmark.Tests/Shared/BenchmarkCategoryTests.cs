using System.Text.Json;

namespace Lumyte.Core.Benchmark.Tests;

/// <summary>Checks that categories express measurement purpose and subjects use their type hierarchy.</summary>
public sealed partial class BenchmarkCategoryTests
{
    private static string[] Categories(JsonElement benchmark) => benchmark.GetProperty("Categories").EnumerateArray().Select(value => value.GetString()!).ToArray();
}

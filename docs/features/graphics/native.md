# Graphics：Vulkanとwgpu

[ブラウザー版を実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/graphics/browser/index.html) ／ [Graphics：WebGPUの対応機能](browser.md)

ブラウザー版は描画を始める前に、今のブラウザーでどのGPU機能を使えるかを調べます。下のローカル版とは実行環境が異なります。

実際のbackendを使用します。必要なnative library／driverがなければ失敗し、別のbackendへは切り替えません。

引数なしではVulkanのcapsを表示します。`wgpu caps`、`vulkan suite`などをIDの後へ指定できます。

## 実行環境と操作

Vulkan / wgpu を生成して、共通の `GraphicsExercises` を実行する薄い host です。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/native.md#workflow vulkan caps
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/native.md#workflow wgpu commands
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/native.md#workflow vulkan suite
```

| 選択 | 役割 |
| --- | --- |
| `caps` | デバイス能力の表示 |
| `buffers`, `textures`, `samplers`, `arguments` | 資源生成・範囲・所有権 |
| `shaders` | offline module と Slang による online compile |
| `commands`, `pipelines`, `bindings` | GPU コピー・描画・生成 codec |
| `advanced`, `semaphores`, `render-graph` | depth / stencil・間接実行・同期・グラフ |
| `suite` | 共通の全契約検証（online compile は含まない） |
| `pipeline-benchmark` | Vulkan 専用の pipeline cache 比較 |

検証内容は [共有 exercise](contracts.md) に集約しています。
[Wgpu](../../../src/Graphics/Lumyte.Graphics.Wgpu/README.md) または [Vulkan](../../../src/Graphics/Lumyte.Graphics.Vulkan/README.md) の実行環境と、ビルド用の Slang / DXC が必要です。
実デバイスの生成失敗はエラーになり、固定値や別 backend へ置き換えません。

## 実行コード

<!-- lumyte:example id=workflow -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;

if (args.Length > 2)
{
    Console.Error.WriteLine("Usage: backend [caps|suite|exercise|pipeline-benchmark]");
    return 1;
}

string backend;
string exercise;
try
{
    backend = Select(args.ElementAtOrDefault(0) ?? "vulkan", ["vulkan", "wgpu"], "backend");
    string[] exercises = backend == "vulkan"
        ? ["caps", .. GraphicsExercises.Names, "suite", "pipeline-benchmark"]
        : ["caps", .. GraphicsExercises.Names, "suite"];
    exercise = Select(args.ElementAtOrDefault(1) ?? "caps", exercises, "exercise");
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

if (backend == "vulkan" && exercise == "pipeline-benchmark")
{
    const int Rounds = 8;
    for (int round = 0; round < Rounds; round++)
    {
        // Alternate order to reduce systematic driver warmup bias; discard two warmup rounds.
        foreach (bool cache in round % 2 == 0 ? new[] { true, false } : new[] { false, true })
        {
            using var device = VulkanDevice.Create(cacheGraphicsPipelines: cache);
            PipelineBenchmarkResult result = await PipelineBenchmark.RunAsync(device);
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new PipelineBenchmarkLog(round, round < 2, cache, result), PipelineBenchmarkJsonContext.Default.PipelineBenchmarkLog));
        }
    }

    return 0;
}

using IDisposable owner = backend == "vulkan" ? VulkanDevice.Create() : WgpuDevice.Create();
var selectedDevice = (IGraphicDevice)owner;
await GraphicsExercises.RunAsync(selectedDevice, exercise, Console.WriteLine);
if (exercise == "shaders")
{
    Console.WriteLine(await ShaderExercise.RunOnlineAsync(selectedDevice, new SlangShaderCompiler()));
}

return 0;

static string Select(string? value, string[] choices, string title)
{
    return value is not null && choices.Contains(value, StringComparer.Ordinal) ? value : throw new ArgumentException($"Unknown {title}: {value}.");
}
```

## PipelineBenchmarkJsonContext

<!-- lumyte:declarations -->
```csharp
using System.Text.Json.Serialization;

[JsonSerializable(typeof(PipelineBenchmarkLog))]
internal partial class PipelineBenchmarkJsonContext : JsonSerializerContext
{
}
```

## PipelineBenchmarkLog

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Samples;

internal sealed record PipelineBenchmarkLog(int Round, bool Warmup, bool Cache, PipelineBenchmarkResult Result);
```

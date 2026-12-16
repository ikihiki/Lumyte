# Graphics：WebGPUの対応機能

描画を始める前に、今のブラウザーでどのGPU機能を使えるかを調べます。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/graphics/browser/index.html)**（WebGPU対応）

起動後に表示される機能一覧と制限値を確認してください。

端末やドライバーによって結果は変わります。図形を描くには[2Dの基本図形](drawing2d/shapes.md)に進みます。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/graphics/browser/index.html` を開きます。

.NET WebAssembly から BrowserDevice を生成し、[共有プロジェクト](contracts.md)の `CapsDisplay` で Caps を表示します。ブラウザーの WebGPU device は表示後に解放します。

### 実行

[共通開発環境](../../development-environment.md)をセットアップし、リポジトリルートから実行します。

```sh
source tools/setup/activate.sh
mise run setup-wasm
dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -o artifacts/browser/documentation
python3 -m http.server 8000 --directory artifacts/browser/documentation/wwwroot
```

WebGPU に対応するブラウザーで `http://localhost:8000/graphics/browser/index.html` を開きます。正常なら Caps が表示され、失敗なら例外の内容が表示されます。JavaScript module の配置もこのプロジェクトが行います。

Node.js 24 と Chromium がある環境では、mise タスクで導入・publish・headless browser での検証をまとめて実行できます。

```sh
mise run test-wasm
```

publish 済みのサンプルを検証する場合は、次のコマンドを使います。

```sh
node tools/graphics/verify-browser.mjs
## Chromium の実行ファイル名が異なる場合
CHROME=/usr/bin/google-chrome node tools/graphics/verify-browser.mjs
```

この検証は actual WebGPU device を作り、.NET の共通 API からの表示結果を確認します。GPU がない環境では Chromium の SwiftShader を使用します。ブラウザーを生成できない場合は失敗します。

Native構成の単一Runnerはソリューションに登録しています。Browser構成のpublishには `wasm-tools` が必要です。Browser library 自体は通常の .NET SDK でソリューションからビルドできます。既存 CI の Linux x64 ジョブは `mise run test-wasm` で、固定 workload の導入・publish・実 WebGPU と WebAssembly による検証を実行します。

BufferExercise も同じ共通 API で実行します。実際の GPUBuffer の確保・map・CPU copy・unmap と境界条件を確認し、成功時には `Buffer checks passed` を表示します。

TextureExerciseも実行し、GPUTextureとGPUTextureViewの確保、mip／layer・cube選択と寿命を確認します。成功時には `Texture checks passed` を表示し、既存Wasm CIがこの結果を検証します。

SamplerExerciseも共通APIで実行します。GPU samplerの確保・sampling stateと所有を確認し、既存Wasm CIは `Sampler checks passed` を検証します。

ArgumentTableExerciseで登録・要素参照・slot置換・明示的な解放、別deviceのresource拒否を確認します。resourceと登録参照の寿命は利用者が管理します。既存Wasm CIは `Argument table checks passed` を検証します。

オフライン WGSL と反射情報も shared DLL から読み込み、`ShaderExercise` で WebGPU module の生成を確認します。ブラウザー内でオンラインコンパイルは実行しません。既存 Wasm CI は shader 検証の report と WebGPU の console error も確認します。

CommandExerciseも共通API経由で実行し、GPUコピーとclear／storeのreadbackを照合します。既存のWasm CIは `Command checks passed` を必須の成功結果として確認します。

PipelineExerciseでgraphics drawとcompute dispatchも実行します。既存Wasm CIは `Pipeline checks passed` を必須の成功結果として確認します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
await global::Lumyte.Graphics.Browser.Sample.Program.InitializeDocumentedSampleAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;

namespace Lumyte.Graphics.Browser.Sample;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static string _report = string.Empty;

    [JSExport]
    internal static string GetReport() => _report;

    internal static async Task InitializeDocumentedSampleAsync()
    {
        Console.WriteLine("Creating browser graphics device.");
        using BrowserDevice device = await BrowserDevice.CreateAsync("./lumyte-graphics.js");
        if ((device.Caps.Features & (GraphicsFeatures.MeshShader | GraphicsFeatures.TaskShader)) != 0 || device.Caps.MeshShaderLimits != null || device.Caps.TaskShaderLimits != null)
        {
            throw new InvalidOperationException("Browser must not advertise Mesh/Task execution.");
        }

        try
        {
            using IMeshPipeline unexpected = device.CreateMeshPipeline(new() { MeshShader = null! });
            throw new InvalidOperationException("Browser accepted an unsupported Mesh pipeline.");
        }
        catch (NotSupportedException)
        {
            Console.WriteLine("Browser Mesh/Task rejection checks passed.");
        }

        List<string> reports = [];
        Record(CapsDisplay.Describe(device), reports);
        await GraphicsExercises.RunAsync(device, "suite", report => Record(report, reports));
        using JSObject context = JSHost.GlobalThis.GetPropertyAsJSObject("lumyteSurfaceContext") ?? throw new InvalidOperationException("Test bootstrap supplied no GPUCanvasContext.");
        using JSObject secondContext = JSHost.GlobalThis.GetPropertyAsJSObject("lumyteSecondSurfaceContext") ?? throw new InvalidOperationException("Test bootstrap supplied no second GPUCanvasContext.");
        using JSObject invalidContext = JSHost.GlobalThis.GetPropertyAsJSObject("lumyteInvalidSurfaceContext") ?? throw new InvalidOperationException("Test bootstrap supplied no invalid context.");
        try
        {
            device.CreateSurfaces([context, invalidContext]);
            throw new InvalidOperationException("Invalid context collection was accepted.");
        }
        catch (JSException)
        {
            // Subsequent creation using the first context verifies cleanup of the partially created collection.
        }

        IReadOnlyList<IGraphicsSurface> surfaces = device.CreateSurfaces([context, secondContext]);
        using IGraphicsSurface surface = surfaces[0];
        using IGraphicsSurface secondSurface = surfaces[1];
        try
        {
            Record(await SurfaceExercise.RunAsync(device, surface), reports);
            Record(await MultiSurfaceExercise.RunAsync(device, surface, secondSurface), reports);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            throw;
        }

        using BrowserDevice foreign = await BrowserDevice.CreateAsync("./lumyte-graphics.js");
        ArgumentTableExercise.CheckForeignDevice(device, foreign);
        PipelineExercise.CheckForeignDevice(device, foreign);
        _report = string.Join("\n", reports);
    }

    private static void Record(string report, List<string> reports)
    {
        reports.Add(report);
        Console.WriteLine(report);
    }
}
```

# 2D の文字システム

ゲーム中のスコアや地図のラベルのように、**描く場所を自分で決めたい**なら `Canvas2D` に文字を記録します。ボタンにラベルを付けたり、入力を受け付けたりするなら、レイアウトやフォーカスも扱う [UI の Text](../ui/components/text.md) や [TextBox](../ui/components/text-box.md) を使います。

まずは [DrawText の Playground](drawing2d/text.md) で「スタート」を「クリア！」に変えてみましょう。**文字列を変える**操作と、**組んだ文字を動かす**操作では、必要な処理が違います。

## 文字列が絵になるまで

```text
文字列「東京 12」＋ 書体・サイズ・幅
  ↓  ParleyTextEngine2D.CreateLayout
字形を選ぶ → 文字の間隔を決める → 行に分けて揃える
  ↓  TextLayout2D（配置済みの字形と塗り）
Canvas2D.DrawText(layout, origin) → 図形と同じ描画記録
  ↓  Renderer2D
画面に表示
```

**フォント**は文字の形と寸法を持つデータです。そこから実際に描く字形（グリフ）を選び、並びや間隔を決める段階をシェーピングと呼びます。たとえば英語の ffi は[合字](drawing2d/text-features.md)で一つの字形になることがあります。文字数と描く図形の数は同じではありません。

- **Lumyte.Graphics.Text.Parley** は文字列を受け取ります。Parley が段落を組み、Skrifa が輪郭やカラーグリフの塗りを読み出します。
- **Lumyte.Graphics.Text** は配置結果を `TextLayout2D` として保持し、`DrawText` などの拡張メソッドで 2D の描画命令に変換します。文字を描くたびにフォントを読み直す必要はありません。

## 自分のフォントで始める

手元のアプリで、`fontStream` は開いた日本語フォント、`canvas` は `Begin()` 済みとします。`Lumyte.Graphics.Text` は拡張メソッドのために必要です。

```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

using var engine = new ParleyTextEngine2D();
string family = engine.AddFont(fontStream);
var options = new ParleyTextOptions2D
{
    FontFamily = family, FontSize = 24, Locale = "ja",
};
var layout = engine.CreateLayout("東京 12", options, PaintGraph2D.Solid(SRgba<float>.White));
canvas.DrawText(layout, new Vector2(16, 20));
```

`AddFont` にはストリームの現在位置からフォントを読み込ませます。読み込み後にストリームは呼び出し側で閉じられます。Web ではフォントの取得を先に終えてから、取得したバイト列を渡せます。

## 何が変わったら作り直すか

- **位置だけ**：同じ `layout` のまま `origin` を変えます。描く位置は最初の文字の左下ではなく、レイアウト全体を移す量です。
- **文章・文字サイズ・折り返し幅**：行や文字の位置が変わるので `CreateLayout` で組み直します。組み直す予定があれば `engine` と登録済みフォントを使い回します。
- **色や下線**：塗りもレイアウトに含まれます。`TextRuns` や塗りを変えて新しいレイアウトを作ります。

完成した `TextLayout2D` はエンジンを破棄しても使える CPU 上の記録です。ただし塗りが外部テクスチャを参照している場合、その画像は GPU の処理完了まで保持します。

## 文字を配置する

- [DrawText](drawing2d/text.md) — 文字を指定位置に置く
- [AddFont](drawing2d/text-fonts.md) — 日本語と英数字で書体を使い分ける
- [WrappingLength](drawing2d/text-wrap.md) — 行の幅を決めて自動改行する
- [Alignment](drawing2d/text-align.md) — 見出しや数値を左右・中央に揃える
- [LetterSpacing・LineHeight](drawing2d/text-spacing.md) — 文字と行の間隔を調整する
- [Bounds・AdvanceBounds](drawing2d/text-bounds.md) — 輪郭と空白を含む範囲を測る

## 文字を装飾・解析する

- [TextRuns](drawing2d/text-style.md) — 一部だけ色やサイズを変える
- [DrawTextRun](drawing2d/text-run.md) — 背景から浮き上がる縁を付ける
- [DrawGlyphRun](drawing2d/text-glyphs.md) — 同じ字形の列を別の倍率で使う
- [BaseDirection](drawing2d/text-bidi.md) — 右から左へ読む文章を並べる
- [FontFeatures](drawing2d/text-features.md) — 合字と字詰めを切り替える
- [COLR](drawing2d/text-color.md) — カラーグリフの色を変える
- [CreateDetailedLayout](drawing2d/text-selection.md) — キャレットと選択範囲を描く

## 何度も描くとき

固定のラベル、頻繁に変わる数字、拡大縮小する地名では再利用できるものが違います。[文字の準備と距離場](drawing2d/text-quality.md)で、通常の輪郭描画から切り替える目安を説明します。

## 文字が出ない・揃わないとき

- **四角い記号になる**：[登録したフォント](drawing2d/text-fonts.md)にその文字があるか確認します。見本の日本語は軽量化したフォントで、すべての漢字や絵文字を含みません。
- **暗い背景で見えない**：塗りを省略した場合の既定色は黒です。まず白を明示して、原点とクリップ範囲を確認します。
- **右端からはみ出す**：[折り返し幅](drawing2d/text-wrap.md)は組版に使う値で、切り抜きではありません。必要なら [ClipRect](drawing2d/clip.md) と組み合わせます。
- **位置が少しずれる**：空白を含む配置と輪郭の大きさを [Bounds と AdvanceBounds](drawing2d/text-bounds.md) で比較します。

## 複数の言語と描画方式を一度に見る

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/graphics/text-browser/index.html)**（WebGPU 対応）

こちらは個別の Playground とは別の総合サンプルです。複数の書体、カラーグリフ、輪郭と距離場の表示を同じ画面で確認できます。内部実装は [Parley](../../../src/Graphics/Lumyte.Graphics.Text.Parley/README.md) と [共通の文字描画](../../../src/Graphics/Lumyte.Graphics.Text/README.md) を参照してください。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/text-browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/graphics/text-browser/index.html` を開きます。

Parleyの段落レイアウトとSkrifaの輪郭・COLR paintを、csbindgenで生成したC ABI経由で読みます。
描画は既存のDrawing2D / Browser WebGPUを使います。
文字描画の標準経路を、同梱フォントとGPU読み戻しで検証します。

リポジトリルートから実行します。

```sh
dotnet run --project build -c Release -- --target Publish --configuration Release --output artifacts/browser/documentation
```

buildは.NETの[Fallout runner](../../../build/README.md)を使い、
必要なRust toolchainと、Emscripten内部で使うPythonをビルド用の領域へ準備します。
Falloutのglobal toolや、PATH上のPythonは前提にしません。
Rustのhost用build処理にはOSのnative linkerが必要です。

公開された`wwwroot`をHTTPサーバーで配信し、WebGPU対応ブラウザーで開けます。
自動検証を実行する場合はNode.jsとChromiumを用意し、次のコマンドを使います。

```sh
dotnet run --project build -c Release -- --target Test --suite wasm
```

Chromiumの別の実行ファイルは`CHROME`環境変数で指定できます。
`LUMYTE_SCREENSHOT`にPNGの保存先を指定すると、検証成功時の画面も保存します。

### CIの進捗診断

`LUMYTE_BROWSER_PROGRESS=1`を指定すると、atlas準備、描画準備、GPU submit / 完了、
readback mapの進捗を検証runnerへ逐次表示します。アプリの期限は180秒のままです。

WGSLでは、共有argument tableの全登録が各drawの実bindingになります。
独立したdrawのbufferまで共有すると、有限bindingへのシェーダ分岐が膨らみ、
SwiftShaderでGPU完了が期限に達するため、直接Drawing2Dの準備ではdrawごとにtableを分離します。
同じdraw内の重複登録は引き続き共有し、SPIR-V / DXILのtable共有方針は変更しません。
GPUの画素検証、合成演算、counter判定、期限や既知のtimeout許可は緩和しません。

### Rust / .NETの接続

Browser用のRust static libraryは、アプリと同じ.NET wasm-toolsのEmscriptenを使います。
Rustの標準ライブラリも`nightly-2026-10-20`と`rust-src`で再ビルドし、`panic=abort`にします。
古いEmscriptenとのLLVM bitcode互換を要求しないよう、WASMビルドではLTOを無効にします。
同梱Binaryenが対応するtarget featureへ揃えるため、Rust stdと全依存で
`bulk-memory-opt`と`call-indirect-overlong`を無効にします。
また、.NETのpost-link validatorへRustが使う標準WASM featureを明示して検証します。
生成されたarchiveは`artifacts/text-parley/wasm/liblumyte_text_parley.a`です。

ParleyのProjectReferenceは`LumyteParleyBrowser=true`を渡します。
これにより生成されたP/Invokeが静的module名`liblumyte_text_parley`を参照します。
この.NET runtimeでは`__Internal`が動的ロードの特別扱いとなるため、archiveに対応する名前を指定します。
`ParleyBrowser.targets`がarchiveを`NativeFileReference`として.NET runtimeへ静的リンクします。
ビルド前処理は[FalloutのParleyWasm target](../../../build/README.md)から再実行できます。
`PrepareWasmTools`がPythonを解決し、同じinterpreterをRust側と.NET側のEmscriptenへ渡します。

### 検証する内容

- `liga`の有効・無効によるglyph数の差。
- 明示登録した日本語フォントへのfallback。
- bidiの見た目順とUTF-16 source cluster、段落の折り返し。
- 直接描画とMSDF / MTSDF 4倍拡大のOの穴を、GPU読み戻しで確認。
- COLR v1のグラデーション・multiply合成を、ベクターpaint graphから描画。
- 半透明とグラデーションの`currentColor`を、期待する線形色合成値と比較。
- 28種類すべてのcompositeを、独立したsource / backdropとclip maskの内外で参照値と比較。
- 退化gradient、空・重複・単一stop、Repeat / Reflectのゼロspan、符号付きradial半径等の境界条件。
- engineを破棄した後も、作成済みlayoutを描画できること。

フォントはこのsampleの`Fonts`とParleyテストのfixtureを参照します。
DejaVu、Noto Sans JP、Noto Sans Khmer、カラーフォントfixtureのライセンスを`wwwroot`へ同梱します。
Rustの標準ライブラリ、Parley依存、SeasonMSDFのnoticeも`wwwroot`へ同梱します。
日本語フォントはサンプル用の文字だけを含むsubsetです。

2026-10-27にLinux x64で、リポジトリ全体のFallout `Publish` targetからのpublishと、
headless Chromium / WebGPU検証が成功しました。
SDK / workload setは10.0.401、WASM runtimeは10.0.12です。
.NET側とRust側のEmscriptenには、専用cacheのPythonを渡しています。
900×1700のGPU読み戻しで49,544個のink pixelを確認し、上段の文字panelは23,606個でした。
下段のbackend panelでは全28合成演算・clip・gradient境界条件を参照値と比較しています。
BrowserのGPU実行確認はLinux x64です。

公開APIと制約は[Parleyパッケージ](../../../src/Graphics/Lumyte.Graphics.Text.Parley/README.md)を参照してください。

### 引数テーブルの選択

Browserは実際に選択したadapterの`info.architecture`が`swiftshader`の場合のみ、
描画単位の引数テーブルを推奨します。情報が欠落・非公開の場合や実GPUでは従来の共有を維持します。
`Renderer2D.ArgumentTableMode`で`Auto`（既定）、`Shared`、`DrawLocal`を明示でき、
明示指定はデバイスの推奨より優先します。同じ指定は`DrawingArgumentPlan2D`にもあります。
この指定は直接描画とretained描画の準備が対象で、RenderGraph所有のmaterializationは変更しません。

SwiftShaderの検出は性能方針であり、GPUの機能保証や安全性の判定ではありません。
`isFallbackAdapter`だけではSwiftShaderと判断しません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
await global::Lumyte.Graphics.Text.Parley.Browser.Sample.Program.InitializeDocumentedSampleAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Browser;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Text.Parley.Browser.Sample;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private const uint Width = 900;
    private const uint Height = 1000;
    private static string _report = string.Empty;
    private static string _pixels = string.Empty;

    [JSExport]
    internal static string GetReport() => _report;

    [JSExport]
    internal static string GetPixelsBase64() => _pixels;

    internal static async Task InitializeDocumentedSampleAsync()
    {
        try
        {
            await RunAsync();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            throw;
        }
    }

    private static async Task RunAsync()
    {
        using var engine = new ParleyTextEngine2D();
        Console.WriteLine("Parley engine created through the generated C ABI.");
        string family = AddFont(engine, "DejaVuSans");
        string japanese = AddFont(engine, "NotoSansJP");
        string khmer = AddFont(engine, "NotoSansKhmer");
        string color = AddFont(engine, "ColorFontTest");
        var options = new ParleyTextOptions2D { FontFamily = family, FontSize = 26 };
        Console.WriteLine("Bundled fonts registered through the WASM C ABI.");
        var ink = PaintGraph2D.Solid(new SRgba<float>(0.1f, 0.15f, 0.25f, 1));
        TextLayout2D counter = engine.CreateLayout("O", options with { FontSize = 100 }, ink);
        TextLayout2D smallCounter = engine.CreateLayout("O", options with { FontSize = 20 }, ink);
        TextLayout2D distance = engine.CreateLayout("OAV", options with { FontSize = 20 }, ink);
        TextLayout2D colorLayout = engine.CreateLayout("\U000F0500\U000F0503\U000F0200\U000F0A17", options with { FontFamily = color, FontSize = 70 });
        var foreground = new SRgba<float>(0.9f, 0.1f, 0.2f, 0.5f);
        TextLayout2D translucent = engine.CreateLayout("\U000F0B06", options with { FontFamily = color, FontSize = 80 }, PaintGraph2D.Solid(foreground));
        var foregroundEnd = new SRgba<float>(0.1f, 0.5f, 0.9f, 0.5f);
        TextLayout2D gradient = engine.CreateLayout("\U000F0B06", options with { FontFamily = color, FontSize = 80 }, PaintGraph2D.LinearGradient(
            Vector2.Zero,
            new Vector2(80, 0),
            [new(0, foreground), new(1, foregroundEnd)]));
        if (colorLayout.Drawings.OfType<TextPaintGeometry2D>().Count() != 4 || translucent.Drawings.OfType<TextPaintGeometry2D>().Count() != 1 || gradient.Drawings.OfType<TextPaintGeometry2D>().Count() != 1)
        {
            throw new InvalidOperationException("COLRv1 glyphs must produce vector paint graphs.");
        }

        using BrowserDevice device = await BrowserDevice.CreateAsync("./lumyte-graphics.js");
        Console.WriteLine("Browser WebGPU device created.");
        using DistanceFieldText2D msdf = await DistanceFieldText2D.CreateAsync(device, distance, mode: DistanceFieldMode2D.Msdf);
        Console.WriteLine("MSDF atlas prepared.");
        using DistanceFieldText2D mtsdf = await DistanceFieldText2D.CreateAsync(device, distance, mode: DistanceFieldMode2D.Mtsdf);
        Console.WriteLine("MTSDF atlas prepared.");
        DrawList2D drawing = BuildDrawing(engine, options, japanese, khmer, counter, colorLayout, translucent, gradient, msdf, mtsdf);

        Console.WriteLine("Browser text API drawing built.");

        // A layout owns managed geometry and paint snapshots, independent of Rust font memory.
        engine.Dispose();
        byte[] pixels = await RenderAsync(device, drawing, msdf, mtsdf);
        int inkPixels = 0;
        int textInkPixels = 0;
        for (int index = 0; index < pixels.Length; index += 4)
        {
            if (pixels[index] < 160 && pixels[index + 1] < 160 && pixels[index + 2] < 160)
            {
                inkPixels++;
                if (index < Width * 1000 * 4)
                {
                    textInkPixels++;
                }
            }
        }

        if (textInkPixels < 2000)
        {
            throw new InvalidOperationException("GPU readback contained too little text ink.");
        }

        CheckCounter(pixels, Translate(counter.Bounds, new Vector2(760, 100)));
        CheckCounter(pixels, ScaleAndTranslate(smallCounter.Bounds, 4, new Vector2(24, 430)));
        CheckCounter(pixels, ScaleAndTranslate(smallCounter.Bounds, 4, new Vector2(320, 430)));
        foreach (TextPaintGeometry2D glyph in colorLayout.Drawings.OfType<TextPaintGeometry2D>())
        {
            CheckColors(pixels, Translate(glyph.Bounds, new Vector2(24, 610)));
        }

        CheckForeground(pixels, translucent.Drawings.OfType<TextPaintGeometry2D>().Single().Bounds, new Vector2(24, 780), foreground, foreground, 80);
        CheckForeground(pixels, gradient.Drawings.OfType<TextPaintGeometry2D>().Single().Bounds, new Vector2(230, 780), foreground, foregroundEnd, 80);
        _pixels = Convert.ToBase64String(pixels);
        _report = $"Parley WASM text rendering passed: {inkPixels} ink pixels ({textInkPixels} in the text panel). csbindgen WASM C ABI and bundled font registration. MSDF/MTSDF x4 counters, COLRv1 vector gradients and multiply, translucent and gradient currentColor. Layouts survive engine disposal.";
        Console.WriteLine(_report);
    }

    private static string AddFont(ParleyTextEngine2D engine, string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Lumyte.Parley.Sample.{name}.ttf") ?? throw new InvalidOperationException($"The bundled font {name} is missing.");
        return engine.AddFont(stream);
    }

    private static DrawList2D BuildDrawing(ParleyTextEngine2D engine, ParleyTextOptions2D options, string japanese, string khmer, TextLayout2D counter, TextLayout2D color, TextLayout2D translucent, TextLayout2D gradient, DistanceFieldText2D msdf, DistanceFieldText2D mtsdf)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        var ink = PaintGraph2D.Solid(new SRgba<float>(0.1f, 0.15f, 0.25f, 1));
        canvas.DrawText(engine.CreateLayout("Parley / csbindgen / WebGPU", options with { FontSize = 34 }, ink), new Vector2(24, 20));
        ParleyTextOptions2D paragraphOptions = options with
        {
            WrappingLength = 680,
            LineHeight = 1.3f,
            TextRuns =
            [
                new ParleyTextRun2D
                {
                    Start = 2,
                    End = 20,
                    Decorations = ParleyTextDecorations2D.Underline,
                    Paint = PaintGraph2D.Solid(new SRgba<float>(0.08f, 0.4f, 0.8f, 1)),
                },
            ],
        };
        canvas.DrawText(engine.CreateLayout("A reusable paragraph: office ligatures, combining marks (cafe\u0301), wrapping, fallback and vector paints.", paragraphOptions, ink), new Vector2(24, 90));
        canvas.DrawText(engine.CreateLayout("English + العربية + עברית", options with { FontSize = 28 }, ink), new Vector2(24, 205));
        canvas.DrawText(engine.CreateLayout("日本語の文字描画：折り返しと装飾", options with { FallbackFontFamilies = [japanese] }, ink), new Vector2(24, 260));
        canvas.DrawText(engine.CreateLayout("ខ្មែរ", options with { FontFamily = khmer, FontSize = 32 }, ink), new Vector2(24, 315));
        canvas.DrawText(counter, new Vector2(760, 100));
        canvas.DrawText(engine.CreateLayout("MSDF x4", options with { FontSize = 22 }, ink), new Vector2(24, 380));
        canvas.DrawText(engine.CreateLayout("MTSDF x4", options with { FontSize = 22 }, ink), new Vector2(320, 380));
        canvas.Save();
        canvas.Translate(new Vector2(24, 430));
        canvas.Scale(new Vector2(4));
        msdf.Draw(canvas);
        canvas.Restore();
        canvas.Save();
        canvas.Translate(new Vector2(320, 430));
        canvas.Scale(new Vector2(4));
        mtsdf.Draw(canvas);
        canvas.Restore();
        canvas.DrawText(engine.CreateLayout("COLRv1: gradients and multiply", options with { FontSize = 22 }, ink), new Vector2(24, 560));
        canvas.DrawText(color, new Vector2(24, 610));
        canvas.DrawText(engine.CreateLayout("currentColor: alpha 0.5 / gradient", options with { FontSize = 22 }, ink), new Vector2(24, 730));
        canvas.DrawText(translucent, new Vector2(24, 780));
        canvas.DrawText(gradient, new Vector2(230, 780));
        return canvas.End();
    }

    private static async Task<byte[]> RenderAsync(BrowserDevice device, DrawList2D drawing, DistanceFieldText2D msdf, DistanceFieldText2D mtsdf)
    {
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = Width, Height = Height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = texture.CreateView();
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = (((Width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * Height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        Console.WriteLine("Preparing GPU drawing.");
        using PreparedDraw2D prepared = await renderer.PrepareAsync(drawing, new RenderTarget2D { View = view, LoadOp = AttachmentLoadOp.Clear, ClearColor = new SRgba<float>(1, 1, 1, 1) });
        Console.WriteLine("GPU drawing prepared.");
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
            var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
            msdf.RecordUpload(commands);
            mtsdf.RecordUpload(commands);
            prepared.Record(commands);
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
            commands.CopyTextureToBuffer(new() { Texture = texture, Width = Width, Height = Height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = Height });
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            Console.WriteLine("GPU drawing submitted.");
            await submission.WaitAsync();
            Console.WriteLine("GPU drawing completed.");
        }

        Console.WriteLine("Mapping GPU readback.");
        await readback.MapAsync();
        Console.WriteLine("GPU readback mapped.");
        byte[] padded = new byte[checked((int)readback.Count)];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] packed = new byte[checked((int)(Width * Height * 4))];
        for (uint y = 0; y < Height; y++)
        {
            padded.AsSpan(checked((int)(y * pitch)), checked((int)(Width * 4))).CopyTo(packed.AsSpan(checked((int)(y * Width * 4))));
        }

        return packed;
    }

    private static Rect2D Translate(Rect2D bounds, Vector2 origin) => bounds with { X = bounds.X + origin.X, Y = bounds.Y + origin.Y };

    private static Rect2D ScaleAndTranslate(Rect2D bounds, float scale, Vector2 origin) => new((bounds.X * scale) + origin.X, (bounds.Y * scale) + origin.Y, bounds.Width * scale, bounds.Height * scale);

    private static void CheckCounter(byte[] pixels, Rect2D bounds)
    {
        int centerX = (int)(bounds.X + (bounds.Width / 2));
        int centerY = (int)(bounds.Y + (bounds.Height / 2));
        int center = ((centerY * (int)Width) + centerX) * 4;
        if (pixels[center] < 240 || pixels[center + 1] < 240 || pixels[center + 2] < 240)
        {
            throw new InvalidOperationException("The O glyph counter was filled.");
        }

        int ink = 0;
        for (int y = Math.Max(0, (int)bounds.Y); y < Math.Min(Height, bounds.Y + bounds.Height); y++)
        {
            for (int x = Math.Max(0, (int)bounds.X); x < Math.Min(Width, bounds.X + bounds.Width); x++)
            {
                int pixel = ((y * (int)Width) + x) * 4;
                ink += pixels[pixel] < 160 && pixels[pixel + 1] < 160 && pixels[pixel + 2] < 160 ? 1 : 0;
            }
        }

        if (ink < 200)
        {
            throw new InvalidOperationException("The O glyph outline was missing.");
        }
    }

    private static void CheckColors(byte[] pixels, Rect2D bounds)
    {
        var colors = new HashSet<int>();
        int saturated = 0;
        for (int y = Math.Max(0, (int)bounds.Y); y < Math.Min(Height, bounds.Y + bounds.Height); y++)
        {
            for (int x = Math.Max(0, (int)bounds.X); x < Math.Min(Width, bounds.X + bounds.Width); x++)
            {
                int pixel = ((y * (int)Width) + x) * 4;
                int red = pixels[pixel];
                int green = pixels[pixel + 1];
                int blue = pixels[pixel + 2];
                if (Math.Max(red, Math.Max(green, blue)) - Math.Min(red, Math.Min(green, blue)) > 50)
                {
                    saturated++;
                    colors.Add(((red / 16) << 8) | ((green / 16) << 4) | (blue / 16));
                }
            }
        }

        if (saturated < 100 || colors.Count < 4)
        {
            throw new InvalidOperationException("A COLRv1 gradient or composite glyph lost its colors.");
        }
    }

    private static void CheckForeground(byte[] pixels, Rect2D bounds, Vector2 origin, SRgba<float> start, SRgba<float> end, float width)
    {
        int x = (int)(origin.X + bounds.X + (bounds.Width / 2));
        int y = (int)(origin.Y + bounds.Y + (bounds.Height / 2));
        float amount = Math.Clamp(((x + 0.5f) - origin.X) / width, 0, 1);
        float[] expected =
        [
            Encode((float.Lerp(Decode(start.R), Decode(end.R), amount) * start.A) + (1 - start.A)),
            Encode((float.Lerp(Decode(start.G), Decode(end.G), amount) * start.A) + (1 - start.A)),
            Encode((float.Lerp(Decode(start.B), Decode(end.B), amount) * start.A) + (1 - start.A)),
        ];
        int pixel = ((y * (int)Width) + x) * 4;
        for (int channel = 0; channel < 3; channel++)
        {
            int target = (int)MathF.Round(expected[channel] * 255);
            if (Math.Abs(pixels[pixel + channel] - target) > 4)
            {
                throw new InvalidOperationException($"COLRv1 currentColor mismatch at ({x},{y}), channel {channel}: {pixels[pixel + channel]} != {target}.");
            }
        }
    }

    private static float Decode(float value) => value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);

    private static float Encode(float value) => value <= 0.0031308f ? value * 12.92f : (1.055f * MathF.Pow(value, 1 / 2.4f)) - 0.055f;
}
```

## 補助コード 2

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Text.Parley.Browser.Sample;

internal static partial class Program
{
    private static readonly List<(int X, int Y, Vector4 Color, string Name)> _paintExpectations = [];

    private static void BuildBackendPaintChecks(DrawingCanvas2D canvas, ParleyTextEngine2D engine, ParleyTextOptions2D options)
    {
        _paintExpectations.Clear();
        var ink = PaintGraph2D.Solid(new SRgba<float>(0.1f, 0.15f, 0.25f, 1));
        canvas.DrawText(engine.CreateLayout("COLRv1 / 28 isolated composite modes", options with { FontSize = 22 }, ink), new Vector2(36, 1000));
        var sourceColor = new SRgba<float>(0.82f, 0.23f, 0.12f, 0.53f);
        var backdropColor = new SRgba<float>(0.11f, 0.46f, 0.74f, 0.61f);
        var targetColor = new SRgba<float>(0.28f, 0.13f, 0.42f, 1);
        Vector4 source = Decode(sourceColor);
        Vector4 backdrop = Decode(backdropColor);
        Vector4 target = Decode(targetColor);
        for (int mode = 0; mode < 28; mode++)
        {
            int x = 36 + ((mode % 7) * 118);
            int y = 1050 + ((mode / 7) * 80);
            var rectangle = new Rect2D(x, y, 52, 24);
            canvas.FillRect(rectangle, targetColor);
            var sourcePaint = PaintGraph2D.Clip(RectanglePath(new Rect2D(x, y, 35, 20)), PaintGraph2D.Solid(sourceColor));
            var backdropPaint = PaintGraph2D.Clip(RectanglePath(new Rect2D(x + 17, y + 4, 35, 20)), PaintGraph2D.Solid(backdropColor));
            canvas.FillRect(rectangle, PaintGraph2D.Composite(sourcePaint, backdropPaint, (CompositeMode2D)mode));
            string name = ((CompositeMode2D)mode).ToString();
            canvas.DrawText(engine.CreateLayout(name, options with { FontSize = 10 }, ink), new Vector2(x, y + 32));
            AddCompositeExpectation(x + 5, y + 5, source, Vector4.Zero, target, mode, name + " / source only");
            AddCompositeExpectation(x + 25, y + 10, source, backdrop, target, mode, name + " / intersection");
            AddCompositeExpectation(x + 45, y + 10, Vector4.Zero, backdrop, target, mode, name + " / backdrop only");
            AddCompositeExpectation(x + 5, y + 22, Vector4.Zero, Vector4.Zero, target, mode, name + " / neither");
        }

        AddBlendBoundary(0, "Dodge black / white", new SRgba<float>(1, 1, 1, 1), new SRgba<float>(0, 0, 0, 1), CompositeMode2D.ColorDodge);
        AddBlendBoundary(1, "Dodge white / color", new SRgba<float>(1, 1, 1, 1), new SRgba<float>(0.3f, 0.6f, 0.2f, 1), CompositeMode2D.ColorDodge);
        AddBlendBoundary(2, "Burn white / black", new SRgba<float>(0, 0, 0, 1), new SRgba<float>(1, 1, 1, 1), CompositeMode2D.ColorBurn);
        AddBlendBoundary(3, "Burn black / color", new SRgba<float>(0, 0, 0, 1), new SRgba<float>(0.3f, 0.6f, 0.2f, 1), CompositeMode2D.ColorBurn);
        AddBlendBoundary(4, "Gray hue", new SRgba<float>(0.5f, 0.5f, 0.5f, 1), new SRgba<float>(0.8f, 0.3f, 0.1f, 1), CompositeMode2D.HslHue);
        AddBlendBoundary(5, "Gray saturation", new SRgba<float>(0.8f, 0.3f, 0.1f, 1), new SRgba<float>(0.5f, 0.5f, 0.5f, 1), CompositeMode2D.HslSaturation);
        AddBlendBoundary(6, "Gray color", new SRgba<float>(0.5f, 0.5f, 0.5f, 1), new SRgba<float>(0.8f, 0.3f, 0.1f, 1), CompositeMode2D.HslColor);
        AddBlendBoundary(7, "Gray luminosity", new SRgba<float>(0.5f, 0.5f, 0.5f, 1), new SRgba<float>(0.5f, 0.5f, 0.5f, 1), CompositeMode2D.HslLuminosity);
        AddBlendBoundary(8, "Transparent color", new SRgba<float>(0, 1, 0, 0), backdropColor, CompositeMode2D.HslColor);
        AddBlendBoundary(9, "Softlight black", new SRgba<float>(1, 1, 1, 1), new SRgba<float>(0, 0, 0, 1), CompositeMode2D.SoftLight);
        BuildGradientChecks(canvas, engine, options);

        void AddBlendBoundary(int index, string name, SRgba<float> sourceInput, SRgba<float> backdropInput, CompositeMode2D mode)
        {
            int x = 36 + (index * 80);
            canvas.FillRect(new Rect2D(x, 1374, 72, 10), PaintGraph2D.Composite(PaintGraph2D.Solid(sourceInput), PaintGraph2D.Solid(backdropInput), mode));
            Vector4 output = ReferenceComposite(Decode(sourceInput), Decode(backdropInput), (int)mode);
            Vector4 clear = Vector4.One;
            _paintExpectations.Add((x + 36, 1378, output + (clear * (1 - output.W)), name));
        }
    }

    private static void AddCompositeExpectation(int x, int y, Vector4 source, Vector4 backdrop, Vector4 target, int mode, string name)
    {
        Vector4 isolated = ReferenceComposite(source, backdrop, mode);
        _paintExpectations.Add((x, y, isolated + (target * (1 - isolated.W)), name));
    }

    private static void BuildGradientChecks(DrawingCanvas2D canvas, ParleyTextEngine2D engine, ParleyTextOptions2D options)
    {
        var ink = PaintGraph2D.Solid(new SRgba<float>(0.1f, 0.15f, 0.25f, 1));
        canvas.DrawText(engine.CreateLayout("Gradient edge cases / linear-light premultiplied color", options with { FontSize = 20 }, ink), new Vector2(36, 1400));
        var red = new SRgba<float>(1, 0, 0, 1);
        var blue = new SRgba<float>(0, 0, 1, 1);
        Vector4 redLinear = Decode(red);
        Vector4 blueLinear = Decode(blue);
        Vector4 clear = Vector4.One;
        ColorStop2D[] stops = [new(0, red), new(1, blue)];
        ColorStop2D[] collapsedStops = [new(0.5f, red), new(0.5f, blue)];
        Place(0, "Linear light", PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(50, 0), stops), (25, 25, Vector4.Lerp(redLinear, blueLinear, 0.51f)));
        Place(1, "Premul alpha", PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(50, 0), [new(0, red), new(1, new SRgba<float>(0, 0, 1, 0))]), (25, 25, redLinear * 0.49f));
        Place(2, "Hard stop", PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(50, 0), [new(0, red), new(0.5f, red), new(0.5f, blue), new(1, blue)]), (24, 25, redLinear), (25, 25, blueLinear));
        Place(3, "Empty stops", PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(50, 0), []), (25, 25, Vector4.Zero));
        Place(4, "Degenerate", PaintGraph2D.LinearGradient(Vector2.Zero, Vector2.Zero, Vector2.Zero, stops, ExtendMode2D.Pad), (25, 25, Vector4.Zero));
        Place(5, "Repeat span 0", PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(50, 0), collapsedStops, ExtendMode2D.Repeat), (25, 25, Vector4.Zero));
        Place(6, "Reflect span 0", PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(50, 0), collapsedStops, ExtendMode2D.Reflect), (25, 25, Vector4.Zero));
        Place(7, "Radial equal", PaintGraph2D.RadialGradient(new Vector2(25), 10, new Vector2(25), 10, stops, ExtendMode2D.Pad), (25, 25, Vector4.Zero));
        Place(8, "Sweep span 0", PaintGraph2D.SweepGradient(new Vector2(25), 1, 1, stops, ExtendMode2D.Pad), (37, 25, redLinear), (25, 37, blueLinear));
        Place(9, "Sweep repeat 0", PaintGraph2D.SweepGradient(new Vector2(25), 1, 1, stops, ExtendMode2D.Repeat), (37, 25, Vector4.Zero));
        Place(10, "Signed radius", PaintGraph2D.RadialGradient(new Vector2(25), -10, new Vector2(25), 10, stops, ExtendMode2D.Pad), (25, 25, Vector4.Lerp(redLinear, blueLinear, (10 + MathF.Sqrt(0.5f)) / 20)));
        Place(11, "Radius 0", PaintGraph2D.RadialGradient(new Vector2(25), 0, new Vector2(25), 0, stops, ExtendMode2D.Pad), (25, 25, Vector4.Zero));
        Place(12, "Single stop", PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(50, 0), [new(0.5f, blue)]), (25, 25, blueLinear));
        float rightAngle = MathF.Atan2(0.5f, 12.5f);
        Place(13, "Sweep crossing 0", PaintGraph2D.SweepGradient(new Vector2(25), -MathF.PI / 2, MathF.PI / 2, stops, ExtendMode2D.Pad), (37, 25, Vector4.Lerp(redLinear, blueLinear, (rightAngle + (MathF.PI / 2)) / MathF.PI)));

        void Place(int index, string name, PaintGraph2D paint, params (int X, int Y, Vector4 Expected)[] samples)
        {
            int x = 36 + ((index % 7) * 118);
            int y = 1450 + ((index / 7) * 80);
            canvas.FillRect(new Rect2D(x, y, 50, 50), PaintGraph2D.Transform(Matrix3x2.CreateTranslation(x, y), paint));
            canvas.DrawText(engine.CreateLayout(name, options with { FontSize = 10 }, ink), new Vector2(x, y + 54));
            foreach ((int sampleX, int sampleY, Vector4 expected) in samples)
            {
                _paintExpectations.Add((x + sampleX, y + sampleY, expected + (clear * (1 - expected.W)), name));
            }
        }
    }

    private static void CheckBackendPaintPixels(byte[] pixels)
    {
        foreach ((int x, int y, Vector4 color, string name) in _paintExpectations)
        {
            int index = ((y * (int)Width) + x) * 4;
            int[] expected = [EncodeChannel(color.X), EncodeChannel(color.Y), EncodeChannel(color.Z), (int)MathF.Round(color.W * 255)];
            for (int channel = 0; channel < 4; channel++)
            {
                if (Math.Abs(pixels[index + channel] - expected[channel]) > 4)
                {
                    throw new InvalidOperationException($"Backend pixel check failed: {name}, channel {channel}, expected {expected[channel]}, actual {pixels[index + channel]} at ({x},{y}).");
                }
            }
        }
    }

    private static Vector4 ReferenceComposite(Vector4 source, Vector4 backdrop, int mode)
    {
        float sourceAlpha = source.W;
        float backdropAlpha = backdrop.W;
        if (mode <= 12)
        {
            return mode switch
            {
                0 => Vector4.Zero,
                1 => source,
                2 => backdrop,
                3 => source + (backdrop * (1 - sourceAlpha)),
                4 => backdrop + (source * (1 - backdropAlpha)),
                5 => source * backdropAlpha,
                6 => backdrop * sourceAlpha,
                7 => source * (1 - backdropAlpha),
                8 => backdrop * (1 - sourceAlpha),
                9 => (source * backdropAlpha) + (backdrop * (1 - sourceAlpha)),
                10 => (backdrop * sourceAlpha) + (source * (1 - backdropAlpha)),
                11 => (source * (1 - backdropAlpha)) + (backdrop * (1 - sourceAlpha)),
                _ => Vector4.Min(Vector4.One, source + backdrop),
            };
        }

        var sourceRgb = new Vector3(source.X, source.Y, source.Z);
        var backdropRgb = new Vector3(backdrop.X, backdrop.Y, backdrop.Z);
        Vector3 straightSource = sourceAlpha == 0 ? Vector3.Zero : sourceRgb / sourceAlpha;
        Vector3 straightBackdrop = backdropAlpha == 0 ? Vector3.Zero : backdropRgb / backdropAlpha;
        Vector3 blended = ReferenceBlend(straightSource, straightBackdrop, mode);
        Vector3 rgb = (sourceRgb * (1 - backdropAlpha)) + (backdropRgb * (1 - sourceAlpha)) + (blended * sourceAlpha * backdropAlpha);
        return new Vector4(rgb, sourceAlpha + backdropAlpha - (sourceAlpha * backdropAlpha));
    }

    private static Vector3 ReferenceBlend(Vector3 source, Vector3 backdrop, int mode)
    {
        if (mode >= 24)
        {
            return mode switch
            {
                24 => SetLuminosity(SetSaturation(source, Saturation(backdrop)), Luminosity(backdrop)),
                25 => SetLuminosity(SetSaturation(backdrop, Saturation(source)), Luminosity(backdrop)),
                26 => SetLuminosity(source, Luminosity(backdrop)),
                _ => SetLuminosity(backdrop, Luminosity(source)),
            };
        }

        return new Vector3(ReferenceBlendChannel(source.X, backdrop.X, mode), ReferenceBlendChannel(source.Y, backdrop.Y, mode), ReferenceBlendChannel(source.Z, backdrop.Z, mode));
    }

    private static float ReferenceBlendChannel(float source, float backdrop, int mode) => mode switch
    {
        13 => source + backdrop - (source * backdrop),
        14 => backdrop <= 0.5f ? 2 * source * backdrop : 1 - (2 * (1 - source) * (1 - backdrop)),
        15 => Math.Min(source, backdrop),
        16 => Math.Max(source, backdrop),
        17 => backdrop == 0 ? 0 : source == 1 ? 1 : Math.Min(1, backdrop / (1 - source)),
        18 => backdrop == 1 ? 1 : source == 0 ? 0 : 1 - Math.Min(1, (1 - backdrop) / source),
        19 => source <= 0.5f ? 2 * source * backdrop : 1 - (2 * (1 - source) * (1 - backdrop)),
        20 => source <= 0.5f ? backdrop - ((1 - (2 * source)) * backdrop * (1 - backdrop)) : backdrop + (((2 * source) - 1) * (SoftLightCurve(backdrop) - backdrop)),
        21 => Math.Abs(backdrop - source),
        22 => source + backdrop - (2 * source * backdrop),
        _ => source * backdrop,
    };

    private static float SoftLightCurve(float value) => value <= 0.25f ? ((((16 * value) - 12) * value) + 4) * value : MathF.Sqrt(value);

    private static float Luminosity(Vector3 color) => (0.3f * color.X) + (0.59f * color.Y) + (0.11f * color.Z);

    private static float Saturation(Vector3 color) => Math.Max(color.X, Math.Max(color.Y, color.Z)) - Math.Min(color.X, Math.Min(color.Y, color.Z));

    private static Vector3 SetLuminosity(Vector3 color, float luminosity)
    {
        color += new Vector3(luminosity - Luminosity(color));
        float minimum = Math.Min(color.X, Math.Min(color.Y, color.Z));
        float maximum = Math.Max(color.X, Math.Max(color.Y, color.Z));
        if (minimum < 0)
        {
            color = new Vector3(luminosity) + ((color - new Vector3(luminosity)) * luminosity / (luminosity - minimum));
        }

        if (maximum > 1)
        {
            color = new Vector3(luminosity) + ((color - new Vector3(luminosity)) * (1 - luminosity) / (maximum - luminosity));
        }

        return color;
    }

    private static Vector3 SetSaturation(Vector3 color, float saturation)
    {
        float[] values = [color.X, color.Y, color.Z];
        int[] indices = [0, 1, 2];
        Array.Sort(indices, (left, right) => values[left].CompareTo(values[right]));
        float minimum = values[indices[0]];
        float maximum = values[indices[2]];
        values[indices[1]] = maximum > minimum ? (values[indices[1]] - minimum) * saturation / (maximum - minimum) : 0;
        values[indices[2]] = maximum > minimum ? saturation : 0;
        values[indices[0]] = 0;
        return new Vector3(values[0], values[1], values[2]);
    }

    private static Path2D RectanglePath(Rect2D rectangle)
    {
        var path = new PathBuilder2D();
        path.MoveTo(new Vector2(rectangle.X, rectangle.Y));
        path.LineTo(new Vector2(rectangle.X + rectangle.Width, rectangle.Y));
        path.LineTo(new Vector2(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height));
        path.LineTo(new Vector2(rectangle.X, rectangle.Y + rectangle.Height));
        path.Close();
        return path.Build();
    }

    private static Vector4 Decode(SRgba<float> color) => new(DecodeChannel(color.R) * color.A, DecodeChannel(color.G) * color.A, DecodeChannel(color.B) * color.A, color.A);

    private static float DecodeChannel(float value) => value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);

    private static int EncodeChannel(float value) => (int)MathF.Round(Math.Clamp(value <= 0.0031308f ? value * 12.92f : (1.055f * MathF.Pow(value, 1 / 2.4f)) - 0.055f, 0, 1) * 255);
}
```

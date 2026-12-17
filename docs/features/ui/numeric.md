# UI：数値と範囲

音量のような値を選ぶには `Slider` を使います。下限・上限・刻みを先に決めると、表示側でも同じ単位を使えます。

部品の見本：[Slider](components/slider.md) ／ [RangeSlider](components/range-slider.md) ／ [NumericBox](components/numeric-box.md)

## 文字サイズを4段階から選ぶ

つまみを動かして、小・中・大・特大のどれが選ばれたか確認します。ここでは設定値を選ぶだけで、ページの文字サイズは変わりません。

<!-- lumyte:example id=levels kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

string[] sizes = ["小", "中", "大", "特大"];
var level = Signal.Create(2);
return UiPreview.WithText(font =>
    Stack(spacing: 16, with: [Padding.All(16)])[
        Slider(min: 1, max: 4, step: 1, value: (double)level.Value,
            width: 200, height: 36, onChanged: value => level.Value = (int)value),
        Text(value: $"文字サイズ：{sizes[level.Value - 1]}", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(190, 29));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

`onChanged` は操作中のプレビューに使います。保存のように最後に一度だけ行いたい処理は `onCommitted` に分けます。
値を選ばせずに進み具合だけを見せるなら[進捗バー](media.md)を使います。

<!-- docs:from-component slider -->

<!-- docs:from-component range-slider -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

通常のUiApplication、Gridのwith配置、明示的なフォントを借用するParley providerでSlider・RangeSlider・NumericBoxを構築する。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/numeric.md#workflow tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf
```

通常のapplication入力leaseから、scalar/rangeの閉じた操作、pointer dragとkeyboard、NumericBoxのFillを実行する。編集途中の符号、fr-FRの小数、値の受理とsnapshotを確認する。backendはsampleが明示的に所有するTextInputSessionBase実装であり、TextDocumentと既存のconnectionをそのまま使う。

GPU描画、物理入力、Windows TSF、BrowserのOS IMEは検証しない。詳細な判断は[UI-0031](../../adr/ui/UI-0031-numeric-input-and-accepted-values.md)を参照する。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Globalization;
using System.Numerics;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Input.Abstractions;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Numeric.Sample;
using Lumyte.UI.TextEditing.Parley;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.TextEditing.Compose;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Numeric.Sample <explicit-font.ttf>");
    return 2;
}

using var engine = new ParleyTextEngine2D();
string family;
using (FileStream font = File.OpenRead(args[0]))
{
    family = engine.AddFont(font);
}

var provider = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = family });
using var backend = new NumericTextBackend();
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int changed = 0;
int committed = 0;
int numericCommits = 0;
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).UseHeadless(new()
{
    ClientSize = new(320, 160),
    TextInputService = backend,
    TextInputTargets = backend,
}).UseTextInput(_ => provider);
builder.UseWindows(_ => [Window(
    "main",
    "Numeric input",
    root: value =>
{
    context = value;
    return Grid(rows: new UiGridTrack[] { new(40), new(40), new(40) })[
        Slider(min: -10, max: 10, step: 1, testId: "scalar", with: [Grid.Cell(), Padding.All(4)], onChanged: _ => changed++, onCommitted: _ => committed++),
        RangeSlider(min: 0, max: 100, step: 5, value: new Lumyte.UI.Controls.SliderRange(20, 80), testId: "range", with: [Grid.Cell(row: 1), Padding.All(4)]),
        NumericBox(value: 12.5, min: -100, max: 100, culture: CultureInfo.GetCultureInfo("fr-FR"), layoutProvider: provider, testId: "editor", onCommitted: _ => numericCommits++, with: [Grid.Cell(row: 2), Padding.All(4)])];
},
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task run = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
var page = new UiAutomationPage(context!.Automation);
await page.GetByTestId("scalar").SetValueAsync(4);
await page.GetByTestId("range").SetRangeAsync(25, 75);
await page.GetByTestId("editor").FillAsync("-");
await context.Automation.NextFrameAsync();
UiAutomationNode invalid = (await page.SnapshotAsync()).Nodes.Single(node => node.TestId == "editor");
if (invalid.Numeric is not { IsValid: false, Value: 12.5 })
{
    throw new InvalidOperationException("The real NumericBox discarded its incomplete edit.");
}

await page.GetByTestId("editor").FillAsync("23,5");
await context.Automation.NextFrameAsync();
await page.GetByTestId("editor").PressAsync(Key.Enter);
await using (IUiAutomationInputLease lease = await context.Automation.AcquireInputAsync())
{
    await app.Dispatcher.InvokeAsync(() =>
    {
        UiSurface surface = context.View.CurrentSurface!;
        UiAutomationNode scalar = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "scalar");
        Vector2 point = new(scalar.ActionableBounds.X + 10, scalar.ActionableBounds.Y + 10);
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, point));
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, point + new Vector2(100, 0)));
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, point + new Vector2(100, 0)));
        lease.Dispatch(surface, new UiKeyInput(Key.End, true));
        lease.Dispatch(surface, new UiKeyInput(Key.End, false));
    });
}

UiAutomationSnapshot snapshot = await page.SnapshotAsync();
if (snapshot.Nodes.Single(node => node.TestId == "scalar").Numeric?.Value != 10
    || snapshot.Nodes.Single(node => node.TestId == "range").Numeric is not { Lower: 25, Upper: 75 }
    || snapshot.Nodes.Single(node => node.TestId == "editor").Numeric is not { Value: 23.5, IsValid: true }
    || changed < 2 || committed < 2 || numericCommits != 1 || backend.Acquisitions < 3 || snapshot.Nodes.Count != 4)
{
    throw new InvalidOperationException("Normal application input did not reach all three real numeric controls.");
}

await app.StopAsync();
await run;
Console.WriteLine("C6 actual Slider/RangeSlider/NumericBox, normal application leases and real Parley editing passed.");
return 0;
```

## NumericTextBackend

<!-- lumyte:declarations -->
```csharp
using Lumyte.Platform.TextInput.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.Windowing;
using Lumyte.UI.Windowing.TextInput;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.Numeric.Sample;

// An explicitly borrowed deterministic backend, not an OS IME implementation.
internal sealed class NumericTextBackend : ITextInputService, ITextInputQuiescence, ITextInputInputGate, IUiTextInputTargetResolver
{
    private Session? _current;
    private int _gates;

    public TextInputFeatures Features => TextInputFeatures.CommittedText | TextInputFeatures.Composition | TextInputFeatures.Geometry;

    public bool IsInputIdle => _current?.Status.IsComposing != true;

    public bool IsCandidateInputIdle => true;

    internal int Acquisitions { get; private set; }

    public TextInputTarget Resolve(UiWindowId focus, UiWindowId presentation, Guid surface, Guid editor) => new(new WindowId(focus.ManagerId, focus.Value), new WindowId(presentation.ManagerId, presentation.Value), surface, editor);

    public ITextInputSession Begin(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator) => _current = new(target, document, navigator);

    public void Advance() => _current?.Advance();

    public IReadOnlyList<TextInputKey> DrainKeys() => [];

    public IDisposable AcquireInputGate(bool allowComposition = false)
    {
        _gates++;
        Acquisitions++;
        return new Gate(() => _gates--);
    }

    public void Dispose()
    {
        if (_gates != 0)
        {
            throw new InvalidOperationException("A numeric editing lease was leaked.");
        }

        _current?.Dispose();
    }

    private sealed class Gate(Action release) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                release();
            }
        }
    }

    private sealed class Session(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator) : TextInputSessionBase(target, document, navigator, 1)
    {
        protected override void ReleaseCore()
        {
        }
    }
}
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```

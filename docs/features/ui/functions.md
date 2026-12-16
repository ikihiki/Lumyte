# UI：関数コンポーネント

同じ部品を2か所に置くときは、見た目の定義と状態の置き場所を分けて考えます。

## 同じ関数、別々の値

上下のボタンを別々に押してください。押した方の幅だけが変わります。
まずは普通のC#の関数に、呼び出し元で作った2つの `Signal` を一つずつ渡します。

<!-- lumyte:example id=two-buttons kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using static Lumyte.UI.Compose;

var first = Signal.Create(false);
var second = Signal.Create(false);

Lumyte.UI.Compose.Definitions.Widget Bar(Signal<bool> expanded)
{
    float width = expanded.Value ? 240 : 100;
    return Button(width: width, height: 52, onClick: () => expanded.Value = !expanded.Value)[
        Rectangle(width: width, height: 52, fill: SRgba<float>.Orange)];
}

return UiPreview.Show(() => Stack(spacing: 12)[Bar(first), Bar(second)]);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(36, 24));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

## 親に渡す状態と部品に閉じる状態

同じ値を共有したいなら両方に `first` を渡します。部品自身が状態を持つなら、以下の `CounterUi` のように
`[Composable]` を付けた関数の中で `UseSignal` を呼びます。普通のヘルパー関数と違い、同じ部品として再構築される限り初期値は使い直されません。
別の対象へ切り替えて状態をリセットしたいときは `key` を変えます。

次は[選択と切り替え](controls.md)で専用の入力部品を使います。

## 手元での実行と検証

SignalとUseSignalで関数コンポーネントを更新します。入力、状態の保持、型付きプロパティを確認します。

## 実行環境と操作

`CounterUi.Definitions.Counter`へ静的関数だけを定義し、Generatorが外側の`CounterUi.Counter`を生成します。関数の引数はパラメータ、戻り値はUIツリー、`UseSignal`は再構築後も維持する内部状態です。

```csharp
using static Lumyte.UI.Functions.Sample.CounterUi;

var label = Signal.Create("Count");
using var surface = new UiSurface(Counter(label, key: "main"));
```

サンプルは通常のpointer入力で内部カウンターを更新し、引数のSignal変更・明示Rebuildで状態を維持し、Key変更で初期化することを確認します。追加のContextCounterで、共通Useの初回生成・Provide/UseContextによる提供値の更新・入れ子の関数への継承も確認します。OSウインドウ・GPU・独自runtimeは不要です。

```bash
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/functions.md#workflow
```

ソースからのビルドには既存Drawing2DのSlang環境が必要です。Test --suite signals、CIのSamplesとstrict NativeAOT対象へ登録しています。アプリで関数Widgetを定義するprojectには、Composition GeneratorをAnalyzerとして参照してください。

[設計と状態の規則](../../adr/ui/UI-0023-function-widgets-and-local-signals.md)

## 実行コード

<!-- lumyte:example id=workflow -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Functions.Sample.CounterUi;

var label = Signal.Create("Count");
int notified = -1;
using var surface = new UiSurface(Counter(label, onChanged: value => notified = value, key: "main"));
surface.SetViewport(new(120, 40));
surface.UpdateLayout();
surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(1, 1)));
surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(1, 1)));
label.Value = "Updated";
surface.UpdateTree();
Check("Updated: 1");
if (notified != 1)
{
    throw new InvalidOperationException("The callback did not receive the local signal value.");
}

surface.Rebuild(Counter("Rebuilt", start: 99, key: "main"));
surface.UpdateTree();
Check("Rebuilt: 1");
surface.Rebuild(Counter("New identity", start: 99, key: "other"));
surface.UpdateTree();
Check("New identity: 99");
var context = new UiContextKey<string>();
int initializations = 0;
string Initialize()
{
    initializations++;
    return "!";
}

using var provided = new UiSurface(Lumyte.UI.Compose.Provide(context, "Provided", ContextCounter(context, Initialize)));
provided.Rebuild(Lumyte.UI.Compose.Provide(context, "Updated", ContextCounter(context, Initialize)));
provided.UpdateTree();
var outer = (UiFunctionElement)provided.RootElement;
var inner = (UiFunctionElement)outer.Content;
if (initializations != 1 || inner.Content.Widget.AutomationName != "Updated!: 0")
{
    throw new InvalidOperationException("Common Use state or nested context propagation failed.");
}

Console.WriteLine("Function widgets passed: common Use state, inherited context, nested functions, static factories, pointer callback, reactive parameters, persistent local signals and key reset.");

void Check(string expected)
{
    var function = (UiFunctionElement)surface.RootElement;
    if (function.Content.Widget.AutomationName != expected)
    {
        throw new InvalidOperationException($"Expected {expected}, received {function.Content.Widget.AutomationName}.");
    }
}
```

## CounterUi

<!-- lumyte:declarations -->
```csharp
using Lumyte.Composition;
using Lumyte.Signals;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Functions.Sample;

/// <summary>Contains application factories generated from static functions.</summary>
public static partial class CounterUi
{
    /// <summary>Contains only ordinary construction functions, without custom widget subclasses.</summary>
    public static partial class Definitions
    {
        /// <summary>Reads inherited context and retains a custom hook value before returning another function.</summary>
        /// <param name="context">The label context.</param>
        /// <param name="initialize">The first-build suffix factory.</param>
        /// <returns>A nested counter declaration.</returns>
        [Composable(Factory = "CounterUi")]
        public static Widget ContextCounter(UiContextKey<string> context, Func<string> initialize)
        {
            string suffix = Use(initialize);
            return CounterUi.Counter(UseContext(context) + suffix, key: "inner");
        }

        /// <summary>Builds a counter from current parameters and persistent local state.</summary>
        /// <param name="label">The current label.</param>
        /// <param name="start">The initial counter value.</param>
        /// <param name="onChanged">The optional change callback.</param>
        /// <returns>The button representing this function's current UI.</returns>
        [Composable(Factory = "CounterUi")]
        public static Widget Counter(string label, int start = 0, Action<int>? onChanged = null)
        {
            Signal<int> count = UseSignal(start);
            return Button(width: 120, height: 40, automationName: $"{label}: {count.Value}", onClick: () =>
            {
                count.Value++;
                onChanged?.Invoke(count.Peek());
            });
        }
    }
}
```

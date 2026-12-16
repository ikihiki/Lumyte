# UI：入力とキーボードフォーカス

ポインターは押した場所で対象が決まります。キーボードは今フォーカスのある部品に届きます。移動と実行を分けて確かめます。

## Tab で移動し、Enter で決定する

「Tab」を押すと「保存」に移り、もう一度押すと「戻る」に移ります。「Enter」で初めて実行結果が変わります。
下の操作ボタンがキーの押下と解放を C# に送るので、ブラウザー自身の Tab 移動とは別に試せます。WebGPU は不要です。

<!-- lumyte:example id=focus-order kind=signals -->
```csharp
using Lumyte.Input.Abstractions;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var result = Signal.Create("未実行");
var surface = new UiSurface(Stack()[
    Button(width: 100, height: 40, automationName: "保存", onClick: () => result.Value = "保存"),
    Button(width: 100, height: 40, automationName: "戻る", onClick: () => result.Value = "戻る")]);
preview.Own(surface);
surface.SetViewport(new(240, 100));
surface.UpdateLayout();

void Press(Key key)
{
    surface.Dispatch(new UiKeyInput(key, true));
    surface.Dispatch(new UiKeyInput(key, false));
    surface.UpdateTree();
    surface.UpdateLayout();
}

preview.Text("フォーカス", () => surface.FocusedElement?.Widget.AutomationName ?? "なし");
preview.Text("実行結果", () => result.Value);
preview.Button("Tab", () => Press(Key.Tab));
preview.Button("Enter", () => Press(Key.Enter));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("Tab");
if (surface.FocusedElement?.Widget.AutomationName != "保存" || result.Value != "未実行")
    throw new InvalidOperationException("Moving focus must not submit.");
preview.Invoke("Tab");
preview.Invoke("Enter");
if (result.Value != "戻る") throw new InvalidOperationException("Activate the focused button.");
```

## 入力経路は一つにする

`automationName` は表示用の文字ではなく、操作の対象を識別するための名前です。実画面では見えるラベルも付け、キーの移動順と見た目の並びを合わせます。
標準ホストが送る Enter を処理した上で、同じ操作をもう一度直接呼ぶと二重に実行されます。

## チャレンジ：フォーカスと実行結果を違う値にするには？

<!-- docs:hint -->

Enter で実行した後、操作せずに移動します。

<!-- docs:answer -->

リセット後に Tab → Enter → Tab。実行結果は「保存」のまま、フォーカスだけが「戻る」に移動します。

<!-- docs:end -->

[マウスの入力範囲](../headless.md) ／ [Windows の文字入力](../text-editing.md) ／ [ゲームの操作割り当て](../tutorial/game.md#example-game-commands)

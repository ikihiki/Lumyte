# UI：ボタン（Button）

保存や送信など、一度だけ命令を実行する部品です。押した状態を保持する場合は ToggleButton を使います。

## 押した結果を表示する

「保存」を押すと「未保存」が「保存しました」に変わります。ここでは保存の結果だけを表現し、ファイルには書き込みません。

<!-- lumyte:example id=save kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var saved = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Button(width: 128, height: 40, automationName: "保存",
            onClick: () => saved.Value = true)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.10f, 0.36f, 0.65f, 1))],
            Text(value: "保存", layoutProvider: font, with: [Align.Center()])
        ],
        Text(value: saved.Value ? "保存しました" : "未保存", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(52, 32));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 繰り返し押せないようにする

送信後は無効にします。ここでは文字でも完了を伝えています。

<!-- lumyte:example id=send-once kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var sent = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Button(width: 152, height: 40, isEnabled: !sent.Value,
            onClick: () => sent.Value = true, automationName: "送信")[
            Button.Background()[Rectangle(fill: sent.Value
                ? SRgba<float>.Gray : new SRgba<float>(0.08f, 0.4f, 0.5f, 1))],
            Text(value: sent.Value ? "送信済み" : "送信", layoutProvider: font,
                with: [Align.Center()])]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(44, 38));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## バリエーションを試す

[保存とキャンセルを横に並べる](../tutorial/layout.md) — ボタンの役割はそのままに、結果を一つのラベルにまとめます。

## 状態とイベント

`onClick` は押して離したときの処理です。状態は再構築の外で作ります。`Button.Background()` と本文を分けると、同じ背景で文言を変更できます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `onClick` | null | 確定時に呼ぶ処理 |
| `isEnabled` | true | 入力を受け付けるか |
| `focusable` | true | フォーカスの対象にするか |

## キーボードとアクセシビリティ

フォーカスのあるボタンで Enter と Space の動作を確認します。アイコンだけの場合も `automationName` に動作を表す名前を付けます。

## 注意点

通常の子は一つです。文字とアイコンを並べるときは一つの Stack にまとめます。

## 関連項目

[ToggleButton](toggle-button.md) ／ [Text](text.md) ／ [Stack](stack.md) ／ [使い方を組み合わせる](../getting-started.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Button 定義](../../../../src/UI/Lumyte.UI/Compose.Button.cs)

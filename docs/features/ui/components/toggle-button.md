# UI：トグルボタン（ToggleButton）

お気に入りのように、押した後も選択が残るボタンです。

## 基本の使い方

星の代わりに文字で状態を表示します。もう一度押すと解除します。

<!-- lumyte:example id=try-toggle-button kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var pinned = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        ToggleButton(isChecked: pinned.Value, automationName: "お気に入り",
            height: 40, onChanged: v => pinned.Value = v)[
            Text(value: pinned.Value ? "お気に入り済み" : "お気に入り", layoutProvider: font)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(28, 34));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## バリエーションを試す

[一時的な選択と設定を比較する](../components/switch.md) — 操作モードを残す場合と、アプリ全体の設定を変える場合のラベルを比べます。

## 状態とイベント

`onChanged` で新しい値を受け取り、ラベルとマークを同期します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isChecked` | false | 選択状態 |
| `onChanged` | null | 変更通知 |
| `markSize` | 18 | 印の大きさ |

## キーボードとアクセシビリティ

Enter または Space で切り替えます。選択状態は色だけに頼らず伝えます。

## 注意点

排他選択は RadioGroup に任せると二重選択を避けられます。

## 関連項目

[Switch](switch.md) ／ [Button](button.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の ToggleButton 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.ToggleButton.cs)

# UI：トグルボタン（ToggleButton）

押すたびに選択と解除を切り替えます。

## 選択状態

`isChecked` で選択状態を指定します。

<!-- lumyte:example id=look-toggle-button kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    Stack(width: 240, height: 36, orientation: UiOrientation.Horizontal, spacing: 16,
        with: [Align.Center()])[
        ToggleButton(isChecked: false, width: 112, height: 36, automationName: "お気に入り")[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "お気に入り"))],
        ToggleButton(isChecked: true, width: 112, height: 36, automationName: "お気に入り")[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "お気に入り"))]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`isChecked` で左のボタンの状態を変えます。

## テーマ・スタイルのリファレンス

`ToggleButtonStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 既定値 |
| --- | --- | --- |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnPrimary` |
| `TrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` |
| `SelectedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` |
| `HoverTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Outline` |
| `PressedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` |
| `DisabledTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` |
| `DisabledForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` |
| `MarkSize` | `float?`、有限・0以上 | `18` |
| `Gap` | `float?`、有限・0以上 | `6` |
| `CornerRadius` | `float?`、有限・0以上 | `4` |

IsCheckedでSelectedTrackColorを選びます。子Textの文字設定とは独立です。

状態色は無効→pressed→hover→通常の順で選びます。該当する状態プロパティのない部品には、その状態色はありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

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

## 関連部品

[お気に入りを切り替える](../controls.md#example-try-toggle-button) ／ [Switch](switch.md) ／ [Button](button.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の ToggleButton 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.ToggleButton.cs)

<!-- docs:guide-examples -->

## お気に入りを切り替える

星の代わりに文字で状態を表示します。もう一度押すと解除します。

<!-- lumyte:example id=try-toggle-button kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var pinned = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        ToggleButton(isChecked: pinned.Value, automationName: "お気に入り",
            height: 40, onChanged: v => pinned.Value = v)[
            Text(value: pinned.Value ? "お気に入り済み" : "お気に入り")]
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

[一時的な選択と設定を比較する](../components/switch.md) — 操作モードを残す場合と、アプリ全体の設定を変える場合のラベルを比べます。

`onChanged` で新しい値を受け取り、ラベルとマークを同期します。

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

`ToggleButtonStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new ToggleButtonStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnPrimary` | マーク・記号の描画色（子Textの文字色ではありません） |
| `ForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Foreground` を供給する参照。解決後は同じ制約を適用 |
| `TrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 通常時のトラック色 |
| `TrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `TrackColor` を供給する参照。解決後は同じ制約を適用 |
| `SelectedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 選択／オン時のトラック色 |
| `SelectedTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectedTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `HoverTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Outline` | ホバー時のトラック色 |
| `HoverTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `PressedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 押下時のトラック色 |
| `PressedTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `PressedTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 無効時のトラック色 |
| `DisabledTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時のマーク・記号の描画色 |
| `DisabledForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledForeground` を供給する参照。解決後は同じ制約を適用 |
| `MarkSize` | `float?`、有限・0以上 | `18` | マーク領域の寸法（論理単位） |
| `MarkSizeToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `MarkSize` を供給する参照。解決後は同じ制約を適用 |
| `Gap` | `float?`、有限・0以上 | `6` | マークと内容の間隔（論理単位） |
| `GapToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `Gap` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | `float?`、有限・0以上 | `4` | 標準描画の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |

IsCheckedでSelectedTrackColorを選びます。子Textの文字設定とは独立です。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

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

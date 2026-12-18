# UI：チェックボックス（CheckBox）

複数の項目を個別に選ぶために使います。

<!-- lumyte:example id=look-basic kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    CheckBox(isChecked: true,        automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## 選択状態

`isChecked` で未選択・選択・一部を示します。

<!-- lumyte:example id=look-state kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 114, height: 22, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isChecked: false,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(threeState: true,isChecked: (bool?)null,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) })
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## サイズ

`markSize` でマークの大きさを変えます。

<!-- lumyte:example id=look-size kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 160, height: 28, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 16, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 20, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 24, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 28, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) })
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## カラー

`trackColor` で背景の色を変えます。

<!-- lumyte:example id=look-color kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 160, height: 22, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.17f, 0.39f, 0.79f, 1), SelectedTrackColor = new SRgba<float>(0.17f, 0.39f, 0.79f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.45f, 0.31f, 0.75f, 1), SelectedTrackColor = new SRgba<float>(0.45f, 0.31f, 0.75f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.74f, 0.23f, 0.33f, 1), SelectedTrackColor = new SRgba<float>(0.74f, 0.23f, 0.33f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) })
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## 無効

`isEnabled: false` で操作を無効にします。

<!-- lumyte:example id=look-disabled kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 68, height: 22, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isEnabled: false,isChecked: false,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), SelectedTrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) }),
        CheckBox(isEnabled: false,isChecked: true,            automationName: "確認",with: [Align.Center()],style: new Lumyte.UI.Controls.CheckBoxStyle { MarkSize = 22, Gap = 0, TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), SelectedTrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1) })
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

`isChecked` で選択状態を試せます。

## テーマ・スタイルのリファレンス

`CheckBoxStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new CheckBoxStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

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

Backgroundスロットは背面に描画します。マークの標準描画は残り、子Textの文字色とは別設定です。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `markSize` | 18 | マークの寸法 |
| `trackColor` | 青系 | 背景色 |
| `isEnabled` | true | 入力を受け付けるか |
| `isChecked` | false | チェック状態 |
| `threeState` | false | null を含めて切り替える |
| `onChanged` | null | 新しい状態を受け取る |

## キーボードとアクセシビリティ

Space で切り替えます。どの項目への同意かをラベルに書きます。

## 注意点

無効の見本では `trackColor` も灰色に指定しています。
未決定と未選択を区別する場合は、`null` を `false` に変換せず保持します。

## 関連部品

[状態とイベント](../concepts/state.md) ／ [操作例](../controls.md#example-consent) ／ [RadioGroup](radio-group.md) ／ [Switch](switch.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の CheckBox 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.CheckBox.cs)

<!-- docs:guide-examples -->

## 確認の有無を表示する

チェックを入れたり外したりして、下の案内を確認します。

<!-- lumyte:example id=consent kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var agreed = Signal.Create<bool?>(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        CheckBox(isChecked: agreed.Value, onChanged: v => agreed.Value = v,
            height: 36, automationName: "手順を確認しました")[
            Text(value: "手順を確認しました")],
        Text(value: agreed.Value == true ? "次へ進めます" : "確認待ち")
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(26, 32));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 未決定を区別する

「全選択」を押すたび、未選択 → 選択 → 一部のみの順に変わります。

<!-- lumyte:example id=mixed kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var all = Signal.Create<bool?>(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        CheckBox(threeState: true, isChecked: all.Value, height: 36,
            onChanged: v => all.Value = v, automationName: "全選択")[
            Text(value: "全選択")],
        Text(value: all.Value switch { true => "選択", false => "未選択", null => "一部のみ" })
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(27, 33));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

[一つだけ選ぶ](../components/radio-group.md) — 複数項目を独立にチェックしたい場合と違い、一つを選ぶと他は解除されます。

`onChanged` は `bool?` を渡します。三状態では `null` を「一部のみ」などの意味に割り当てられます。

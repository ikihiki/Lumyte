# UI：スイッチ（Switch）

通知などの設定をオン・オフします。

<!-- lumyte:example id=look-basic kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Switch(isOn: true,        automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## オフとオン

`isOn` でオンとオフを切り替えます。

<!-- lumyte:example id=look-state kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 104, height: 40, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isOn: false,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) })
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

`markSize` でスイッチの大きさを変えます。

<!-- lumyte:example id=look-size kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 216, height: 48, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 24, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 32, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 48, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) })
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

`trackColor` でトラックの色を変えます。

<!-- lumyte:example id=look-color kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 232, height: 40, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), SelectedTrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.17f, 0.39f, 0.79f, 1), SelectedTrackColor = new SRgba<float>(0.17f, 0.39f, 0.79f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.45f, 0.31f, 0.75f, 1), SelectedTrackColor = new SRgba<float>(0.45f, 0.31f, 0.75f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.74f, 0.23f, 0.33f, 1), SelectedTrackColor = new SRgba<float>(0.74f, 0.23f, 0.33f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) })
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
    Stack(width: 104, height: 40, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isEnabled: false,isOn: false,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), SelectedTrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) }),
        Switch(isEnabled: false,isOn: true,            automationName: "通知",with: [Align.Center()],style: new Lumyte.UI.Controls.SwitchStyle { MarkSize = 40, Gap = 0, TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), SelectedTrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1) })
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

`isOn` と `markSize` で状態と大きさを試せます。

## テーマ・スタイルのリファレンス

`SwitchStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new SwitchStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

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
| `CornerRadius` | `float?`、有限・0以上 | `9` | 標準描画の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |

IsOnでSelectedTrackColorを選びます。子Textの文字設定とは独立です。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `trackColor` | 青系 | トラックの色 |
| `isEnabled` | true | 入力を受け付けるか |
| `isOn` | false | 有効かどうか |
| `onChanged` | null | 変更後の bool を受け取る |
| `markSize` | 18 | マークの基準寸法 |
| `gap` | 6 | ラベルまでの間隔 |

## キーボードとアクセシビリティ

フォーカスして Space で切り替えます。ラベルは「通知を有効にする」のように固定し、状態を別に読み取れるようにします。

## 注意点

無効の見本では `trackColor` も灰色に指定しています。
未決定を含む三状態は表せません。三状態には CheckBox を使います。

## 関連部品

[状態とイベント](../concepts/state.md) ／ [操作例](../controls.md#example-notifications) ／ [CheckBox](check-box.md) ／ [ToggleButton](toggle-button.md) ／ [Slider](slider.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Switch 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Switch.cs)

<!-- docs:guide-examples -->

## 通知を切り替える

`onChanged` で通知設定を更新します。

<!-- lumyte:example id=notifications kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var notify = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Switch(isOn: notify.Value, onChanged: value => notify.Value = value,
            height: 36, automationName: "通知を有効にする")[
            Text(value: "通知を有効にする")],
        Text(value: notify.Value ? "通知：オン" : "通知：オフ")
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(33, 34));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 利用できない設定を示す

`isEnabled` で入力を止め、ラベルで理由を示します。

<!-- lumyte:example id=locked kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Switch(isEnabled: false, automationName: "自動同期")[
            Text(value: "自動同期")],
        Text(value: "ログインが必要です")
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[通知と音量を同じ画面に置く](../tutorial/inputs.md) — 別の項目を変更しても通知の状態を保つ例です。

`isOn` で状態を渡し、`onChanged` で通知された新しい値を保存します。手動で再反転しません。

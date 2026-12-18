# UI：スクロールバー（ScrollBar）

表示領域の位置を別の部品から変更します。

## スクロール位置

`controller` で表示位置を共有します。

<!-- lumyte:example id=try-scroll-bar kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var scroll = new ScrollController();
return UiPreview.Show(() =>
    Grid(columns: new UiGridTrack[] { new(200), new(20) }, height: 144)[
        ScrollView(controller: scroll, with: [Grid.Cell()])[Stack()[
            Rectangle(height: 144, fill: SRgba<float>.Blue),
            Rectangle(height: 144, fill: SRgba<float>.Orange)]],
        ScrollBar(controller: scroll, with: [Grid.Cell(column: 1)])
    ], resource: scroll);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`thumbColor` でつまみの色を変えられます。

## 見本の補足

右のバーで上端と下端の間を移動します。

[ボタンから直接移動する](../components/scroll-view.md) — 同じスクロール位置をプログラムから変更できます。

## 状態とイベント

表示枠とバーに同一の `controller` を渡すと、片方からの移動がもう一方にも反映されます。

## テーマ・スタイルのリファレンス

`ScrollBarStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new ScrollBarStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `TrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 通常時のトラック色 |
| `TrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `TrackColor` を供給する参照。解決後は同じ制約を適用 |
| `ThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 通常時のつまみ色 |
| `ThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `ThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `HoverThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Outline` | ホバー時のつまみ色 |
| `HoverThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `PressedThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 押下／ドラッグ時のつまみ色 |
| `PressedThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `PressedThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 無効時のトラック色 |
| `DisabledTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時のつまみ色 |
| `DisabledThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | `float?`、有限・0以上 | `0` | 標準描画の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |
| `MinimumThumbSize` | `float?`、有限・0以上 | `12` | つまみの最小長（論理単位） |
| `MinimumThumbSizeToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `MinimumThumbSize` を供給する参照。解決後は同じ制約を適用 |

MinimumThumbSizeはつまみの最小長です。スクロール範囲や現在位置はControllerが所有します。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `orientation` | Vertical | 移動方向 |
| `lineStep` | 20 | 矢印キーの移動量 |
| `minimumThumbSize` | 16 | つまみの最小長 |

## キーボードとアクセシビリティ

矢印キーで少しずつ、Home / End で端に移動します。

## 注意点

表示枠とバーで移動方向を一致させます。

## 関連部品

[ScrollView](scroll-view.md) ／ [Grid](grid.md) ／ [使い方を組み合わせる](../scroll.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の ScrollBar 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.ScrollBar.cs)

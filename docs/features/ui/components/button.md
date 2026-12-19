# UI：ボタン（Button）

保存や送信などの操作を実行するボタンです。

## Playground

`width` と `fill` で幅や背景色を試せます。

## スタイル

`Button.Background()` で背景を変えます。

<!-- lumyte:example id=look-style kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    Stack(width: 308, height: 38, orientation: UiOrientation.Horizontal, spacing: 12,
        with: [Align.Center()])[
        Button(width: 68, height: 38, automationName: "保存")[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 68, height: 38, automationName: "保存")[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.89f, 0.96f, 0.94f, 1))],
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "保存", with: [Align.Center()]))],
        Button(width: 68, height: 38, automationName: "保存",
            with: [Border.Stroke(new SRgba<float>(0.03f, 0.49f, 0.45f, 1), 1)])[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "保存", with: [Align.Center()]))],
        Button(width: 68, height: 38, automationName: "保存")[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "保存", with: [Align.Center()]))]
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

`width` と `height` で幅と高さを指定します。

<!-- lumyte:example id=look-size kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(light =>
    Stack(width: 308, height: 46, orientation: UiOrientation.Horizontal, spacing: 12,
        with: [Align.Center()])[
        Button(width: 50, height: 26, automationName: "保存",
            with: [Align.Center()])[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 60, height: 32, automationName: "保存",
            with: [Align.Center()])[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 72, height: 38, automationName: "保存",
            with: [Align.Center()])[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 90, height: 46, automationName: "保存",
            with: [Align.Center()])[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]]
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

`Rectangle` の `fill` で背景色を変えます。

<!-- lumyte:example id=look-color kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(light =>
    Stack(width: 311, height: 38, orientation: UiOrientation.Horizontal, spacing: 9,
        with: [Align.Center()])[
        Button(width: 55, height: 38, automationName: "保存")[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.14f, 0.23f, 0.29f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 55, height: 38, automationName: "保存")[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 55, height: 38, automationName: "保存")[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.17f, 0.39f, 0.79f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 55, height: 38, automationName: "保存")[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.45f, 0.31f, 0.75f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]],
        Button(width: 55, height: 38, automationName: "保存")[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.74f, 0.23f, 0.33f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## アイコン

`Icon` の `source` で図柄を選びます。

<!-- lumyte:example id=look-icon kind=drawing2d -->
```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Media;
using static Lumyte.UI.Compose;

var path = new PathBuilder2D();
path.MoveTo(new(0, 5));
path.LineTo(new(5, 5));
path.LineTo(new(5, 0));
path.LineTo(new(7, 0));
path.LineTo(new(7, 5));
path.LineTo(new(12, 5));
path.LineTo(new(12, 7));
path.LineTo(new(7, 7));
path.LineTo(new(7, 12));
path.LineTo(new(5, 12));
path.LineTo(new(5, 7));
path.LineTo(new(0, 7));
path.Close();
var plus = IconSource.Vector(path.Build(), new(0, 0, 12, 12),
    PaintGraph2D.Solid(new(1, 1, 1, 1)));
var color = new SRgba<float>(0.03f, 0.49f, 0.45f, 1);

return UiPreview.WithText(font =>
    Stack(width: 234, height: 38, orientation: UiOrientation.Horizontal, spacing: 12,
        with: [Align.Center()])[
        Button(width: 86, height: 38, automationName: "追加")[
            Button.Background()[Rectangle(fill: color)],
            Stack(width: 54, height: 24, orientation: UiOrientation.Horizontal,
                spacing: 6, with: [Align.Center()])[
                Icon(source: plus, size: 14, with: [Align.Center()]),
                Text(value: "追加", with: [Align.Center()])]],
        Button(width: 86, height: 38, automationName: "追加")[
            Button.Background()[Rectangle(fill: color)],
            Stack(width: 54, height: 24, orientation: UiOrientation.Horizontal,
                spacing: 6, with: [Align.Center()])[
                Text(value: "追加", with: [Align.Center()]),
                Icon(source: plus, size: 14, with: [Align.Center()])]],
        Button(width: 38, height: 38, automationName: "追加")[
            Button.Background()[Rectangle(fill: color)],
            Icon(source: plus, size: 14, with: [Align.Center()])]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## テーマ・スタイルのリファレンス

登録キー：`ButtonStyle.ThemeKey`。個別指定：`Button(style: new ButtonStyle { ... })`。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Background` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 通常背景。Filled以外でも明示すると塗りを描画 |
| `BackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Background` を供給する参照。解決後は同じ制約を適用 |
| `HoverBackground` | `SRgba<float>?`、各成分0〜1 | `Background` → `Colors.Primary` | 有効かつホバー中の背景 |
| `HoverBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverBackground` を供給する参照。解決後は同じ制約を適用 |
| `PressedBackground` | `SRgba<float>?`、各成分0〜1 | `Background` → `Colors.Primary` | 有効かつ押下中の背景。ホバーより優先 |
| `PressedBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `PressedBackground` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | float?、有限・0以上 | `4` | 塗り・枠・フォーカス枠の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |

無効時の背景は `Colors.DisabledSurface`、通常の枠は `Colors.Outline`、無効時の枠は `Colors.OnDisabledSurface` です。これらの専用Styleプロパティはありません。

`Button.Background()[...]` の明示指定（空も含む）は標準背景・枠を置き換えます。`variant`・`size` は直接引数です。子Textは文字設定を継承し、`OnPrimary` へ自動変更されません。

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `width` / `height` | 自動 | ボタンの幅と高さ |
| `onClick` | null | 確定時に呼ぶ処理 |
| `isEnabled` | true | 入力を受け付けるか |
| `focusable` | true | フォーカスの対象にするか |

## キーボードとアクセシビリティ

フォーカスのあるボタンで Enter と Space の動作を確認します。アイコンだけの場合も `automationName` に動作を表す名前を付けます。

## 注意点

通常の子は一つです。文字とアイコンを並べるときは一つの Stack にまとめます。

## 関連部品

[状態とイベント](../concepts/state.md) ／ [操作例](../concepts/state.md#example-save) ／ [ToggleButton](toggle-button.md) ／ [Text](text.md) ／ [Stack](stack.md) ／ [使い方を組み合わせる](../getting-started.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Button 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Button.cs)

<!-- docs:guide-examples -->

## ボタンとラベルをつなぐ

`Text` の `value` でラベルの文言を変えます。

<!-- lumyte:example id=save kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var saved = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Button(width: 128, height: 40, automationName: "保存",
            onClick: () => saved.Value = true)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.10f, 0.36f, 0.65f, 1))],
            Style(new Lumyte.UI.Styling.UiStyle { Text = new() { Foreground = new SRgba<float>(0.96f, 0.97f, 0.99f, 1) } })[Text(value: "保存", with: [Align.Center()])]
        ],
        Text(value: saved.Value ? "保存しました" : "未保存")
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

## クリックで状態を更新する

`onClick` で Signal の値を更新します。

「保存」を押すと `saved.Value` が `true` になり、ラベルが「未保存」から「保存しました」に変わります。ファイルには書き込みません。
状態を作るのは再構築の外です。ボタンとラベルをつなぐ部分を抜き出すと次のようになります。

```csharp
var saved = Signal.Create(false);

Button(onClick: () => saved.Value = true);
Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: saved.Value ? "保存しました" : "未保存"));
```

## 二重送信を防ぐ

送信後に `isEnabled` を `false` にします。

<!-- lumyte:example id=send-once kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var sent = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Button(width: 152, height: 40, isEnabled: !sent.Value,
            onClick: () => sent.Value = true, automationName: "送信")[
            Button.Background()[Rectangle(fill: sent.Value
                ? SRgba<float>.Gray : new SRgba<float>(0.08f, 0.4f, 0.5f, 1))],
            Text(value: sent.Value ? "送信済み" : "送信",                 with: [Align.Center()])]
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

[保存と取り消しを横に並べる](../tutorial/draft.md) — 変更があるときだけボタンを有効にします。

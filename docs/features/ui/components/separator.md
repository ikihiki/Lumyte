# UI：区切り線（Separator）

異なるグループを一本の線で分けます。

## 区切り線

`color` で区切り線の色を変えます。

<!-- lumyte:example id=try-separator kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: "設定", layoutProvider: font),
        Separator(width: 240, color: new SRgba<float>(0.4f, 0.55f, 0.7f, 1)),
        Text(value: "通知", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`thickness` で区切り線の太さを変えます。

## 見本の補足

見出しと設定項目の間に水平線を引きます。

[背景色で領域を分ける](../components/panel.md) — 線ではなく面全体で区切りを表現します。

## 状態とイベント

縦に区切るときは `orientation` を Vertical にして高さを指定します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `orientation` | Horizontal | 方向 |
| `thickness` | 1 | 太さ |
| `color` | 透明 | 線の色 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

既定色は透明です。背景と区別できる色を明示します。

## 関連部品

[Stack](stack.md) ／ [Rectangle](rectangle.md) ／ [使い方を組み合わせる](../layout.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Separator 定義](../../../../src/UI/Lumyte.UI/Compose.Separator.cs)

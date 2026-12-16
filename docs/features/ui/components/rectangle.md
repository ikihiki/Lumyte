# UI：矩形（Rectangle）

色面を描きます。ボタンやゲージに意味を持たせるのは親の役割です。

## 基本の使い方

適用済みの設定を色と文字の両方で示します。

<!-- lumyte:example id=try-rectangle kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Rectangle(width: 120, height: 10, fill: new SRgba<float>(0.1f, 0.8f, 0.66f, 1)),
        Text(value: "適用済み", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## バリエーションを試す

[同じ矩形の色を変える](../getting-started.md) — 押すたびに Signal を反転し、塗り色を変えます。

## 状態とイベント

`fill` に状態から選んだ色を渡します。色成分は0から1です。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `fill` | 透明 | 塗り色 |
| `width` | 未指定 | 幅 |
| `height` | 未指定 | 高さ |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

矩形だけではクリックを受けるボタンにはなりません。

## 関連項目

[Button](button.md) ／ [Panel](panel.md) ／ [使い方を組み合わせる](../getting-started.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Rectangle 定義](../../../../src/UI/Lumyte.UI/Compose.Rectangle.cs)

# UI：サイズ指定（SizedBox）

余白や固定寸法の領域を確保します。

## 余白

`height` で縦の余白を取ります。

<!-- lumyte:example id=try-sized-box kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: "設定", layoutProvider: font),
        SizedBox(height: 24),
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

`height` で行間の余白を変えます。

## 見本の補足

セクションの途中だけに高さ24の空きを入れます。

[空の領域を入れずに間隔を取る](../layout.md) — 同じ距離を繰り返す場合は親でまとめて間隔を指定します。

## 状態とイベント

内容を入れずに使うと、指定した大きさの空きを作れます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `width` | 未指定 | 幅 |
| `height` | 未指定 | 高さ |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

すべての間隔が同じなら、空の子を増やさず Stack の spacing を使います。

## 関連部品

[Stack](stack.md) ／ [Separator](separator.md) ／ [使い方を組み合わせる](../layout.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の SizedBox 定義](../../../../src/UI/Lumyte.UI/Compose.SizedBox.cs)

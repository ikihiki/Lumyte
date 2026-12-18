# UI：矩形（Rectangle）

背景や印に使う色面を描きます。

## 色

`fill` で矩形を塗る色を指定します。

<!-- lumyte:example id=try-rectangle kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Rectangle(width: 120, height: 10, fill: new SRgba<float>(0.1f, 0.8f, 0.66f, 1),
        with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`fill` で矩形の色を変えます。

## 見本の補足

幅 120、高さ 10 の矩形に一色を塗っています。

[同じ矩形の色を変える](../getting-started.md) — 押すたびに青とオレンジを切り替えます。

## 状態とイベント

`fill` に状態から選んだ色を渡します。色成分は0から1です。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 専用ThemeKeyなし。 |
| 継承と適用範囲 | `Colors.Surface` などの値は、明示的に参照した場合だけ使います。 |
| 個別指定・制限 | 塗りは `fill` の直接引数です。`Rectangle(fill: theme.Colors.Surface)` のように指定します。Themeスコープだけでは塗り色は変わりません。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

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

## 関連部品

[Button](button.md) ／ [Panel](panel.md) ／ [使い方を組み合わせる](../getting-started.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Rectangle 定義](../../../../src/UI/Lumyte.UI.Core/Compose.Rectangle.cs)

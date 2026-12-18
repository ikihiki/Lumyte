# UI：アイコン（Icon）

小さな図柄で操作や状態を示します。

## 図柄

`source` で表示する図柄を指定します。

<!-- lumyte:example id=try-icon kind=drawing2d -->
```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Media;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var path = new PathBuilder2D();
path.MoveTo(new(0, 0));
path.LineTo(new(12, 6));
path.LineTo(new(0, 12));
path.Close();
var play = IconSource.Vector(path.Build(), new(0, 0, 12, 12),
    PaintGraph2D.Solid(new(0.2f, 0.8f, 0.65f, 1)));

return UiPreview.Show(() =>
    Icon(source: play, size: 36, automationName: "再生",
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

`size` でアイコンの大きさを変えます。

## 見本の補足

三角形をベクターのパスで定義します。ファイルの読み込みは不要です。

[クリックできる背景と組み合わせる](../components/button.md) — 通常の子を Text から Icon に替えるときも、操作の名前は Button に残します。

## 状態とイベント

`IconSource.Vector` の第2引数は元の図形の範囲です。表示寸法は `size` で決めます。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 専用ThemeKeyなし。 |
| 継承と適用範囲 | 既に作成した画像・ベクター・glyphのsourceを使います。 |
| 個別指定・制限 | 色・形は `IconSource` 側で定義します。glyph sourceは準備済みの文字描画であり、`Typography.Body` や `Style.Text` による再整形は行いません。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `source` | null | 図形や画像などの供給元 |
| `size` | 16 | 基準サイズ |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

画像を使う場合は描画が完了するまで元のリソースを保持します。

## 関連部品

[Image](image.md) ／ [Button](button.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の Icon 定義](../../../../src/UI/Lumyte.UI.Media/Compose.Icon.cs)

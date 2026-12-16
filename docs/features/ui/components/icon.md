# UI：アイコン（Icon）

小さな図形を決まった領域に収めて表示します。

## 基本の使い方

三角形をベクターのパスで定義します。ファイルの読み込みは不要です。

<!-- lumyte:example id=try-icon kind=drawing2d -->
```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Media;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var path = new PathBuilder2D();
path.MoveTo(new(0, 0));
path.LineTo(new(12, 6));
path.LineTo(new(0, 12));
path.Close();
var play = IconSource.Vector(path.Build(), new(0, 0, 12, 12),
    PaintGraph2D.Solid(new(0.2f, 0.8f, 0.65f, 1)));

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Icon(source: play, size: 36, automationName: "再生"),
        Text(value: "再生", layoutProvider: font)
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

[クリックできる背景と組み合わせる](../components/button.md) — 通常の子を Text から Icon に替えるときも、操作の名前は Button に残します。

## 状態とイベント

`IconSource.Vector` の第2引数は元の図形の範囲です。表示寸法は `size` で決めます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `source` | null | 図形や画像などの供給元 |
| `size` | 16 | 基準サイズ |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

画像を使う場合は描画が完了するまで元のリソースを保持します。

## 関連項目

[Image](image.md) ／ [Button](button.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の Icon 定義](../../../../src/UI/Lumyte.UI.Media/Compose.Icon.cs)

# UI：画像（Image）

準備済みの画像を表示します。

## 読み込み待ち

`placeholderSize` で画像の領域を確保します。

<!-- lumyte:example id=try-image kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Separator(color: SRgba<float>.Gray),
        Image(placeholderSize: new System.Numerics.Vector2(120, 48)),
        Separator(color: SRgba<float>.Gray),
        Text(value: "画像の読み込み待ち")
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

`height` で読み込み待ちの領域の高さを変えます。

## 見本の補足

画像を読み込む前でも、2本の線の間に高さ48の領域を予約できます。この例はネットワークや画像ファイルに依存しません。

[ファイルを使わずに絵を描く](../components/icon.md) — 小さな記号だけならベクターのパスでも表現できます。

## 状態とイベント

読み込み後に `source` を `PreparedImage` へ差し替えます。`stretch` は縦横比を維持する Uniform が既定です。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 専用ThemeKeyなし。 |
| 継承と適用範囲 | ThemeやStyleで画像の画素や色を自動変更しません。 |
| 個別指定・制限 | `source`・`stretch`・寸法を直接指定します。テーマ別画像が必要なら、使用する画像sourceをアプリ側で切り替えます。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `source` | null | 準備済み画像 |
| `placeholderSize` | 0 × 0 | 読み込み前の寸法 |
| `stretch` | Uniform | 表示領域への収め方 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

ファイルパスを直接渡す API ではありません。GPU の処理完了までテクスチャを保持します。

## 関連部品

[Icon](icon.md) ／ [SizedBox](sized-box.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の Image 定義](../../../../src/UI/Lumyte.UI.Media/Compose.Image.cs)

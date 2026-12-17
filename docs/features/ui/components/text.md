# UI：テキスト表示（Text）

編集しない文字を表示します。

## 折り返し

`width` で文の折り返し位置が変わります。

<!-- lumyte:example id=try-text kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: "設定を保存しました", width: 220),
        Text(value: "設定を保存しました", width: 100)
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

`value` で上の行の文字を変えます。

## 見本の補足

同じ文でも、幅を狭くすると折り返し位置が変わります。

[文字と状態を同期する](../components/slider.md) — 数値が変わるたびにラベルの文字列を組み立て直します。

## 状態とイベント

`value` に状態から作った文字列を渡します。`UiPreview.WithText` は同梱フォントを開き、プレビューの終了まで保持します。[アプリ側の準備](../styling.md)も参照してください。

## テーマ・スタイルのリファレンス

- **テーマ経由の設定**：文字設定のみ。
- **継承と適用範囲**：`Typography.Body` と `UiStyle.Text` の `FontFamily`・`FontSize`・`FontWeight`・`Italic`・`LineHeight`・`LetterSpacing` を継承します。
- **個別指定・制限**：文字色は `TextStyle` に含まれません。ホストの文字サービスが生成する描画の色を使い、`Colors.OnSurface` で自動着色しません。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `value` | 空文字 | 本文 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

表示用と編集用のプロバイダーは別です。幅が0のときは文字が表示されません。

## 関連部品

[TextBox](text-box.md) ／ [Icon](icon.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の Text 定義](../../../../src/UI/Lumyte.UI.Media/Compose.Text.cs)

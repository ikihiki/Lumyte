# UI：1. 最初の画面を作る

設定画面を作る · 1 / 8

設定画面の見出しを作ります。このページだけで試せます。

## 操作と結果

「実行」を押します。左上から16だけ離れたところに「設定」と表示されます。

<!-- lumyte:example id=settings-screen kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: "設定", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## コードの読み方

`UiPreview.WithText` はこのサイトのヘルパーです。320 × 180 の画面と日本語のラベル用フォントを用意します。アプリでは [文字を用意する手順](../styling.md)を使います。

## 学習を続ける

[全8回の目次](../tutorial.md) ／ [次へ：文字とボタンを表示する](actions.md)

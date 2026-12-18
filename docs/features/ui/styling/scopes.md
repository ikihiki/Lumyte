# UIテーマ：継承と上書きの規則

Themeで全体の既定値を選び、Styleで画面の一部分を上書きし、部品の直接引数で例外を指定します。順序を決めておくと、親の設定がどこまで効くかを追いやすくなります。

## 三段階で見た目を比べる

左からテーマの角丸、内側Styleの角丸、部品へ直接指定した角丸を使います。同じ背景でも輪郭を比較できます。

<!-- lumyte:example id=precedence kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var theme = StandardThemes.Light.With(ButtonStyle.ThemeKey,
    new ButtonStyle { CornerRadius = 2 });
var round = new UiStyle().With(ButtonStyle.ThemeKey,
    new ButtonStyle { CornerRadius = 16 });

return UiPreview.Show(() => Theme(theme)[
    Stack(orientation: UiOrientation.Horizontal, spacing: 12,
        with: [Padding.All(12)])[
        Button(width: 80, height: 60),
        Style(round)[Button(width: 80, height: 60)],
        Style(round)[Button(width: 80, height: 60,
            style: new ButtonStyle { CornerRadius = 0 })]
    ]
]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected three styled buttons.");
}
```

## ThemeとStyleはノードを増やさない

`Theme(theme)[content]` と `Style(style)[content]` は、渡した新しい宣言へContextを付けます。ラッパーWidgetやElementは作らず、サイズ・クリック範囲・focus候補を追加しません。複数の部品に適用するなら `Stack()[...]` 等、一つの部分木へまとめます。

宣言は構築用データです。既に表示した宣言のプロパティを直接変更するのではなく、新しい宣言で再構築します。

## 解決順序

### Buttonの部品スタイル

1. 最も近いThemeの登録値。未登録なら `ButtonStyle.Default`。
2. 外側から内側へ合成したStyleの登録値。
3. `Button(style: ...)` の直接指定。
4. なお未指定の色・角丸はButtonの描画規則へフォールバック。

標準Buttonはnullのプロパティを継承します。内側Styleが角丸だけを指定しても、外側の背景色は消えません。

### Textと編集部品

1. `ThemeTypography.Default.Body`。
2. 最も近いThemeの `Typography.Body`。
3. 外側から内側へ合成したStyleの `Text`。

標準のText宣言にはフォント用の直接引数はありません。局所変更も `Style` で行います。文字の個々のnullプロパティは、外側の値を残します。

### 内側Themeと外側Style

ThemeとStyleは別のContextです。内側へDarkのThemeを置いても、外側Styleに設定したButtonの背景は残ります。内側Styleで背景を上書きするか、外側Styleの適用範囲を分けてください。`UiStyle.Empty` は「親のStyleを消去する」指定ではありません。

トークンの上書きも同じです。内側Themeが変わっても外側Styleのトークン値は残り、部品Style内の参照は利用位置の合成済みトークン環境で解決します。[トークンの解決規則](theme.md#型付きテーマトークン)を参照してください。

## 独自キーの合成

`new ThemeKey<T>()` は内側の登録値による全体置換です。プロパティごとの継承は自動推論されません。必要なら `new ThemeKey<T>((parent, local) => ...)` で合成方法を定義します。Themeの `With` 自体による全体置換とは別の、Style間の合成規則です。

## 寿命と別Surface

ThemeとStyleは値だけを持ち、フォント、Texture、イベント購読を所有しません。再構築時に同じ型・key・slotが保たれればElementも保持されます。文字設定の変更はレイアウトへ、Buttonの外観変更は描画へ反映します。既存の編集宣言へのContext更新だけなら、文字設定の変更でfocusをキャンセルしません。

宣言的Popup／Dialogの新しい内容Surfaceには、所有元の文字サービスとContextを内部で引き継ぎます。内容の子が持つ局所設定も保持します。独自のSurfaceや借用popup hostを作る場合は、そのhostのContext供給を別途設計します。すべての任意Surfaceへグローバル変数のように伝播するわけではありません。

[テーマ定義](theme.md) ／ [切り替え](switching.md) ／ [独自キー](custom.md) ／ [入口](../styling.md)

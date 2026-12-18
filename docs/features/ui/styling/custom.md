# UIテーマ：独自部品の設定を登録する

標準部品を継承しなくても、独自部品の外観を `UiTheme` と `UiStyle` に登録できます。登録するのは不変の値で、入力処理やElementのインスタンスではありません。

## キーは部品ライブラリで一つだけ共有する

```csharp
using Lumyte.UI.Styling;

public sealed record CardAppearance(float? CornerRadius = null, float? Gap = null)
{
    public static ThemeKey<CardAppearance> ThemeKey { get; } = new(
        static (parent, local) => new(
            local.CornerRadius ?? parent.CornerRadius,
            local.Gap ?? parent.Gap));
}
```

`ThemeKey<T>` の同一性はキーのインスタンスです。同じTのキーを二つnewしても別設定になります。読み書きのたびにキーを作らず、上のようにstaticで共有してください。

## Themeへ既定値、Styleへ局所値を登録する

```csharp
var theme = StandardThemes.Light.With(CardAppearance.ThemeKey,
    new CardAppearance(CornerRadius: 8, Gap: 12));
var compact = new UiStyle().With(CardAppearance.ThemeKey,
    new CardAppearance(Gap: 4));
```

これだけでは標準Panel等の描画は変わりません。独自のElementがキーを読み、値を検証し、寸法や描画へ適用します。

## Element側で解決する

独自Elementの準備処理では `UiElementUpdateContext.ReadContext` を使い、採用前の新しい環境から値を解決します。基本の流れは次の通りです。

1. `UiThemeContext.Theme` を読み、未供給時の既定Themeを決める。
2. `theme.Get(CardAppearance.ThemeKey, fallback)` で部品の既定値を得る。
3. `UiStyleContext.Style` を外側から内側へ `UiStyle.Overlay` で合成して読む。
4. `style.Get(CardAppearance.ThemeKey, localFallback)` の指定値を、部品の規則で重ねる。
5. 直接引数があるなら最後に重ね、合成後の値を検証する。
6. 準備が成功してから採用し、寸法変更にはlayout、色だけならdrawingの更新を要求する。

Style間のキーの合成関数と、Theme値へStyle値を重ねる部品側の処理は別です。`ThemeKey` の合成関数が、Elementのすべての適用処理を自動生成するわけではありません。

## 検証と寿命

一般の `UiStyle.Validate()` はText設定を検証しますが、任意のTの意味を推論しません。独自部品のサイズ制約や色域は、その部品で検証します。
キーや設定値にfont engine、texture、Widget、Element、操作中のmutable stateを保存しないでください。ホストが所有する資源はContext等の既存のサービス経路で借用します。

独自の共通挙動には `Lumyte.UI.ControlPrimitives` のElement基盤を利用できます。見た目の設定と共有挙動を分離し、ヘッドレス部品をUI定義へ余分に置く構成にはしません。

[標準Buttonの解決](button.md) ／ [継承規則](scopes.md) ／ [設定の全体像](theme.md)

# UIテーマ：色と部品の既定値を定義する

アプリのデザインに共通の意味を付け、個別部品へ渡す値をまとめます。Themeはリソース管理や描画エンジンではなく、不変の設定スナップショットです。

## 一つのテーマが持つもの

`UiTheme` は `Colors`、`Typography`、`ThemeKey<T>` に対応する部品値を持ちます。`StandardThemes.Light` と `Dark` はあらかじめ作られたテーマで、どちらも同じ既定Typographyを使います。Darkにしただけで文字サイズは変わりません。

```csharp
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var ocean = (StandardThemes.Dark with
{
    Colors = StandardThemes.Dark.Colors with
    {
        Primary = new(0.1f, 0.36f, 0.65f, 1),
        Outline = new(0.6f, 0.75f, 0.9f, 1),
    },
    Typography = StandardThemes.Dark.Typography with
    {
        Body = StandardThemes.Dark.Typography.Body with { FontSize = 18 },
    },
}).With(ButtonStyle.ThemeKey, new ButtonStyle { CornerRadius = 8 });
```

`with` は元のテーマを変更しません。共有している `StandardThemes.Dark` を他の画面から使っても影響を与えません。

## 色トークンの意味と参照先

| トークン | 意味 | 現在の標準部品の自動参照 |
| --- | --- | --- |
| `Surface` | 基本の面 | 任意の背景を自動塗りしない。Rectangle等へ明示的に渡す |
| `OnSurface` | 面上の内容 | Textの文字色へ自動適用しない |
| `Primary` | 主操作 | Buttonの通常・hover・pressed背景のフォールバック |
| `OnPrimary` | 主操作上の内容 | Button内のTextを自動着色しない |
| `Outline` | 枠・focus表示 | Buttonの有効時の枠 |
| `DisabledSurface` | 無効な操作面 | Buttonの無効時の面 |
| `OnDisabledSurface` | 無効な操作面上の内容 | Buttonの無効時の枠 |

色は `SRgba<float>` の赤・緑・青・不透明度で、全成分が有限かつ0〜1である必要があります。Themeは色値を検証しますが、コントラスト比を自動調整したり、無効状態を意味付けしたりはしません。操作可否は `isEnabled` で指定します。

アプリのCanvasクリア色は `UiApplicationOptions.Background` です。`Colors.Surface` と独立しています。テーマの背景色を画面全体へ使いたい場合は、ホスト設定へ同じ値を渡すか、UIに背景Rectangleを置きます。

## 標準パレットの既定値

各値は `(R, G, B, A)` のunit sRGBです。LightとDarkでキーの種類は変わりません。

| トークン | Light | Dark |
| --- | --- | --- |
| Surface | (0.98, 0.98, 0.99, 1) | (0.09, 0.09, 0.11, 1) |
| OnSurface | (0.1, 0.1, 0.12, 1) | (0.95, 0.95, 0.97, 1) |
| Primary | (0.18, 0.35, 0.75, 1) | (0.4, 0.35, 0.95, 1) |
| OnPrimary | (1, 1, 1, 1) | (1, 1, 1, 1) |
| Outline | (0.5, 0.5, 0.55, 1) | (0.6, 0.6, 0.65, 1) |
| DisabledSurface | (0.85, 0.85, 0.87, 1) | (0.22, 0.22, 0.25, 1) |
| OnDisabledSurface | (0.45, 0.45, 0.48, 1) | (0.55, 0.55, 0.6, 1) |

## 型付きの部品登録

```csharp
ButtonStyle appearance = new() { CornerRadius = 6 };
UiTheme theme = StandardThemes.Light.With(ButtonStyle.ThemeKey, appearance);
ButtonStyle value = theme.Get(ButtonStyle.ThemeKey, ButtonStyle.Default);
```

`With(key, value)` は新しいテーマへそのキーの値を登録します。同じキーへもう一度 `With` すると、登録値全体を置き換えます。前の値とのプロパティ単位の合成ではありません。元の値を残して変更するなら `theme.Get(...) with { ... }` を登録します。

`Get(key, fallback)` は未登録時だけfallbackを返します。キーを登録しただけでは描画は変わりません。そのキーを読む部品実装が必要です。標準の部品専用キーは現在 `ButtonStyle.ThemeKey` です。

## どこに適用するか

- 全体：`UiApplication.CreateBuilder().Configure(new() { Theme = ocean })`。
- 部分木：`Theme(ocean)[content]`。
- 部品値の一部だけ：`Style(new UiStyle().With(ButtonStyle.ThemeKey, appearance))[content]`。

部分木のThemeは最も近い一つを選びます。親Themeと合成したい場合は、親を元に `with` や `With` で新しいThemeを作って渡します。外側Styleの解除を意味するものではありません。

## 配色を共有するがテーマキーのない部品

```csharp
var bar = Slider(trackColor: ocean.Colors.DisabledSurface,
    thumbColor: ocean.Colors.Primary);
```

上の例は色値を直接渡す書き方です。SliderがThemeを参照するようになるわけではないので、テーマを切り替えたら新しい値を渡して再構築します。

[継承と優先順位](scopes.md) ／ [文字の全設定](typography.md) ／ [部品別対応](reference.md) ／ [入口](../styling.md)

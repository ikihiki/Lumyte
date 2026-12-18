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
| `Surface` | 基本の面 | DataGrid・ComboBox・IME候補の標準背景。画面全体のクリア色は別 |
| `OnSurface` | 面上の内容 | TextStyle.Foregroundの基底値。記号・キャレット等の既定色 |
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

`Get(key, fallback)` は未登録時だけfallbackを返します。キーを登録しただけでは描画は変わりません。そのキーを読む部品実装が必要です。部品専用キーと設定可能な全項目は[対応リファレンス](reference.md)と各部品ページに記載しています。

## どこに適用するか

- 全体：`UiApplication.CreateBuilder().Configure(new() { Theme = ocean })`。
- 部分木：`Theme(ocean)[content]`。
- 部品値の一部だけ：`Style(new UiStyle().With(ButtonStyle.ThemeKey, appearance))[content]`。

部分木のThemeは最も近い一つを選びます。親Themeと合成したい場合は、親を元に `with` や `With` で新しいThemeを作って渡します。外側Styleの解除を意味するものではありません。

## 部品ごとのテーマ登録

```csharp
using Lumyte.UI.Controls;
using Lumyte.UI.TextEditing;
using Lumyte.UI.Collections;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var theme = StandardThemes.Dark
    .With(CheckBoxStyle.ThemeKey, new CheckBoxStyle { MarkSize = 22, CornerRadius = 5 })
    .With(SliderStyle.ThemeKey, new SliderStyle { ThumbColor = new(0.2f, 0.7f, 0.9f, 1) })
    .With(TextBoxStyle.ThemeKey, new TextBoxStyle { CaretColor = new(1, 0.8f, 0.2f, 1) })
    .With(CollectionItemStyle.ThemeKey, new CollectionItemStyle { SelectedBackground = new(0.2f, 0.4f, 0.7f, 0.3f) });
var content = Theme(theme)[Stack()[CheckBox(), Slider(), TextBox()]];
```

新しい部品Styleは全プロパティがnullableです。未指定値を保持し、次の順序で解決します。

1. 選択されたThemeColorsから作る部品既定値。
2. 最も近いThemeの該当ThemeKey登録。
3. 外側から内側のUiStyleの該当キー。
4. 部品のstyle引数。

状態色は解決済みStyleから無効・pressed・hover・通常の順で選びます。すべての部品がすべての状態プロパティを持つわけではありません。サイズ・余白が変われば再レイアウトし、色だけでも描画キャッシュを無効化します。編集部品の外観だけを変えても、文字サービス・文書・変換状態の所有権は変わりません。

## 既存APIからの移行

- CheckBox／RadioButton／Switch／ToggleButtonのforeground・trackColor・markSize・gapは対応するStyleへ移動しました。
- Slider／RangeSliderのtrackColor・thumbColor、ScrollBarのそれらとminimumThumbSizeもStyleへ移動しました。
- ProgressBarのforeground・background、BusyIndicatorのcolor、MenuItemのforegroundもStyleへ移動しました。
- ImeCandidateStyleは引数付きの全値指定recordから、nullableの部分上書きrecordへ変更しました。`new ImeCandidateStyle { Padding = 8 }` のように指定します。
- value・isChecked・onChangedなどの状態と操作の引数は残ります。テーマは動作を所有しません。

## 対象外との境界

Chart・Icon・Image・WebViewの独自リソースやレイアウト専用部品は、それぞれの明示的な設定を使います。Popup／Dialog／TabView等は内容の標準部品がTheme／Styleを継承しますが、枠組み専用のStyleを暗黙に作ることはありません。利用者テンプレートは標準の描画部分を置換・上覆いできます。詳細は各部品ページのスロット仕様を参照してください。

[継承と優先順位](scopes.md) ／ [文字の全設定](typography.md) ／ [部品別対応](reference.md) ／ [入口](../styling.md)

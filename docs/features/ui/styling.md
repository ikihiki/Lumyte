# UI：テーマとスタイル

アプリ全体の見た目は `UiTheme`、一部の画面での上書きは `UiStyle`、特定の部品だけの変更はその部品の引数で指定します。
標準部品は `Lumyte.UI.Compose` から使います。外観付きの別ライブラリや `Styled.Button` へ切り替える必要はありません。

- **Theme**：意味を持つ色、文字設定、型付きの部品スタイルをまとめる、不変の値です。
- **Style**：文字設定と部品スタイルを、部分木の内側で上書きする不変の値です。
- **UIホスト**：文字レイアウトエンジンやフォント資源の生成・供給・破棄を担当します。テーマやStyleには入れません。

## 学ぶ順序とリファレンス

1. [テーマを定義する](styling/theme.md)：色トークン、部品登録、全体と部分木への適用。
2. [継承と上書きを比べる](styling/scopes.md)：ThemeとStyleの違い、null、優先順位を実行見本で確認。
3. [文字を設定する](styling/typography.md)：全項目・単位・制約、Body／Heading／Label、hostの責務。
4. [Buttonの状態別外観](styling/button.md)：通常・hover・pressed・disabled、variantと背景スロット。
5. [実行中に切り替える](styling/switching.md)：Signalによるテーマ選択、状態保持、変わらない場合の調べ方。
6. [独自部品へ拡張する](styling/custom.md)：型付きキー、合成関数、Elementでの解決と検証。

[全部品の対応リファレンス](styling/reference.md)では、テーマに対応する設定と直接引数のみの設定を区別しています。各部品の説明にも「テーマ・スタイルのリファレンス」を設けています。

**対応範囲**：Buttonに加え、チェック・スライダー・進捗・編集・一覧の標準描画も型付きThemeKeyで設定します。文字色はTextStyle.Foregroundです。設定可能な全項目は[部品別対応](styling/reference.md)を参照してください。チャートや任意の独自描画まで自動変更するものではありません。

## まずテーマとStyleを使う

次の見本は、テーマで標準Buttonの角丸を決め、Styleでこの部分木の文字サイズとButtonの背景を変更します。
内側のStyleでは文字サイズだけを変え、外側の文字の太さは引き継ぎます。

<!-- lumyte:example id=theme-and-style kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var theme = StandardThemes.Dark.With(ButtonStyle.ThemeKey,
    new ButtonStyle { CornerRadius = 8 });
var section = new UiStyle
{
    Text = new() { FontSize = 18, FontWeight = 600 },
}.With(ButtonStyle.ThemeKey, new ButtonStyle
{
    Background = new(0.1f, 0.36f, 0.65f, 1),
});

return UiPreview.WithText(_ => Theme(theme)[
    Panel()[
        Rectangle(fill: theme.Colors.Surface, width: 320, height: 180),
        Style(section)[
            Stack(spacing: 12, with: [Padding.All(16)])[
                Text(value: "アカウント設定"),
                Style(new UiStyle { Text = new() { FontSize = 14 } })[
                    Text(value: "変更内容を確認して保存します")],
                Button(width: 120, height: 40, automationName: "保存")[
                    Text(value: "保存", with: [Align.Center()])]
            ]
        ]
    ]
]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected themed controls and styled text.");
}
```

`UiPreview.WithText` はこの見本のホストによる文字サービスの準備です。内側のUI定義へサービスを渡すためのAPIではありません。
通常のアプリでは、後述のホストDI登録を一度行います。背景のRectangleには `theme.Colors.Surface` を明示しています。

## アプリ全体のテーマを定義する

`UiApplicationOptions.Theme` がウィンドウのルートへ供給する既定テーマです。未指定時は `StandardThemes.Light` を使います。
部分木だけを変える場合は `Theme(theme)[content]` を使います。

```csharp
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;

var theme = (StandardThemes.Dark with
{
    Colors = StandardThemes.Dark.Colors with
    {
        Primary = new(0.1f, 0.36f, 0.65f, 1),
    },
    Typography = new()
    {
        Body = new() { FontSize = 16, FontWeight = 400, LineHeight = 1.4f },
        Heading = new() { FontSize = 26, FontWeight = 600 },
        Label = new() { FontSize = 14, FontWeight = 500 },
    },
}).With(ButtonStyle.ThemeKey, new ButtonStyle { CornerRadius = 8 });
```

`Colors` は `Surface`・`OnSurface`・`Primary`・`OnPrimary`・`Outline`・`DisabledSurface`・`OnDisabledSurface` という意味を持つ色です。
部品が必要なトークンを参照します。トークンを定義するだけで、任意の独自描画まで自動的に変更されるわけではありません。

`Typography.Body` はTextと編集部品の既定値です。`Heading` と `Label` は用途別の値であり、文字列や配置から自動選択しません。
見出しとして使う場所で `Style(new UiStyle { Text = theme.Typography.Heading })[Text(value: "設定")]` のように明示的に適用します。
部分木の `Theme` は一つのテーマを選択するもので、親テーマとのプロパティ単位の合成ではありません。親を元に変更する場合は `with` でテーマを作ります。

## Styleはどのように伝播するか

`Theme(theme)[content]` と `Style(style)[content]` はContextを供給します。ラッパーのWidgetやElementは追加せず、レイアウトや入力対象を増やしません。
子の宣言へ値をコピーするのではなく、対応する部品がContextから値を解決します。

標準Buttonの優先順位は、低い方から次の順です。

1. 標準の既定値と、選択されたテーマの `ButtonStyle`。
2. 外側の `Style` に登録された `ButtonStyle`。
3. 内側の `Style` に登録された `ButtonStyle`。
4. `Button(style: ...)` への個別指定。

```csharp
var local = new UiStyle().With(ButtonStyle.ThemeKey,
    new ButtonStyle { CornerRadius = 12 });

var content = Style(local)[
    Button(style: new ButtonStyle { CornerRadius = 2 })[
        Text(value: "このボタンだけ角丸2")]
];
```

このButtonでは角丸2が優先され、未指定の背景などはテーマ・外側Styleから引き継ぎます。
型付きスタイルの合成方法は `ThemeKey<T>` ごとに決まります。標準Buttonは未指定プロパティを継承しますが、独自キーの既定の合成は値全体の置き換えです。
独自部品でも同じ継承が必要なら、キーの生成時に合成関数を指定します。

文字設定は「標準Bodyの既定値 → 選択テーマのBody → 外側StyleのText → 内側StyleのText」の順で、未指定プロパティを継承します。
`TextStyle` には `FontFamily`・`FontSize`・`FontWeight`・`Italic`・`LineHeight`・`LetterSpacing` があります。`null` は親の値を使う意味です。
`LineHeight` は行高の倍率です。`FontSize` と字間は論理単位で指定します。
独立した `Font(...)` スコープはありません。文字の変更も一般の `Style` に含めます。

テーマとStyleは不変の値です。変更時は新しい値と宣言を作り、通常の再構築経路で適用します。
同じ型・key・slotを保つ部品のElementは維持され、文字設定の変更に応じて再レイアウトします。同値のStyleを作り直しただけでは不要なContext更新を起こしません。

## Buttonの標準描画と独自描画を切り替える

通常は `Button()[Text(...)]` だけで標準背景が描かれます。`ButtonStyle` では通常・hover・pressedの背景と角丸を調整できます。
無効状態はテーマの `DisabledSurface` を使い、`variant` でFilled・Outlined・Textの表示を選びます。

背景の構造自体を変えたい場合だけ、[Button](components/button.md)の `Button.Background()[...]` スロットを指定します。
明示的なBackgroundスロットは標準の背景・枠描画を置き換えます。空のスロットを指定した場合も、標準背景へは戻りません。
入力・押下・focusなどの共通動作は同じElement基盤が担当し、背景用のヘッドレス部品をUIツリーへ追加する必要はありません。

- 独自の背景や装飾には [Rectangle](components/rectangle.md) などを配置します。
- 枠・余白・配置は `with: [Border.Stroke(color, 1), Padding.All(12), Align.Center()]` のように指定します。
- `with` の順番は外側から内側です。Styleの継承順とは別の、幾何の指定です。
- `SRgba<float>` の各成分は0〜1です。無効状態を色だけで伝えず、`isEnabled` と文言にも反映します。

## 文字サービスはUIホストが供給する

`layoutProvider` はText・TextBoxなどの宣言から削除しました。2D描画サービスと同様に、文字サービスもホストのDIへ登録します。UIホストは所有スコープでサービスを解決し、ウィンドウのルートへ供給します。UIツリーにサービスインスタンスを渡す必要はありません。

次はDesktopホストで、同じParleyエンジンを表示と編集に使う起動設定の例です。サービスとエンジンの破棄はホストのDIスコープが担当します。

```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop;
using Lumyte.UI.Media;
using Lumyte.UI.Media.Parley;
using Lumyte.UI.Styling;
using Lumyte.UI.TextEditing;
using Lumyte.UI.TextEditing.Parley;
using Microsoft.Extensions.DependencyInjection;
using static Lumyte.UI.Compose;

var theme = StandardThemes.Light with
{
    Typography = new()
    {
        Body = new() { FontSize = 18, FontWeight = 400, LineHeight = 1.4f },
        Heading = new() { FontSize = 26, FontWeight = 600 },
        Label = new() { FontSize = 14, FontWeight = 500 },
    },
};
var builder = UiApplication.CreateBuilder(args).UseDesktop().Configure(new() { Theme = theme });
builder.Services.AddScoped(_ =>
{
    var engine = new ParleyTextEngine2D();
    using var file = File.OpenRead(args[0]);
    engine.AddFont(file);
    return engine;
});
builder.Services.AddScoped<ITextLayoutProvider, ParleyTextLayoutProvider>();
builder.Services.AddScoped<IUiTextLayoutProvider, ParleyUiTextLayoutProvider>();
builder.UseRoot(_ => Stack()[
    Style(new UiStyle { Text = theme.Typography.Heading })[Text(value: "設定")],
    Text(value: "通知"),
    TextBox(text: "名前")]);
await using var app = builder.Build();
await app.RunAsync();
```

ホストはフォントの登録・サービスの寿命・プラットフォームの入力接続を担当します。テーマは`Typography.Body`・`Heading`・`Label`を保持し、各スタイルにはファミリー名、サイズ、太さ、斜体、行高、字間を設定できます。エンジンやフォントバイナリなどの資源インスタンスはテーマに含めません。

## 独自ホストと関連資料

`UiTextContext` と `UiEditorTextContext` は、独自ホストが文字サービスを供給するための低水準の受け渡し口です。
通常のUI定義には置きません。別Surfaceを作るホストは、必要な文字サービスとスタイル値をそのSurfaceにも供給します。
通常の編集・IME表示では同じ文字設定を用い、カーソル・選択範囲・候補のレイアウトへ反映します。

- [文字描画と代替フォント](../graphics/text-browser.md)
- [編集用文字サービス](text-editing.md)
- [Buttonの部品見本](components/button.md)
- [UIの契約](contracts.md)

操作名は `automationName`、自動テストの識別子は `testId` で指定します。テーマやStyleでOSの読み上げ対応が追加されるわけではありません。
図形プレビューのクリックだけでなく、実際のfocus移動とキー入力は [専用ホスト](browser.md) でも確認してください。

# UI：文字・色・余白の整え方

[保存ボタン](components/button.md)の背景とラベルを分けて考えます。アイコンや文字を置く領域と、押せる領域は別に決められます。

## 色と枠

`SRgba<float>` は赤・緑・青・不透明度を0から1で受け取ります。`new SRgba<float>(0.1f, 0.36f, 0.65f, 1)` は不透明な青です。
[送信ボタン](concepts/state.md#example-send-once)のように、操作できないことは色だけでなく `isEnabled` と文言でも伝えます。

- 背景は `Button.Background()` に [Rectangle](components/rectangle.md) を置きます。
- 枠には `Border.Stroke(color, 1)`、内側の余白には `Padding.All(12)`、中央揃えには `Align.Center()` を使います。
- `with: [Border.Stroke(color, 1), Padding.All(12)]` は外側に枠を描き、その内側に余白を取ります。指定順を入れ替えると枠の位置も変わります。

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

## 局所的な文字スタイル

`Style(new UiStyle { Text = new() { FontSize = 22 } })[Text(value: "見出し")]` は値だけを上書きします。文字設定も部品設定も一般の`Style`で扱い、独立した`Font` APIはありません。未指定の値は親スコープとテーマから継承し、Textと編集部品の両方に適用します。スコープはWidgetやElementを追加しません。

同じStyleで部品固有の外観も指定できます。

```csharp
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var emphasis = new UiStyle
{
    Text = new() { FontSize = 18, FontWeight = 600 },
}.With(ButtonStyle.ThemeKey, new ButtonStyle { CornerRadius = 8 });

var content = Style(emphasis)[Button()[Text(value: "保存")]];
```

優先順位は「テーマ → 外側Style → 内側Style → 部品への個別指定」です。文字設定は未指定プロパティを継承します。型付きの部品スタイルはキーの合成規則に従い、標準Buttonも未指定プロパティを継承します。Styleは子の宣言へ値をコピーせず、Contextから解決します。同値のStyleを作り直しても不要なContext更新を起こしません。

サービスの交換とは独立にテーマや局所スタイルを交換でき、既存のElementを保持して再レイアウトします。編集時のカーソル・選択範囲も同じ文字スタイルから計算します。

`UiTextContext`・`UiEditorTextContext`は独自ホストやドキュメント用ホストを実装する際の低レベルな受け渡し口です。別Surfaceへはホストが文字サービスと必要なTypographyを引き継ぎます。通常のUI部品がサービスを生成・破棄することはありません。

[文字描画と代替フォント](../graphics/text-browser.md) ／ [編集用文字サービス](text-editing.md)

## 入力の違いを確認する

操作の名前は `automationName`、自動テストの識別子は `testId` に分けます。名前を付けるだけで OS の読み上げ対応が保証されるわけではありません。
ページ内の図形プレビューではクリック操作を中心に試します。実際のフォーカス移動とキー入力は [専用ホスト](browser.md) でも確認します。

# UI：配置と入力範囲

まず親の内側にどれだけの領域があるかを考えます。幅320から左右16ずつを引くと288です。
幅120のボタンを二つ、間隔8で置くと合計248で収まります。幅150を二つにすると308で足りません。

## 幅とクリック範囲を一緒に変える

左から 200 の位置は、最初はボタンの外です。文字を押して幅を広げてから同じ位置を押すと、今度は元の幅に戻ります。
背景の `Rectangle` に固定幅を指定せず、入力を受ける `Button` 自身の幅を変えます。

<!-- lumyte:example id=width kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var wide = Signal.Create(false);
return UiPreview.WithText(font =>
    Stack(spacing: 10, with: [Padding.All(16)])[
        Text(value: wide.Value ? "ボタン幅 240" : "ボタン幅 120", layoutProvider: font),
        Button(width: wide.Value ? 240 : 120, height: 44,
            onClick: () => wide.Value = !wide.Value)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.04f, 0.42f, 0.44f, 1))],
            Text(value: "幅を変える", layoutProvider: font, with: [Align.Center()])]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(58, 69));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: width.");
example.MovePointer(new(200, 69));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: width.");
```

## どこを伸ばすか

- 順に積むなら [Stack](../components/stack.md)。`spacing` は両端ではなく子の間だけに入ります。
- ラベルの幅を可変にし、右の値を残すなら [Flex](../components/flex.md)。
- 行をまたいで位置を揃えるなら [Grid](../components/grid.md)。
- タグの数が増える場合は [Wrap](../components/wrap.md) で次の行へ送ります。
- 高さを制限して内容を読むなら [ScrollView](../components/scroll-view.md)。

## 見た目と入力

子の矩形を小さくしただけでは、親ボタンが受け取る範囲まで小さくなるとは限りません。
[ウィンドウなしのテスト](../headless.md)で「内側」と「外側」を順に押してください。幅が変わっても範囲外ではクリック数が増えません。

余白と枠の順序は[スタイリング](../styling.md)、画面を閉じるときの処理は[ライフサイクル](lifecycle.md)へ進みます。

## チャレンジ：左右の余白を 24 にすると？

<!-- docs:hint -->

使える幅は画面幅から両端の余白を除いた長さです。

<!-- docs:answer -->

320 − 24 × 2 = 272。幅 240 のボタンは収まります。幅 140 のボタンを二つ横に置くと、間隔がなくても収まりません。

<!-- docs:end -->

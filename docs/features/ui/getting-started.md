# UI：クイックスタート — 最初のボタン

最初に、操作と表示を一つの値でつなぎます。作るのはボタン一つです。押すとオレンジになり、もう一度押すと青に戻ります。
WebGPU対応のブラウザーで「実行」を選び、色の付いた部分を押してください。

部品の見本：[Button](components/button.md) ／ [Rectangle](components/rectangle.md)

## ひとつの値で見た目を決める

状態とは、次の操作まで覚えておく値です。ここで必要なのは「点灯中かどうか」だけです。Signal はその値を保持し、変更を読み手に伝える仕組みです。`Signal.Create(false)` で消灯から始めます。
`Button` は入力を受け、角括弧の中の `Rectangle` はその状態を色で表します。

<!-- lumyte:example id=light kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using static Lumyte.UI.Compose;

var lit = Signal.Create(false);

return UiPreview.Show(() =>
    Button(width: 160, height: 80, automationName: "Light",
        onClick: () => lit.Value = !lit.Value)[
        Rectangle(width: 160, height: 80,
            fill: lit.Value ? SRgba<float>.Orange : SRgba<float>.Blue)
    ]);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(60, 40));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

## 押すと何が起きるか

1. 最初の描画で `lit.Value` を読みます。値が `false` なので青です。
2. ボタンがクリックを受けると、`onClick` が値を反転します。
3. 値を読んだ箇所が再評価され、同じ位置の矩形がオレンジになります。

色を直接塗り直す処理は不要です。逆に、状態の作成を再評価される関数の中へ移すと、更新のたびに消灯からやり直すことになります。

## 例を自分のアプリに移すには

`UiPreview.Show` はこのサイトの実行用ヘルパーです。320 × 180 の論理領域に `UiSurface` を用意し、入力・配置・描画・破棄を引き受けます。
各カードは独立したC#の例で、「リセット」すると初期状態に戻ります。別の例の変数やフォントファイルは必要ありません。

アプリでは `lit` を画面の状態として保持し、`Button(...)[...]` をルートの構築関数から返します。
[標準のブラウザーホスト](application-browser.md)ではアプリが入力と描画を担当します。

## チャレンジ：クリック数も表示するには？

<!-- docs:hint -->

オンとオフだけでは、何回押したかを区別できません。

<!-- docs:answer -->

回数を整数で持ち、奇数か偶数かで色を決めれば、オン・オフを別に保存する必要はありません。[数値を共有する例](concepts/sharing.md#example-linked-counters)を試してください。

<!-- docs:end -->

## 次の一歩

[設定画面の完成版を試して作り始める](tutorial.md) ／ [UI の仕組みを先に読む](overview.md) ／ [部品を探す](components.md)

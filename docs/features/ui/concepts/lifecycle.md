# UI：UseSignal と key で状態を保持する

状態を残す範囲は、どの部品を同じものとして扱うかで決まります。別の人に交代したときだけ得点をリセットしてみましょう。

## 同じ人の表示を更新する

青い得点ボタンを 2 回押し、「同じ人の表示を更新」を押します。表示番号は変わりますが、A の 2 点は残ります。
「別の人に交代」を押すと B は 0 点から始まります。A に戻っても、以前の部品はもうないので 0 点です。

<!-- lumyte:example id=identity kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using Lumyte.Documentation.Examples;

var person = Signal.Create("A");
var version = Signal.Create(1);
return UiPreview.WithText(font =>
    Stack(spacing: 8, with: [Padding.All(12)])[
        LessonUi.Score(person.Value, version.Value,
            label => Text(value: label, layoutProvider: font, with: [Align.Center()]),
            key: person.Value),
        Button(width: 220, height: 36, onClick: () => version.Value++)[
            Text(value: "同じ人の表示を更新", layoutProvider: font)],
        Button(width: 220, height: 36,
            onClick: () => person.Value = person.Value == "A" ? "B" : "A")[
            Text(value: "別の人に交代", layoutProvider: font)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(40, 30));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: identity.");
example.MovePointer(new(40, 30));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: identity.");
example.MovePointer(new(40, 76));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 3) throw new InvalidOperationException("Expected click 3: identity.");
example.MovePointer(new(40, 118));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 4) throw new InvalidOperationException("Expected click 4: identity.");
```

## どこに値を置くか

- `player` と `version` は親が決めて渡す引数です。表示番号だけを変えても同じ部品です。
- `UseSignal(0)` は関数コンポーネント自身の状態です。同じ位置・型・キーの部品が残れば、次の組み立てでも同じ値を使えます。
- `key: person.Value` を変えると別の部品です。交代後も得点を残したいときは、親で ID ごとに管理してください。

## Context を使って子に渡す

「利用者を切り替える」を押します。中間の `Stack` は利用者の名前を引数として受け取りません。
`Provide` が値を提供し、内側の挨拶が同じキーで `UseContext` を呼んで読みます。子が一つだけなら通常の引数でも十分です。

<!-- lumyte:example id=greeting kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using Lumyte.Documentation.Examples;

var user = new UiContextKey<string>();
var name = Signal.Create("青木");
return UiPreview.WithText(font =>
    Provide(user, name.Value,
        Stack(spacing: 12, with: [Padding.All(16)])[
            LessonUi.Greeting(user, text => Text(value: text, layoutProvider: font)),
            Button(width: 160, height: 40, onClick: () =>
                name.Value = name.Value == "青木" ? "田中" : "青木")[
                Text(value: "利用者を切り替える", layoutProvider: font)]
        ]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(64, 68));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: greeting.");
example.MovePointer(new(64, 68));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: greeting.");
```

## 関数コンポーネントの定義

`[Composable]` を付けた定義から呼び出し用の関数が生成されます。呼び出すのは `LessonUi.Score` で、`Definitions.Score` ではありません。
`caption` は文字を部品にする関数です。フォントを得点の処理から分離しています。

<!-- docs:source -->

<!-- lumyte:declarations -->
```csharp
using Lumyte.Composition;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.Documentation.Examples;

/// <summary>得点と挨拶のファクトリーを提供します。</summary>
public static partial class LessonUi
{
    /// <summary>生成される部品に対応する組み立て関数です。</summary>
    public static partial class Definitions
    {
        /// <summary>同じ部品の間だけ得点を保持します。</summary>
        /// <param name="player">利用者名。</param>
        /// <param name="version">表示の更新番号。</param>
        /// <param name="caption">ラベルを作る関数。</param>
        /// <returns>画面に配置する部品。</returns>
        [Composable(Factory = "LessonUi")]
        public static Widget Score(string player, int version, Func<string, Widget> caption)
        {
            var points = UseSignal(0);
            return Button(width: 260, height: 40, onClick: () => points.Value++)[
                Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.36f, 0.65f, 1))],
                caption($"{player}：{points.Value} 点 ／ 表示 {version}")];
        }

        /// <summary>親が提供した名前を読み取ります。</summary>
        /// <param name="user">利用者名のキー。</param>
        /// <param name="caption">ラベルを作る関数。</param>
        /// <returns>画面に配置する部品。</returns>
        [Composable(Factory = "LessonUi")]
        public static Widget Greeting(UiContextKey<string> user, Func<string, Widget> caption) =>
            caption($"ようこそ、{UseContext(user)}さん");
    }
}
```

<!-- docs:end -->

## チャレンジ：表示番号を key にすると？

<!-- docs:hint -->

青いボタンで加点し、番号だけ更新する場面を考えます。

<!-- docs:answer -->

番号の変更で別の部品になり、同じ人の得点も 0 に戻ります。外見ではなく、何を同じ対象とみなすかで決めます。

<!-- docs:end -->

## 作成・更新・終了

1. **作成**：画面を越えて共有する値は親に、入力中の値は対象の部品に置きます。フォントとコントローラーは利用する画面より先に作ります。
2. **更新**：同じ対象なら同じキーを使います。別の項目の入力まで引き継がないように、対象が変わったらキーも変えます。並べ替える一覧の行番号はキーに向きません。
3. **終了**：購読を終了し、部品を使わなくなってから借りていた資源を所有者が破棄します。画像の GPU リソースは描画の完了も待ちます。

## 実際に比べる

[二つの部品](../functions.md)で片方を変更し、コードを開閉します。状態は変わりません。「リセット」では両方が初期値に戻ります。
[ページ間の共有](../pages-browser.md)ではページの寿命とサービスの寿命が別々です。遷移開始時と古い画面の解放時が異なる例は[遷移の演出](../transitions.md)で確認できます。

購読の解除だけを試す場合は [Signals の寿命](../../signals/async.md)を使えます。

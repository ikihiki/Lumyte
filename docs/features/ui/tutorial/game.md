# UI：ゲームメニューを作る

[完成例を試す](game.md#example-game-settings)。「コインを取る」→「ポーズ」→「設定」と進み、集めた枚数を変えずに残り枚数を表示します。

**ゲームの進み具合、開いているメニュー、表示の好みを別々に持ちます。** 設定から戻っただけではプレイを再開しません。

各例はこのページだけで試せます。コインを拾う場面はボタンで代用します。

## 1. 集めた枚数を HUD に表示する

プレイ中に見える情報欄を HUD と呼びます。「コインを取る」を押すと、表示が「コイン 2 / 5」から「コイン 3 / 5」に変わり、バーも同じだけ進みます。5枚になったら「もう一回」で0枚に戻せます。

<!-- lumyte:example id=game-hud kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var coins = Signal.Create(2);

return UiPreview.WithText(font =>
{
    string label = coins.Value == 5 ? "もう一回" : "コインを取る";
    return Stack(width: 272, height: 136, spacing: 12, with: [Align.Center()])[
        Text(value: "コインラン", height: 24, layoutProvider: font),
        ProgressBar(value: coins.Value / 5d, width: 272, height: 12,
            foreground: new SRgba<float>(1, 0.72f, 0.18f, 1)),
        Text(value: $"コイン {coins.Value} / 5", height: 24, layoutProvider: font),
        Button(width: 272, height: 40, automationName: label,
            onClick: () => coins.Value = coins.Value == 5 ? 0 : coins.Value + 1)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.43f, 0.4f, 1))],
            Text(value: label, layoutProvider: font, with: [Align.Center()])]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible HUD.");
}
example.MovePointer(new(160, 138));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the coin button to handle the click and render.");
}
```

`Signal.Create(2)` で最初の枚数を決めます。数字もバーも同じ `coins.Value` を読みます。`5d` で割ると、3枚なら `ProgressBar` に渡す割合は `0.6` です。

## 2. ポーズ中はプレイの操作を止める

「コインを取る」→「ポーズ」を押します。3枚のまま、操作欄には「再開」だけが残ります。「再開」→「コインを取る」で4枚になることを確認してください。

<!-- lumyte:example id=game-pause kind=drawing2d -->
```csharp
using System;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var coins = Signal.Create(2);
var paused = Signal.Create(false);

void Play()
{
    if (!paused.Value)
    {
        coins.Value = coins.Value == 5 ? 0 : coins.Value + 1;
    }
}

void Menu() => paused.Value = !paused.Value;

return UiPreview.WithText(font =>
{
    Lumyte.UI.Compose.Definitions.Widget Choice(string label, Action command) =>
        Button(width: 132, height: 40, automationName: label, onClick: command)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.43f, 0.4f, 1))],
            Text(value: label, layoutProvider: font, with: [Align.Center()])];

    return Stack(width: 272, height: 136, spacing: 12, with: [Align.Center()])[
        Text(value: paused.Value ? "ポーズ中" : "プレイ中", height: 24, layoutProvider: font),
        ProgressBar(value: coins.Value / 5d, width: 272, height: 12,
            foreground: new SRgba<float>(1, 0.72f, 0.18f, 1)),
        Text(value: $"コイン {coins.Value} / 5", height: 24, layoutProvider: font),
        paused.Value
            ? Choice("再開", Menu)
            : Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
                Choice(coins.Value == 5 ? "もう一回" : "コインを取る", Play),
                Choice("ポーズ", Menu)]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible HUD.");
}
foreach (int x in new[] { 90, 230, 90, 90 })
{
    int before = example.Snapshot.Revision;
    example.MovePointer(new(x, 138));
    example.Click();
    if (example.Snapshot.Revision != before + 1 || example.Record().Count == 0)
    {
        throw new InvalidOperationException("Expected a handled click and a visible frame.");
    }
}
```

`Menu` は `paused` だけを切り替えます。`coins` は画面を組み立てる関数の外で作ったので、ボタンを入れ替えても初期値に戻りません。

ボタンを隠すだけでなく、`Play` でもポーズ中の操作を断っています。後で別の入力から同じ関数を呼んでも、ポーズ中にコインは増えません。実際のゲームでは、移動や制限時間の更新もプレイ中だけにします。

## 3. チャレンジ：設定からポーズに戻る

ポーズ中に「設定」を追加し、集めた枚数の代わりに残り枚数を表示できるようにしてください。「戻る」でポーズに戻り、「再開」の後も表示の選択を残します。バーは引き続き集めた割合を示します。

<!-- docs:hint -->

ポーズ中かどうかだけでは、設定を開いているか区別できません。今いる画面を一つの値で表し、残り枚数は保存せずに `5 - coins.Value` で求めます。

<!-- docs:answer -->

1. 「コインを取る」→「ポーズ」→「設定」で、表示は「コイン 3 / 5」のままです。
2. 「残り：オフ」を押します。「残り 2」に変わり、バーは5分の3のままです。
3. 「戻る」で「ポーズ中」に戻ります。「再開」→「コインを取る」で「残り 1」になり、バーは5分の4に伸びます。

<!-- lumyte:example id=game-settings kind=drawing2d -->
```csharp
using System;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

const string playing = "プレイ中", paused = "ポーズ中", settings = "設定";
var coins = Signal.Create(2);
var screen = Signal.Create(playing);
var remaining = Signal.Create(false);

void Play()
{
    if (screen.Value == playing)
    {
        coins.Value = coins.Value == 5 ? 0 : coins.Value + 1;
    }
}

void Menu() => screen.Value = screen.Value == paused ? playing : paused;

return UiPreview.WithText(font =>
{
    Lumyte.UI.Compose.Definitions.Widget Choice(string label, Action command) =>
        Button(width: 132, height: 40, automationName: label, onClick: command)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.43f, 0.4f, 1))],
            Text(value: label, layoutProvider: font, with: [Align.Center()])];

    string count = remaining.Value ? $"残り {5 - coins.Value}" : $"コイン {coins.Value} / 5";
    return Stack(width: 272, height: 136, spacing: 12, with: [Align.Center()])[
        Text(value: screen.Value, height: 24, layoutProvider: font),
        ProgressBar(value: coins.Value / 5d, width: 272, height: 12,
            foreground: new SRgba<float>(1, 0.72f, 0.18f, 1)),
        Text(value: count, height: 24, layoutProvider: font),
        screen.Value switch
        {
            playing => Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
                Choice(coins.Value == 5 ? "もう一回" : "コインを取る", Play),
                Choice("ポーズ", Menu)],
            paused => Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
                Choice("再開", Menu),
                Choice("設定", () => screen.Value = settings)],
            _ => Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
                Choice("戻る", Menu),
                Choice(remaining.Value ? "残り：オン" : "残り：オフ",
                    () => remaining.Value = !remaining.Value)]
        }
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible HUD.");
}
foreach (int x in new[] { 90, 230, 230, 230, 90, 90, 90 })
{
    int before = example.Snapshot.Revision;
    example.MovePointer(new(x, 138));
    example.Click();
    if (example.Snapshot.Revision != before + 1 || example.Record().Count == 0)
    {
        throw new InvalidOperationException("Expected each menu command to handle a click and render.");
    }
}
```

`Menu` がプレイに戻すのは、今が `paused` のときだけです。プレイ中の「ポーズ」と設定の「戻る」は、どちらも同じポーズ画面に向かいます。ここで切り替えるのは操作欄だけで、別のページを開いているわけではありません。

<!-- docs:end -->

## 4. タイトルに戻る前に確認する

次はタイトルとプレイ終了の操作だけを取り出します。「はじめる」→「コインを取る」→「タイトル」の順に押し、「続ける」なら 1 枚、「戻る」→「はじめる」なら 0 枚になることを確かめてください。

<!-- lumyte:example id=game-title kind=drawing2d -->
```csharp
using System;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

const string title = "コインラン", playing = "プレイ中", confirm = "確認";
var screen = Signal.Create(title);
var coins = Signal.Create(0);
void Start() { coins.Value = 0; screen.Value = playing; }
return UiPreview.WithText(font =>
{
    Widget Choice(string name, Action click) =>
        Button(width: 132, height: 40, automationName: name, onClick: click)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.43f, 0.4f, 1))],
            Text(value: name, layoutProvider: font, with: [Align.Center()])];
    Widget Row(Widget left, Widget right) =>
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[left, right];
    if (screen.Value == confirm)
        return DialogContent(width: 272, height: 88, with: [Align.Center()])[
            DialogContent.Header()[Text(value: "タイトルに戻りますか？", height: 24, layoutProvider: font)],
            DialogContent.Content()[Text(value: $"コイン {coins.Value} 枚が消えます", height: 24, layoutProvider: font)],
            DialogContent.Actions()[Row(Choice("戻る", () => screen.Value = title),
                Choice("続ける", () => screen.Value = playing))]
        ];

    return Stack(width: 272, height: 88, spacing: 16, with: [Align.Center()])[
        Text(value: screen.Value == title ? title : $"コイン {coins.Value}", height: 32, layoutProvider: font),
        screen.Value == title
            ? Choice("はじめる", Start)
            : Row(Choice("コインを取る", () => coins.Value++), Choice("タイトル", () => screen.Value = confirm))
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Expected a title screen.");
foreach (int x in new[] { 70, 70, 215, 215, 215, 70, 70 })
{
    int before = example.Snapshot.Revision;
    example.MovePointer(new(x, 112));
    example.Click();
    if (example.Record().Count == 0 || example.Snapshot.Revision != before + 1)
        throw new InvalidOperationException("Expected a working title or confirmation action.");
}
```

タイトルを開こうとした時点で枚数を消すと、「続ける」で元に戻せません。ここでは次のゲームを始める `Start` だけで 0 にします。
[DialogContent](../components/dialog.md) は確認の中身です。下の操作を残さないよう画面ごと入れ替えています。別ウィンドウのモーダル表示ではありません。

## 5. キーボードとゲームパッドにつなぐ

「Escape」でポーズし、「Start」で再開します。どちらも同じ `menu` アクションに割り当てました。
ここではボタンで押下を模擬して割り当てを調べます。実際の機器の入力を読み取る例ではなく、ゲームパッドも WebGPU も不要です。

<!-- lumyte:example id=game-commands kind=signals -->
```csharp
using System.Linq;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var menu = Compose.Action("menu", ActionValueKind.Button);
var key = InputControl.ForKey(Key.Escape);
var pad = InputControl.ForControllerButton(ControllerButton.Start);
var profile = Compose.Profile()[Compose.Context(id: "game")[
    Compose.Context.Actions()[menu],
    Compose.Context.Bindings()[
        Compose.Binding(id: "keyboard", actionId: menu, control: key),
        Compose.Binding(id: "controller", actionId: menu, control: pad)]]].Build();

bool paused = false;
void Press(InputControl control)
{
    if (profile.Bindings.Any(b => b.Control == control && b.ActionId == "menu"))
        paused = !paused;
}

preview.Text("状態", () => paused ? "ポーズ中" : "プレイ中");
preview.Button("Escape", () => Press(key));
preview.Button("Start", () => Press(pad));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("Escape");
if (!paused) throw new InvalidOperationException("Keyboard should pause.");
Press(InputControl.ForKey(Key.Space));
if (!paused) throw new InvalidOperationException("Unbound controls must not resume.");
preview.Invoke("Start");
if (paused) throw new InvalidOperationException("Controller should resume.");
```

実際のゲームでは、入力を受け取る側でゲーム内のボタンと同じ処理を呼びます。

- [Input の割り当て](../../input/README.md)で、`InputControl.ForKey(Key.Escape)` と `InputControl.ForControllerButton(ControllerButton.Start)` を同じメニュー操作に割り当てます。ゲームパッドには、コントローラー入力を取得できるホストが必要です。
- 押した瞬間に一度だけ `Menu()` を呼びます。押している間ずっと呼ぶと、ポーズと再開を繰り返します。
- フォーカスのあるボタンをキーボードで押す場合は、ホストから `UiSurface.Dispatch` に `UiKeyInput` で Enter または Space の押下と解放を渡します。同じ入力でコマンドも直接呼ぶと、操作が二重になります。

## 6. メニューの切り替えを演出する

ここまでは画面をすぐに交換しました。演出を付ける場合は、**操作できる画面**と**まだ見えている画面**を分けます。

[遷移の比較用アプリ](../../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html?sequential)で「0.5秒進める」を 2 回押し、「詳細へ」→「0.5秒進める」と進みます。順次遷移では、前の画面が退出してから次が登場します。
ゲームなら、ポーズを選んだ時点でコインの取得を止め、メニューが表示されるまで「再開」を受け付けないようにします。退出中の見た目だけで入力先を決めないのがポイントです。

## 学習を続ける

[状態とイベント](../concepts/state.md) ／ [キーでフォーカスを動かす](../concepts/input.md) ／ [表示と画面遷移の演出](../transitions.md)

[商品一覧を作る](products.md) ／ [レシピ集](../recipes.md)

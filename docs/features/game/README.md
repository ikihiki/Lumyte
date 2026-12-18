# 最初の 2D ゲーム：コインラン

金色のコインを 5 枚集めるゲームです。C# の変数・関数・条件分岐を使います。まず完成版を遊び、次に移動・得点・ポーズを一つずつ取り出します。

## まず遊ぶ

「実行」を押し、青いプレイヤーを動かします。マウスや指で行き先を指定するか、描画領域にフォーカスして矢印キーを押します。右上のボタン、または Space で一時停止・再開します。5 枚集めたらクリックか Enter でもう一度遊べます。

WebGPU がない場合も、[当たり判定](collection.md)と[ポーズ](worlds.md)はそのまま試せます。

<!-- lumyte:example id=coin-run kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;

Vector2[] start = [new(52, 64), new(166, 48), new(268, 73), new(228, 140), new(96, 132)];
var coins = start.ToList();
var score = Signal.Create(0);
var player = new Vector2(160, 96);
var target = player;
bool paused = false;
int revision = 0;
float glow = 0;
var navy = new SRgba<float>(0.04f, 0.09f, 0.19f, 1);
var mint = new SRgba<float>(0.25f, 0.94f, 0.71f, 1);
var blue = new SRgba<float>(0.22f, 0.65f, 1, 1);
var gold = new SRgba<float>(1, 0.76f, 0.18f, 1);

void Advance(Vector2 axis, float seconds)
{
    if (paused || coins.Count == 0) return;
    glow = Math.Max(0, glow - seconds);
    float step = 120 * seconds;
    if (axis != Vector2.Zero)
    {
        player = Vector2.Clamp(player + Vector2.Normalize(axis) * step, new(8, 36), new(312, 172));
        target = player;
    }
    else
    {
        var delta = target - player;
        player = delta.Length() <= step ? target : player + Vector2.Normalize(delta) * step;
    }

    int found = coins.FindIndex(c => Vector2.DistanceSquared(c, player) <= 14 * 14);
    if (found >= 0)
    {
        coins.RemoveAt(found);
        score.Value++;
        glow = 0.25f;
    }

    revision++;
}

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), navy);
    for (int y = 40; y < 180; y += 16)
        for (int x = 8; x < 320; x += 16)
            canvas.FillRect(new Rect2D(x, y, 1, 1), new SRgba<float>(0.22f, 0.34f, 0.48f, 1));

    for (int i = 0; i < start.Length; i++)
        canvas.FillRect(new Rect2D(12 + i * 24, 12, 20, 5), i < score.Value ? mint : new SRgba<float>(0.17f, 0.27f, 0.39f, 1));

    foreach (var c in coins)
    {
        canvas.FillCircle(c, 6, gold);
        canvas.FillRect(new Rect2D(c.X - 1, c.Y - 3, 2, 6), navy);
    }

    if (glow > 0 && coins.Count != 0) canvas.FillCircle(player, 8 + glow * 24, mint);
    canvas.FillCircle(player, 8, coins.Count == 0 ? mint : blue);
    canvas.FillCircle(player + new Vector2(-3, -1), 1.5f, navy);
    canvas.FillCircle(player + new Vector2(3, -1), 1.5f, navy);
    canvas.FillRect(new Rect2D(288, 3, 28, 22), paused ? gold : mint);
    canvas.FillRect(new Rect2D(297, 9, 3, 10), navy);
    canvas.FillRect(new Rect2D(304, 9, 3, 10), navy);
    if (paused || coins.Count == 0)
    {
        canvas.FillRect(new Rect2D(0, 28, 320, 152), new SRgba<float>(0, 0, 0, 0.45f));
        for (int i = 0; i < 5; i++)
            canvas.FillCircle(new Vector2(104 + 28 * i, 100), 9, i < score.Value ? gold : blue);
    }
}

void Toggle()
{
    if (coins.Count == 0)
    {
        coins.AddRange(start);
        score.Value = 0;
        player = target = new Vector2(160, 96);
        glow = 0;
    }
    else paused = !paused;
    revision++;
}

return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(player, blue, revision),
    pointerMove: p =>
    {
        if (!paused && p.Y >= 28) target = Vector2.Clamp(p, new(8, 36), new(312, 172));
    },
    click: Toggle,
    tap: p =>
    {
        if (coins.Count == 0 || (p.X >= 280 && p.Y < 28)) Toggle();
    },
    advance: Advance,
    playing: () => !paused && coins.Count > 0 && (target != player || glow > 0),
    caption: () => coins.Count == 0 ? "クリア！ 5 / 5 ・ クリックでもう一度"
        : $"コイン {score.Value} / 5 ・ " + (paused ? "一時停止中" : "矢印キー / ポインター"));
```

<!-- lumyte:verify -->
```csharp
example.Click();
example.Advance(Vector2.UnitX, 0.05f);
if (example.Snapshot.Position != new Vector2(160, 96) || example.IsPlaying) throw new InvalidOperationException("Pause failed.");
example.Click();
foreach (var goal in new Vector2[] { new(52, 64), new(166, 48), new(268, 73), new(228, 140), new(96, 132) })
{
    example.MovePointer(goal);
    for (int step = 0; step < 60 && example.IsPlaying; step++) example.Advance(Vector2.Zero, 0.05f);
    if (example.Record().Count == 0) throw new InvalidOperationException("No drawing.");
}

if (example.Caption?.StartsWith("クリア", StringComparison.Ordinal) != true) throw new InvalidOperationException("Clear failed.");
example.Click();
if (example.Caption?.Contains("0 / 5", StringComparison.Ordinal) != true || example.Snapshot.Position != new Vector2(160, 96)) throw new InvalidOperationException("Restart failed.");
```

## 作り方を追う

- **[1. 移動](movement.md)**：入力と経過時間を受けて `Advance` が位置を更新します。`Draw` は現在の状態を描くだけです。
- **[2. 当たり判定と得点](collection.md)**：重なったコインだけを取り除きます。上の 5 本のバーは得点から描くので、別々に管理しません。
- **[3. ポーズと再開](worlds.md)**：このゲームでは `paused` で更新を止めます。メニューが独立して動く場合はワールドを分けます。

## 自分のアプリに移すには

`DrawingExample2D` は教材の実行枠です。ゲームの状態と `Advance`、`Draw` は C# に置き、実行枠の代わりにホストから方向と経過秒数を渡します。手元で同じ例をブラウザーに配信するには、[開発環境](../../development-environment.md)を用意してリポジトリのルートから実行します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/game/README.md#coin-run
```

発展：[方向キーの仕組みを WASD で試す](../input/movement.md) ／ [ポーズの割り当てを変える](../input/menu.md) ／ [コインを得点欄まで飛ばす](../animation/player.md) ／ [軌道を曲線で描く](../graphics/drawing2d/curves.md) ／ [動きの速さを比べる](../animation/easing.md) ／ [効果音を試す](../audio/lessons/first.md) ／ [ボタンで操作する HUD を作る](../ui/tutorial/game.md)。これらは独立した例です。

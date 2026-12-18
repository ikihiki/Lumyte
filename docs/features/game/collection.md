# 2. 当たり判定と得点をつなぐ

[移動](movement.md)の次は、プレイヤーとコインの中心の距離を調べます。半径が 8 と 6 なら、中心の距離が 14 以下で触れます。まずは WebGPU なしで、境界を 1 ずつ試します。

## 離れていても、重なり続けても加点しない

「右へ 1」を 2 回押すと、距離が 16 → 15 → 14 となって 1 点入ります。さらに押しても、取ったコインは戻りません。

<!-- lumyte:example id=hit kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Signals;

Vector2 player = new(0, 0);
Vector2 coin = new(16, 0);
var score = Signal.Create(0);
bool available = true;

preview.Text("中心の距離", () => Vector2.Distance(player, coin));
preview.Text("コイン", () => available ? "残り 1 枚" : "取得済み");
preview.Text("得点", () => score.Value);
preview.Button("右へ 1", () =>
{
    player += Vector2.UnitX;
    if (available && Vector2.DistanceSquared(player, coin) <= 14 * 14)
    {
        available = false;
        score.Value++;
    }
});
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("右へ 1");
if (!available || score.Value != 0) throw new InvalidOperationException("Too early.");
preview.Invoke("右へ 1");
if (available || score.Value != 1) throw new InvalidOperationException("Boundary missed.");
preview.Invoke("右へ 1");
if (score.Value != 1) throw new InvalidOperationException("Scored twice.");
```

距離そのものを表示する場合は `Distance`、大小の比較だけなら `DistanceSquared` を使えます。後者では右辺も 14 の **2 乗** にします。[完成版](README.md)は残りのコインを一覧から取り除き、得点を [Signal](../signals/README.md) で持ちます。

## チャレンジ：最後の 1 枚で止める

終了した後も移動を受け付けてしまう場合、どこを直しますか。

<!-- docs:hint -->

表示だけ「クリア」に変えても、次のフレームで更新処理が走ります。

<!-- docs:answer -->

更新の最初で残りが 0 なら戻ります。再開時には得点だけでなくコインの一覧と位置も初期化します。クリア後の入力を区別したくなったら[状態機械](../state-machines/README.md)で許可する遷移を列挙します。

<!-- docs:end -->

次へ：[3. ポーズ中の入力と描画](worlds.md) ／ [取ったときの効果音](../audio/lessons/first.md)

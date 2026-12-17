# 1. 時間と入力でキャラクターを動かす

[コインラン](README.md)の移動だけを取り出します。画面をクリックしてから矢印キーを押してください。青い円を斜めにも動かせます。ポインターを動かしたときは、円がその場所まで進んで止まります。

## 1 フレームの仕事

1. **入力**：矢印の向き、または目標までの差を受け取ります。
2. **更新**：速度に経過秒数を掛けます。毎秒 120 なら、1/60 秒で 2、1/30 秒で 4 進みます。
3. **描画**：決まった位置を描きます。描き直すだけでは位置は変わりません。

<!-- lumyte:example id=move kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

Vector2 position = new(160, 90);
Vector2 target = position;
var blue = new SRgba<float>(0.1f, 0.56f, 0.94f, 1);
int revision = 0;
return new DrawingExample2D(
    record: canvas => canvas.FillCircle(position, 10, blue),
    snapshot: () => new DrawingExampleState(position, blue, revision),
    pointerMove: p => target = Vector2.Clamp(p, new(10), new(310, 170)),
    advance: (axis, seconds) =>
    {
        float step = 120 * seconds;
        if (axis != Vector2.Zero)
        {
            position = Vector2.Clamp(position + Vector2.Normalize(axis) * step, new(10), new(310, 170));
            target = position;
        }
        else
        {
            var delta = target - position;
            position = delta.Length() <= step ? target : position + Vector2.Normalize(delta) * step;
        }

        revision++;
    },
    playing: () => position != target,
    caption: () => $"中心 ({position.X:F0}, {position.Y:F0}) ・ 120 / 秒");
```

<!-- lumyte:verify -->
```csharp
example.Advance(Vector2.UnitX, 1f / 30);
if (example.Snapshot.Position != new Vector2(164, 90)) throw new InvalidOperationException("Incorrect speed.");
example.MovePointer(new Vector2(500, 500));
for (int i = 0; i < 40; i++) example.Advance(Vector2.Zero, 0.05f);
if (example.Snapshot.Position != new Vector2(310, 170) || example.IsPlaying) throw new InvalidOperationException("Outside canvas.");
```

左上が (0, 0)、右下が (320, 180) です。半径 10 を引いた位置で中心を止めるので、円が切れません。プレビューの `Advance` はタブの復帰などで一度に飛び過ぎないよう、1 回を最大 0.05 秒に制限します。実際のゲームでは[入力の割り当て](../input/README.md)と、時間を渡すホストを別々に用意します。

## チャレンジ：斜めの移動

右と下を同時に押したとき、`Normalize` を外すとどうなるでしょうか。

<!-- docs:hint -->

(1, 0) と (1, 1) の長さを比べます。

<!-- docs:answer -->

斜めだけ約 1.41 倍速くなります。方向の長さを 1 にしてから速度を掛けます。長さが 0 のときは正規化しません。

<!-- docs:end -->

次へ：[2. 当たり判定と得点](collection.md) ／ [図形を描くところから](../graphics/drawing2d/shapes.md)

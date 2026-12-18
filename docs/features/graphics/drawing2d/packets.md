# 描画を登録して準備を分ける（DrawPacket・SetPreparationGroup・DeferPreparationGroup）

天気予報の 2 枚のカードで、同じ太陽の絵を使います。太陽は何度も描くために ID を付けて登録し、右の雲だけを、準備ができるまで保留にできるようにします。

## Playground

`sunY` で両方の太陽の高さを変えます。`deferCloud` をオンにするか、プレビューをクリックすると、右の雲だけを保留にします。このプレビューでは保留中の雲は描かれず、太陽は残ります。

<!-- lumyte:example id=packets kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int sunY = -14;
bool deferCloud = false;

var icon = new Canvas2D();
icon.Begin();
icon.FillCircle(Vector2.Zero, 34, SRgba<float>.Orange);
icon.FillCircle(Vector2.Zero, 24, new SRgba<float>(1, 0.87f, 0.36f, 1));
var store = new DrawingPacketStore2D();
var sun = store.Create(icon.End());

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    for (int i = 0; i < 2; i++)
    {
        canvas.Save();
        canvas.Translate(new Vector2(84 + 152 * i, 90));
        canvas.FillRoundedRect(new Rect2D(-66, -66, 132, 132), 16, SRgba<float>.SkyBlue);
        canvas.Save();
        canvas.Translate(new Vector2(0, sunY));
        canvas.DrawPacket(store, sun);
        canvas.Restore();

        if (i == 1)
        {
            canvas.SetPreparationGroup("forecast:cloud");
            if (deferCloud)
            {
                canvas.DeferPreparationGroup();
            }
            else
            {
                canvas.FillCircle(new Vector2(10, 12), 23, SRgba<float>.White);
                canvas.FillCircle(new Vector2(-14, 18), 16, SRgba<float>.White);
                canvas.FillRoundedRect(new Rect2D(-38, 16, 84, 28), 14, SRgba<float>.White);
            }
        }

        canvas.Restore();
    }
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(84, 90 + sunY), SRgba<float>.Orange, revision),
    click: () => { deferCloud = !deferCloud; revision++; },
    dispose: store.Dispose,
    caption: () => deferCloud ? "雲は準備中" : "雲を描画");
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count != 8) throw new InvalidOperationException("Cloud commands");
example.Click();
if (example.Record().Count != 6 || example.Caption != "雲は準備中") throw new InvalidOperationException("Deferred cloud");
example.Click();
if (example.Record().Count != 8) throw new InvalidOperationException("Cloud restored");
```

## 絵を登録して置く（DrawPacket）

「プレビュー全体」では、最初に `store.Create(icon.End())` で太陽の描画記録を登録します。戻り値の `DrawingPacketId2D` が登録した絵を指します。`DrawPacket(store, sun)` は、そのストアと ID から絵を引き、現在の変換とクリップの下に置きます。例では 2 回の呼び出しで同じ登録を使います。

手元の記録を単に繰り返すなら [DrawContent](content.md) だけで十分です。登録と解除を管理し、同じ絵の解析結果も再利用したいときにパケットを使います。

## 準備の単位を決める（SetPreparationGroup）

`SetPreparationGroup(identity, logicalToView)` は、後に続く命令をどの単位で準備するか、レンダラーに伝えます。ここでは 2 個の円と角丸矩形に同じ名前を付けて、雲 1 個として扱います。

- `identity`：フレームをまたいでも同じ雲を識別できる値です。`null` で指定を解除できます。`Save` と `Restore` でも元の指定に戻せます。
- `logicalToView`：準備済みの古い絵を置き直すための変換です。省略時は単位行列で、指定時は現在の変換と合成されます。有限で逆行列のある行列を使います。絵そのものを動かすには `Translate` などを使います。

## まだ用意できない部分だけ待たせる（DeferPreparationGroup）

雲の命令を作れないフレームでは、`null` でないグループを選び、雲の代わりに `DeferPreparationGroup()` を記録します。対応するレンダラーは以前の準備結果を表示し続けられます。通常のレンダラーでは、この印は何も描きません。

この命令自体が雲を後で作るわけではありません。準備が整ったフレームで、同じグループに雲の命令を記録します。

## 登録を解除する

新しく使う予定がなくなった ID は `store.Release(sun)` で解除します。解除した ID や別のストアの ID は使えません。記録しただけで未準備の絵がある間は解除を待ちます。プレビューでは終了時に `store.Dispose` でまとめて解除しています。

[記録の開始と終了](content.md) ／ [座標変換](transform.md) ／ [描画の準備から表示まで](../gpu.md)

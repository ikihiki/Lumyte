# 2D で地図を描く（MapSession.Record）

地図をゲームの背景やミニマップに使うときは、`MapSession` が読み込んだ地図を [2D キャンバス](shapes.md)に記録します。ドラッグやズームまで UI に任せたいときは [MapView](../../ui/map-view.md) を使います。

**[同梱の地図を開く](../../../../samples/Lumyte.Documentation.Runner/wwwroot/maps/browser/index.html)**（WebGPU） ／ [デスクトップで起動する](../../maps/README.md#ローカルfixture)

曲がった道路の縁と、中央に穴のある建物を探してください。実在の地図や外部サービスのキーは不要です。

## 1 本の道路に 2 本の線を引く理由

[同梱のベクトルタイル](../../maps/fixture.md)は、水域・建物の輪郭と道路の中心線を持っています。形にどの色を付け、どの順に描くかを決めるのがスタイルです。

[見本のスタイル](../../maps/browser.md#補助コード-1)は、背景、水域、建物の順に塗った後、同じ道路を 2 回描きます。

1. `roads-casing` は幅 12 の濃い線を引きます。
2. `roads` はその上に幅 7 の淡い黄色の線を引きます。直線部分では左右に (12 − 7) ÷ 2 = 2.5 ずつ縁が残ります。

順序を逆にすると、幅 12 の線が黄色を隠します。線幅と折れ目の関係は [StrokePath](strokes.md)、建物の中庭を塗らずに残す仕組みは [FillPath](paths.md) で試せます。

## 2D キャンバスに記録する

次は[地図の実行例](../../maps/browser.md#補助コード-1)でタイルとスタイルを登録した後の `MapSession` を、UI を介さずに描く場合の例です。表示枠は 320 × 180、左上は (0, 0) です。

```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps;

static DrawList2D RecordMap(MapSession map)
{
    map.SetViewport(new Vector2(320, 180));
    map.Advance();

    var canvas = new Canvas2D();
    canvas.Begin();
    map.Record(canvas);
    return canvas.End();
}
```

- **サイズが決まったら**、`SetViewport` に論理サイズを渡します。画面の物理倍率は掛けません。固定サイズなら初回だけで構いません。
- **毎フレーム**、所有スレッドで `Advance` を呼び、取得が終わったタイルを取り込みます。最初の 1 回で全タイルが揃うとは限りません。
- **記録中**の [Record](../../../../src/Maps/Lumyte.Maps/MapSession.Drawing.cs) は取得を待ちません。現在の地図を描いて変換とクリップを元に戻すので、`End` の前にスコアや現在地の印を重ねられます。

背景しか出ないときは、表示サイズが 0 になっていないか、`Advance` を呼び続けているか、カメラの位置とズームに対応するタイルを登録したかを順に確認します。[タイル境界のクリップ](clip.md)と画面全体の切り抜きも区別します。

## 次に試す

- [UI に地図を置く](../../ui/map-view.md) — 表示領域と入力を部品に任せます。
- [東京駅周辺の実地図に切り替える](../../maps/openfreemap.md) — 同梱のデータから外部のタイルに切り替えます。
- [タイル単位で描画を再利用する](../../../../src/Maps/Lumyte.Maps/README.md) — 表示する画像の準備と返却を調べます。

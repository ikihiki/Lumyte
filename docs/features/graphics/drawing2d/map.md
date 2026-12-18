# 2D で地図を描く（MapSession.Record）

地図をゲームの背景やミニマップに使うときは、`MapSession` が読み込んだ地図を [2D キャンバス](shapes.md)に記録します。ドラッグやズームまで UI に任せたいときは [MapView](../../ui/map-view.md) を使います。

## Playground

水域の色 `water`、建物の色 `building`、道路の幅 `roadWidth` を変更してみましょう。絵を押すか `outline` を切り替えると、道路の縁だけが消えます。青い中庭は、建物の穴から下の水域が見えている部分です。

<!-- lumyte:example id=map kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps;
using Lumyte.Maps.Mvt;
using Lumyte.Mathematics.Colors;

int roadWidth = 7;
bool outline = true;
SRgba<float> water = new SRgba<float>(0.4f, 0.73f, 0.88f, 1);
SRgba<float> building = new SRgba<float>(0.85f, 0.47f, 0.34f, 1);

var sample = new PreviewMap();
var map = sample.Session;

void Draw(Canvas2D canvas)
{
    var layers = new List<MapStyleLayer>
    {
        new("water", water),
        new("buildings", building),
    };
    if (outline)
    {
        layers.Add(new("roads", new(0.2f, 0.2f, 0.2f, 1), new StrokeStyle2D { Width = roadWidth + 5 }));
    }
    layers.Add(new("roads", new(1, 0.9f, 0.6f, 1), new StrokeStyle2D { Width = roadWidth }));
    map.SetStyle(new MapStyle(MvtDecoder.SchemaId, "v1", new(0.94f, 0.93f, 0.88f, 1), layers));
    map.SetViewport(new Vector2(320, 180));
    map.Advance();
    map.Record(canvas);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(roadWidth, outline ? 1 : 0), water, revision),
    click: () => { outline = !outline; revision++; },
    dispose: sample.Dispose,
    prepare: sample.PrepareAsync);
```

<!-- lumyte:verify -->
```csharp
example.PrepareAsync().GetAwaiter().GetResult();
int withOutline = example.Record().Count;
example.Click();
if (withOutline < 5 || example.Record().Count >= withOutline) throw new InvalidOperationException("Road casing");
```

`PreviewMap` は同梱の MVT を読み込み、最初のタイルが揃ってから表示する教材用のヘルパーです。表示には C# が記録した塗りと線を使います。外部サービスのキーも WebGPU も不要です。

**[同梱の地図を開く](../../../../samples/Lumyte.Documentation.Runner/wwwroot/maps/browser/index.html)**（WebGPU） ／ [デスクトップで起動する](../../maps/README.md#ローカルfixture)

曲がった道路の縁と、中央に穴のある建物を探してください。実在の地図や外部サービスのキーは不要です。

## 1 本の道路に 2 本の線を引く理由

[同梱のベクトルタイル](../../maps/fixture.md)は、水域・建物の輪郭と道路の中心線を持っています。形にどの色を付け、どの順に描くかを決めるのがスタイルです。

[見本のスタイル](../../maps/browser.md#補助コード-1)は、背景、水域、建物の順に塗った後、同じ道路を 2 回描きます。

1. `roads-casing` は幅 12 の濃い線を引きます。
2. `roads` はその上に幅 7 の淡い黄色の線を引きます。直線部分では左右に (12 − 7) ÷ 2 = 2.5 ずつ縁が残ります。

順序を逆にすると、幅 12 の線が黄色を隠します。線幅と折れ目の関係は [StrokePath](strokes.md)、建物の中庭を塗らずに残す仕組みは [FillPath](paths.md) で試せます。

## 2D キャンバスに記録する

見本では設定の変更に合わせてスタイルを作り直します。連続描画するアプリでは、スタイルが変わったときだけ `SetStyle` を呼びます。描画中の `canvas` と、[初期化済みのセッション](../../maps/browser.md#補助コード-1) `map` を使います。

- **サイズが決まったら**、`SetViewport` に論理サイズを渡します。画面の物理倍率は掛けません。固定サイズなら初回だけで構いません。
- **毎フレーム**、所有スレッドで `Advance` を呼び、取得が終わったタイルを取り込みます。最初の 1 回で全タイルが揃うとは限りません。
- **記録中**の [Record](../../../../src/Maps/Lumyte.Maps/MapSession.Drawing.cs) は取得を待ちません。現在の地図を描いて変換とクリップを元に戻すので、`End` の前にスコアや現在地の印を重ねられます。

背景しか出ないときは、表示サイズが 0 になっていないか、`Advance` を呼び続けているか、カメラの位置とズームに対応するタイルを登録したかを順に確認します。[タイル境界のクリップ](clip.md)と画面全体の切り抜きも区別します。

## 次に試す

- [UI に地図を置く](../../ui/map-view.md) — 表示領域と入力を部品に任せます。
- [東京駅周辺の実地図に切り替える](../../maps/openfreemap.md) — 同梱のデータから外部のタイルに切り替えます。
- [タイル単位で描画を再利用する](../../../../src/Maps/Lumyte.Maps/README.md) — 表示する画像の準備と返却を調べます。

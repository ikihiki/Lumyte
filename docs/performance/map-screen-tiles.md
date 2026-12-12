# GPU走査線への画面タイル分割の適用

## 対象と実装

既存の`DrawingScreenTilePlan2D`をGPU走査線のcoverage resolveへ接続した。
タイルは物理画面座標に固定し、保持した図形のpresentation変換後のboundsで命令を振り分ける。
ピクセルの所有範囲を重ならない整数scissorで区切り、タイル内の描画順を維持する。
planはpresentation・clip・内容が変わると再構築し、変わらなければ再利用する。
planとboundsのCPU予約をSceneの予算へ含め、MaxPlanBytes超過は未分割へfallbackする。

```csharp
var component = DrawingPipelineComponents2D.CreateGpuScanline(
    new DrawingTilingOptions2D { TileSizePixels = 128 });
var renderer = new DrawingPipelineBuilder2D().Use(component).Build(session);
```

Map診断では`LUMYTE_SCANLINE_TILE_SIZE=32`／`128`／`256`で選択する。
未指定または0は従来の未分割。既定値を変更していない。

この実験で分割するのは塗りの合成処理である。交点生成、ソート、prefix sum、
coverage computeは従来どおりで、16MiBのcoverage bufferも共用する。
strokeや文字の部品は変更しない。computeの交点をタイルへ振り分ける方式は未実装。

## 正当性の確認

実GPUテスト9件に成功した。新しい比較は301×197の端数画面で、
未分割／32／128／256px／予算不足fallbackのピクセルをバイト単位で比較する。
穴・自己交差・半透明の重なり・fill間のstroke・fractional clipを含む。
Direct3D12ではpan・縮小・回転を含む20描画、Wgpuでは同倍率panの10描画を比較した。

Wgpuは未分割の基準描画で、混在したfill／strokeを縮小・回転するとdevice lossした。
タイルを有効にする前の失敗であることを実行直前ログで確認した。
この組合せはWgpuの比較対象から除外し、Direct3D12では検証した。

## 固定図形の測定

RTX4080SUPER、Direct3D12、1536×1020、Release。各60frame warmup＋180frame測定。
同じ実行ファイルでタイルサイズだけを変更し、他のGPU処理やビルドと並行実行していない。
GPUクロックは固定していない。

| 広い面・中央値 | 未分割 | 32px | 128px | 256px |
| --- | ---: | ---: | ---: | ---: |
| GPU全体 | 0.057ms | 0.062ms | 0.057ms | 0.057ms |
| 走査線compute | 0.035ms | 0.035ms | 0.035ms | 0.035ms |
| 塗り合成 | 0.018ms | 0.025ms | 0.019ms | 0.018ms |
| CPU＋GPU frame | 2.516ms | 7.291ms | 2.789ms | 3.016ms |
| 塗り合成のdraw数/frame | 1 | 1536 | 96 | 24 |

広い1つの図形では、処理pixel数を減らさずdraw／scissor／bindを追加するため、
32pxではCPUを含むframe時間が約2.9倍になった。
64タイル超の図形を共通rangeへまとめる既存機構はCPUのplan参照数を節約するが、
各タイルへのdraw発行は省略しない。

複合図形でも改善は安定せず、GPUクロック等を固定しないrunでは
変更していないcomputeの測定値も変化した。GPU全体の差を合成部分だけの効果と解釈しない。

## 実Mapの測定

Dense、Meiryo、MTSDF、1536×1020で診断APIのpan／zoomを実行し、
未分割と32／128／256pxを別processで順番に測定する。
文字の非同期準備や可視要素数の違いがあるため、可視要素の系列も保存する。

生のframe／GPU JSONL、最終画像、固定図形ハーネスは
`C:/src/Lumyte/artifacts/map-screen-tiles-20261212`に保存する。

反復pan60frameの結果は以下。GPU／frameは中央値、内部区間は平均ms/frame。

| タイル | GPU全体 | 走査線compute | 塗り合成 | CPU＋GPU frame |
| --- | ---: | ---: | ---: | ---: |
| 未分割 | 35.685 | 18.967 | 1.588 | 76.491 |
| 32px | 75.935 | 44.995 | 4.823 | 167.585 |
| 128px | 45.339 | 26.351 | 2.245 | 84.591 |
| 256px | 46.502 | 25.957 | 2.165 | 89.522 |

未分割と256pxは静止／初回pan／反復panのReady／Desired／Labels／visible系列が一致し、
最終PNGもバイト単位で一致した。32／128pxは初期ラベル数319、未分割／256pxは320であり、
完全に同一の負荷ではない。静止時の画面画像キャッシュは再利用され、各runとも
静止frame中央値は約3.3〜3.5msだった。

今回のrunではどのタイルサイズもMap全体の高速化を確認できなかった。
変更していないcompute時間も動いているため、差のすべてを追加drawのGPUコストと
見なすことはできない。別process、非同期文字準備、GPUクロック未固定という制約を伴う。
固定図形では、同じpixel数に対してdraw数が増えるCPU側の不利を確認できる。

この結果から、画面scissorによる合成分割は実験用の任意設定とし、既定は未分割とした。
走査線自体を軽くするには、タイルごとの交点候補とタイル左端のwindingを準備して
computeの処理量を減らす別の設計が必要である。その方式を実装した結果ではない。

[Map集計](data/map-screen-tiles-20261212/map.json)と
[固定図形集計](data/map-screen-tiles-20261212/synthetic.json)を保存した。

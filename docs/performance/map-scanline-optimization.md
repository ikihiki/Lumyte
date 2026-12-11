# GPU走査線の区間書込みと小規模累積和の最適化

## 変更

GPU走査線は交点数の2冪bucketごとにdispatchする。
従来は各区間を1laneが塗り、広い面ほど他のlaneが終了待ちになっていた。
交点数に応じて`max(1,128/padded)`laneを区間へ割り当て、
各laneが異なるpixelを処理する。区間の境界pixelは共有する可能性があるため
共有メモリーのatomic ORを維持する。

交点bucketが8以下ならsigned windingの累積和を1laneで求め、1回の同期で共有する。
2／4／8のbucketで、物理行あたり8／16／24回のgroup同期が不要になる。
区間のlane割当てには2冪の性質を使い、整数除算と剰余をbit演算へ置き換えた。
大きいbucketのBlelloch累積和とbitonic sort、4×4サンプル位置は維持する。
公開API、描画命令、GPUバッファの形式は変わらない。

ピクセル単位の二分探索も試したが、固定の複雑な図形で遅くなったため採用しない。

## 検証条件

RTX 4080 SUPER、Direct3D12、1536×1020、Release、通常権限。
WGSL・SPIR-V・DXILをすべてコンパイルした。

独立CPUの16サンプルwinding評価とDirect3D12／Wgpuの出力を比較するテストを追加した。
広い面、穴、同位置の逆向き輪郭、8交差点、斜めの自己交差、24／140交差点、
両fill rule、fractional translationとclipを検証する。

## 固定図形

固定図形に決まったtranslationを適用し、60frameのwarmup後180frameを計測する。
アプリと依存DLLを固定し、Drawing2D DLLだけを交換する。
Mapのネットワーク取得や文字アセット準備は含まない。

## 実Map

Dense、Meiryo、MTSDFで診断APIのpanを実行する。
取得データと非同期文字準備の進行がrunごとに異なるため、表示要素の系列も確認する。
生のframe／GPU JSONL、画像と固定図形ハーネスは
`C:/src/Lumyte/artifacts/map-scanline-opt-20261212`に保存した。

最終版は56描画ケースを含む実GPUテスト8件すべてに成功した。
追加ケースでは1サンプル分より小さい誤差許容値でCPU参照と比較する。
既存のviewport、packet、MTSDF、GPU timestampテストも同時に実行した。

| 固定図形の走査線compute中央値 | 変更前 | 最終版 |
| --- | ---: | ---: |
| 幅約1498pxの面 | 0.579ms | 0.035ms |
| 約50交差点の複合図形 | 0.091ms | 0.081ms |

広い面は約94%、複合図形は約10%短縮した。
旧版と初期候補の逆順再計測でも広い面の短縮を確認した。
GPUクロックを固定しておらず、複合図形の平均・p95にはばらつきがあるため、
この中央値の改善をすべての負荷へ一般化しない。

## Map区間時間

`before`と`refined-scopes`を比較する。静止・初回pan・反復panで
Ready／Desired／Labels／visibleの各frameの系列が一致した。
反復panは60frame、label数320〜354。

| 反復pan | 変更前 | 最終版 |
| --- | ---: | ---: |
| 走査線compute平均/frame | 18.277ms | 14.635ms |
| GPU全体中央値/frame | 28.155ms | 26.502ms |
| Frame中央値 | 71.877ms | 66.504ms |

この区間のcomputeは約20%短縮した。ただし別processの比較であり、
パン中にも文字アセットの非同期準備が進む。可視要素数の一致だけでは
GPU全体の実行条件が同一とは断定できない。

初期候補の通常計測では、反復panのGPU中央値が21.423→26.852msと
悪化した組もあった。したがって、区間別timestampで観測した短縮だけから
Map全体の速度向上を確定することはできない。
最終版の区間計測なしではGPU中央値25.503ms、frame中央値66.559msだった。
このrunは初期label数342で変更前の320と一致せず、直接の改善率を算出しない。
初期候補の逆順追試も含め、通常計測でMap全体の改善は確認できていない。
60fpsに必要な16.67msにはまだ届かない。

[Mapの集計値](data/map-scanline-optimization-20261212/map.json)と
[固定図形の集計値](data/map-scanline-optimization-20261212/synthetic.json)を保存した。
Map集計の`after`は依存物ビルドと重なった参考runで、採用結果には使用しない。
`pixel`は未採用方式、`after-clean`は調整前、`refined-scopes`／`refined-noscope`が最終版。
区間計測なしの`scanlineMs`は未測定を表すnullとした。
全GPUの値はgraphics-session command buffer全体であり、別bufferの文字画像転送は含まない。

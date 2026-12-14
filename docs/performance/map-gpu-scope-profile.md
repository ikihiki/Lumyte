# Direct3D12のGPU区間別計測

## 実装と確認

既存の全command buffer timestampに加え、`LUMYTE_DIRECT3D12_GPU_SCOPES=1`で区間別timestampを記録する。render／computeのpass label、buffer／texture copy、barrierの切替で区分し、submission完了後にまとめてreadbackする。区間ごとのCPU待機は追加しない。公開描画APIは変更せず、Graph encoderの明示labelがない場合はpass名を使う。

command bufferごとに最大16,384点を確保し、上限を超えた区分は`droppedSections`へ記録する。古いnativeの2点計測entry pointは維持した。未設定時はquery heap・readback・区間リストを追加しない。rendererとnativeをanalyzer付きでビルドした。shader本体は変更していない。

## 測定条件

RTX 4080 SUPER、Direct3D12、GPU走査線、MTSDF、Meiryo、Dense、1536×1020 offscreenで実Mapを実行した。pan／zoomは診断APIで操作し、dotnet-traceは併用していない。区間計測なし、粗い区間計測、strokeのmask／合成を分けた区間計測の3runを保存した。以下の内訳は最後のrunによる。

詳細化したrunは833 frame、静止120 frame、pan・再pan各60 frame。静止時は320 label。全graphics-session command bufferとframe数の一致、時間の非負性、区間和と全体時間の一致、`droppedSections=0`を確認した。再panの最大timestamp数は773点、区間和の誤差は0msだった。

## 再panのGPU内訳

割合は区間時間の合計をGPU全体の合計で割った値。時間はframeあたりの平均で、中央値の合計ではない。

| 区間 | 平均GPU時間/frame | 割合 | 平均pass数/frame |
| --- | ---: | ---: | ---: |
| GPU走査線compute | 25.378ms | 64.8% | 71.8 |
| 距離場packet描画・主に文字 | 5.541ms | 14.1% | 1.2 |
| Stroke mask生成 | 5.067ms | 12.9% | 45.2 |
| Fill mask合成 | 1.577ms | 4.0% | 71.8 |
| Stroke mask合成 | 1.408ms | 3.6% | 45.2 |
| その他の図形描画 | 0.192ms | 0.5% | 1.2 |
| 残りのcopy・barrier等 | 約0.023ms | 約0.1% | — |
| graphics-session全体 | 39.186ms | 100% | — |

再panのGPU中央値は40.411ms、frame中央値は74.321ms。距離場packetの1.2passはdraw call数ではなくrender pass数で、Direct3D12の内部では複数のdrawが実行される。

Textの画像転送等は別command bufferで実行される。frame区間内の非graphics-session command bufferは再pan60 frameで27件、GPU時間の合計をframe数で割ると0.018ms/frameだった。上表の転送・barrierが小さいことは、shader内部のtexture／buffer参照の待ちが小さいという意味ではない。後者は描画・computeの区間に含まれる。

初回panでも走査線computeは平均30.767msで約65.7%だった。今回の区間計測では、GPU実行の主な調査対象は走査線computeである。

## 区間計測なしとの比較

| 区間 | GPU中央値：区間なし→あり | Frame中央値：区間なし→あり |
| --- | ---: | ---: |
| 静止 | 0.016→0.173ms | 2.185→3.355ms |
| 初回pan | 11.916→42.960ms | 58.754→81.295ms |
| 再pan | 40.396→40.411ms | 76.404→74.321ms |

静止・初回pan・再panのtile ready数・要求数・label数・可視node数の系列は一致した。しかし別processで、warmupやMTSDF準備の進行・cache・GPU状態は固定していない。再pan終了時も区間なしは生成完了342範囲・pending5、区間ありは完了347範囲・pending0だった。

timestampの追加はGPUの重なりやスケジューリングへ影響しうる。初回panの差が大きいため、上の割合を計測なしのrunへそのまま適用したり、再panの近い中央値だけから計測負荷ゼロと断定したりしない。最適化の効果は区間計測なしでも再確認する必要がある。

## 走査線compute内部で調べる候補

`src/Graphics/Lumyte.Graphics.Drawing2D/Shaders/fill-scanline-compute.slang`は128 threadのgroupで一つの物理行を処理する。交点、winding、coverage用に各2048要素の共有配列を持ち、4つの縦sampleについて交点計算、bitonic sort、prefix sum、区間のcoverage書込みを行う。sortとprefix sumの各段でgroup同期がある。

したがって、交点数・paddingによるsort量、共有メモリ使用、同期、coverage書込みが次の候補になる。ただし今回のtimestampはdispatch区間の計測であり、これら個別の時間やhardware stall理由は測っていない。sourceを読んだだけでsortが最大と断定しない。

## 外部profilerと検証

PIX／Nsight Graphicsは標準配置先、PATH、インストール登録で利用できるものが見つからず、今回の実行には使っていない。shaderの命令・関数別sample、occupancy、texture待ちなどのhardware解析は未実施である。

2D CPUテスト560件、Map CPUテスト104件、実Direct3D12 Scene GPUテスト7件が成功した。新しいtimestampテストでは区間なし／ありに加え、8,200個の空compute scopeで点数上限を超えても記録を終了でき、区間和が全体時間に一致し、出力が一度だけとなることを確認した。

[集計JSON](data/map-gpu-scope-profile-20261212/summary.json)に3runの値と区間名を保存した。生のJSONL、frame結果、最終画像は`C:/src/Lumyte/artifacts/map-gpu-scopes-20261212`にあり、詳細化したrunは`scopes-refined`である。

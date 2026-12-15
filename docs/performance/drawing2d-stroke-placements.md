# パン時の配置保持と形状単位の部分転送

2026-12-06、Windows x64、RTX 4080 SUPER、native WebGPUで検証した。[領域分割](drawing2d-stroke-regions.md)の後に残っていた、パンごとの配置と候補リストの構築を削減した。対象は比較用の内部rendererで、既定rendererは切り替えていない。

## CPU準備の計測

準備時間を、形状の確認・生成、配置構築、描画／dispatch記述の構築、upload、バインド情報の準備に分けた。水域・文字など共通rendererの準備も別に記録する。GPU待機はCPU準備に含めず、frame時間に含める。

最初のGPUパッチの診断では、温まった実行のCPU準備約11.4msのうち、配置構築が約5.9ms、候補記述の構築が約3.8ms、uploadが約1.1msだった。引数テーブルの再利用だけではこの費用は減らなかった。初回側の実行には大きな差があり、JITやGCなどの寄与は分離していない。以降の最終比較では動的経路を事前に繰り返し実行する。

## 64pixel周辺を保持する中間案

物理64pixelの周辺領域を含めて、可視候補の領域とアトラス配置を作る。領域内でも、候補の外接矩形を保守的に囲む整数pixel範囲へ割り当てを絞る。同じstroke内の隣接領域は重ならず、元の描画順を保つ。

この配置、プリミティブ候補番号、描画group、compute task記述を保持する。初期位置から各形状の整数移動量が縦横とも64pixel以内なら、再配置と候補リストの組み立てを省略する。周辺の候補を最初から登録するので、画面外の道路が入ってくる場合にも対応する。

変換2本、premultiplied linear色、矩形clipを形状ごとの4個のVector4にまとめた。領域側にはその参照と局所boundsを保持し、shaderが移動後のboundsを求める。パンではこの形状データだけをGPU bufferの該当範囲へ転送する。領域ごとの変換の重複、候補番号の再送を避け、色が不変なら色変換の結果も再利用する。

clipの変更と空clip、色の変更は部分更新で反映する。パス、線幅などのstroke style、変換の線形成分、strokeの個数が変わると形状を更新する。命令のstroke／非strokeの並び、命令数、保持範囲を超える移動が変わった場合も配置を再構築する。水域や文字などの非stroke命令は新しい入力から更新し、既存rendererで準備する。

作業用coverageは毎フレーム生成する。最終画像や地図タイル画像をcacheする変更ではない。使用中のbufferを上書きせず、GPU完了後にupload領域を更新し、読み取りからcopy、copyからshader読み取りへのbarrierを記録する。

## 比較の条件

物理1,536×1,152pixel、scale 1.5、同じOpenFreeMap dataset、フォント、診断入力を使う。各方式を正順・逆順に実行する。計測前に13個の入力snapshotを最低2周、かつ最低5秒実行し、静止だけでなく動的経路も温める。事前実行のGPU timestampは`-prewarm.jsonl`へ分離する。従来の静止だけの固定回数warmupとは条件が異なるため、以前の報告のframe値と単純に差し引かない。

その後は従来と同じ15回warmup、静止8、パン12、後静止8フレームを記録する。描画列は診断APIで事前に取得して各rendererへ再生し、UI側の入力処理と描画列の記録、タイル到着処理はframe値に含めない。画像検査は計測区間から分離し、分割なしのCPU三角形を基準にする。最終コードで`LUMYTE_STROKE_PLACEMENTS=0`を指定した配置再構築経路と、変数を解除した配置保持経路を比較する。両方とも領域分割と作業リソース再利用を含む。CPU Sparse Stripsは配置保持の対象外である。

## 中間案の短い往復パンの結果

9タイル、stroke 14,700個で、両実行の入力とカメラ記録は一致した。以下は正順・逆順の各回の平均値の範囲で、単位はms。

| 方式 | CPU準備・保持なし | CPU準備・保持あり | frame・保持なし | frame・保持あり |
| --- | ---: | ---: | ---: | ---: |
| CpuTriangles | 10.28～10.97 | 1.27～1.34 | 25.78～26.62 | 12.81～13.40 |
| GpuPatches | 9.89～10.49 | 1.16～1.39 | 24.93～26.45 | 12.73～13.16 |
| SparseStrips | 321.37～321.65 | 312.67～327.36 | 351.13～352.54 | 341.59～347.77 |
| ComputeTiles | 11.47～11.61 | 1.14～1.34 | 30.61～30.66 | 16.86～17.24 |

方式固有のパンuploadは、CPU三角形が約5.33MiB、GPUパッチが約4.41MiB、computeが約8.30MiBから、3方式とも940,800byte（約0.897MiB）になった。候補記述の構築時間は保持を使った24フレームすべてで0だった。

| 方式 | 状態 | p50 | p95 | p99 | 最大 | 16.67ms超過 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| CpuTriangles | static | 11.48 | 22.45 | 22.45 | 22.45 | 1/16 |
| CpuTriangles | pan | 12.85 | 15.52 | 16.01 | 16.01 | 0/24 |
| CpuTriangles | settle | 11.47 | 13.40 | 13.40 | 13.40 | 0/16 |
| GpuPatches | static | 11.64 | 13.46 | 13.46 | 13.46 | 0/16 |
| GpuPatches | pan | 12.91 | 14.05 | 15.02 | 15.02 | 0/24 |
| GpuPatches | settle | 12.45 | 18.99 | 18.99 | 18.99 | 2/16 |
| SparseStrips | static | 10.55 | 22.50 | 22.50 | 22.50 | 5/16 |
| SparseStrips | pan | 331.15 | 444.41 | 449.87 | 449.87 | 24/24 |
| SparseStrips | settle | 28.17 | 31.89 | 31.89 | 31.89 | 16/16 |
| ComputeTiles | static | 15.92 | 17.77 | 17.77 | 17.77 | 2/16 |
| ComputeTiles | pan | 16.94 | 18.52 | 18.92 | 18.92 | 16/24 |
| ComputeTiles | settle | 15.47 | 16.64 | 16.64 | 16.64 | 0/16 |

GPUパッチの共通描画のCPU準備は3.28～3.48ms、GPU時間は4.47～4.49msだった。これらは残っており、方式固有のCPU準備とGPU時間を単純に合計してframe時間とはしない。CPU Sparse Stripsの被覆生成アルゴリズムは変更していないため、その実行間の差を配置保持の効果とは扱わない。

| GPUパッチのパンCPU工程 | 保持なしの平均範囲 | 保持ありの平均範囲 |
| --- | ---: | ---: |
| GeometryMilliseconds | 0.508～0.555 | 0.551～0.674 |
| LayoutMilliseconds | 5.289～5.311 | 0.561～0.667 |
| DescriptorsMilliseconds | 3.244～3.644 | 0.000～0.000 |
| UploadMilliseconds | 0.830～1.006 | 0.048～0.051 |
| BindingsMilliseconds | 0.001～0.001 | 0.000～0.000 |

可変GPU／staging容量は、CPU三角形で約138.8MiB、GPUパッチで約119.0MiB、computeで約96.2MiBだった。配置保持による余分な領域やbuffer容量の余裕も含み、CPU配列、共通renderer、出力画像、読戻し領域、driver内部領域は含まない。

分割なしのCPU三角形に対する画素検査は、全方式・全snapshotで許容範囲内だった。全画素一致は採用条件にしていない。

| 方式 | 最大差分画素数 | 最大linear色成分差 |
| --- | ---: | ---: |
| CpuTriangles | 177 | 0.04065234 |
| GpuPatches | 153 | 0.04065234 |
| SparseStrips | 1476 | 0.04065234 |
| ComputeTiles | 1507 | 0.04065234 |

## 中間案の保持範囲を超える往復パン

GPUパッチで`LUMYTE_STROKE_PAN_STEP=10`を指定し、最大で論理60pixel、物理90pixelの往復も測った。対象は同じ9タイルと14,700個のstrokeだった。カメラの移動と復帰、入力の消費、全snapshotの画素検査が成功した。

| 回 | パンframe平均 | 最大 | 配置再利用 | 16.67ms超過 |
| --- | ---: | ---: | ---: | ---: |
| 0 | 18.19 | 39.76 | 10/12 | 3/12 |
| 1 | 16.39 | 27.69 | 10/12 | 3/12 |

配置を再利用したframeは20件で、CPU準備は平均1.24ms、frameは平均14.51msだった。配置を再構築したframeは4件で、CPU準備は平均15.66ms、frameは平均31.17msだった。

**短い往復ではGPUパッチとCPU三角形のパン24フレームがすべて16.67ms以内だったが、長い往復は未達だった。** この結果では全体を再構築する境界の費用が残ったため、安定60fpsを達成したとは扱わず、下記の全領域保持も比較した。raw出力は`C:\src\Lumyte\artifacts\maps-placements-long`に保存した。

## ラスタ描画での全領域保持

中間案では長いパンで約27～40msのframeが発生したため、CPU三角形とGPUパッチでは、入力形状に属する全領域の配置と候補を保持する方式へ進めた。現在の比較用rendererではこれを標準にする。移動量が64pixelを超えても、入力形状と命令の構造が同じなら位置・色・clipだけを転送する。新しい画面端の候補をCPUで追加する処理も発生しない。

画面外の領域はvertex shaderでclipとの交差を調べ、退化した三角形にしてrasterizeを省略する。ページ内に可視候補が一つもなければ、そのページのmask／resolve passをCPU側でも省略する。領域の予約、候補番号、描画順は保持する。作業textureはページ間で共用し、coverageを毎フレーム生成するため、画像cacheではない。

全領域を持つ分、配置データと候補の容量は増える。タイルの追加や入力形状の変化で形状集合が変わる場合には、現在も再構築が必要である。computeは全領域のdispatchを増やす方式へ切り替えず、64pixel周辺を保持する経路を残す。`LUMYTE_STROKE_ALL_REGIONS=0`でラスタ描画も中間案へ戻せる。

### 全領域保持の最終結果

同じ最終コードで配置保持の有無を比較し、9タイル、14,700個のstroke、入力とカメラが一致した。単位はmsで、各回の平均値の範囲を示す。ラスタ描画は全領域保持、computeは周辺領域保持である。

| 方式 | パンCPU準備・保持なし | パンCPU準備・保持あり | パンframe・保持なし | パンframe・保持あり |
| --- | ---: | ---: | ---: | ---: |
| CpuTriangles | 12.70～13.43 | 1.32～1.61 | 27.60～30.05 | 15.13～15.28 |
| GpuPatches | 11.17～11.97 | 1.25～1.54 | 26.70～26.80 | 14.22～15.26 |
| SparseStrips | 300.13～320.81 | 312.25～317.32 | 318.08～349.60 | 333.01～344.92 |
| ComputeTiles | 13.41～18.04 | 1.30～1.34 | 32.29～36.61 | 17.14～17.16 |

GPUパッチの方式固有uploadは約4.41MiBから約0.897MiB、共通描画のCPU準備は3.33～3.74ms、GPU時間は4.79～4.83msだった。計画された配置は26ページで、今回のパンでは各frameで26～26ページを描いた。配置用bufferの容量を含む可変GPU／staging容量は約135.9MiBで、中間案より増えている。CPU配列、共通renderer、出力、読戻し、driver内部の容量は含まない。

| GPUパッチの条件 | frame平均 | p50 | p95 | p99 | 最大 | 16.67ms超過 | 配置再利用 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 短い往復の前静止 | 12.41～12.82 | 12.42 | 14.43 | 14.43 | 14.43 | 0/16 | 0/16 |
| 短い往復のパン | 14.22～15.26 | 14.47 | 17.42 | 17.61 | 17.61 | 3/24 | 24/24 |
| 短い往復の後静止 | 12.81～13.59 | 12.93 | 15.00 | 15.00 | 15.00 | 0/16 | 0/16 |
| 長い往復のパン | 14.40～15.00 | 14.39 | 18.67 | 19.58 | 19.58 | 2/24 | 24/24 |

長い往復でもパン24frameすべてで配置を再利用し、移動距離に伴う全体再構築を除いた。**短い往復は平均14.2～15.3ms、長い往復は平均14.4～15.0msへ改善したが、期限超過がそれぞれ3/24件、2/24件残ったため、安定60fpsは未達とする。** 最大は短い往復が17.61ms、長い往復が19.58msだった。

新しいタイルや入力形状の変化では形状集合を再構築し、共通描画の準備と記録・GPU完了待ちも残る。これらの更新と、事前取得した描画列の記録費用を含む実UI全体のframe pacingは別に検証する必要がある。GPUパッチに関する全snapshotの画素比較は許容範囲内だった。

## 正確性と適用範囲

Drawing2Dの510件と、Maps.Sessionの実GPU試験を含む84件が通過した。既存のWgpu／Vulkan、DPI 1／2、半透明の重なり、描画順、clip、小数移動、線幅変更の検査に加え、画面外からの道路の進入、色とclipの変更、空clip、64pixelを超える中間案の再構築と全領域保持での再利用、共通命令の追加を検査した。配置を再利用した試験frameでは、1形状あたり64byteだけを転送し、候補記述の再構築が0であることも確認する。

**computeと中間案では64pixelを超える移動で配置を再構築する。ラスタ描画の全領域保持では、この距離による再構築を除いた。** タイル追加や入力形状の変化で形状集合が変わる場合も更新が必要である。固定された形状集合での往復が改善しても、長いドラッグ中のすべての瞬間の60fpsを示すものではない。

共通描画は依然としてフレームごとに準備し、GPU処理・記録・転送・完了待ちも残る。GPU timestampはpass内だけの時間であり、frame全体と区別する。今回の測定はoffscreenで、UIのpresentationを含まない。

## 再実行

```powershell
$env:LUMYTE_STROKE_PLACEMENTS = '0'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --drawing-comparison C:/src/Lumyte/artifacts/maps-placements-complete-control
Remove-Item Env:LUMYTE_STROKE_PLACEMENTS
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --drawing-comparison C:/src/Lumyte/artifacts/maps-placements-complete
```

`LUMYTE_STROKE_METHOD=GpuPatches`などで1方式だけを往復実行できる。`LUMYTE_STROKE_PAN_STEP=10`では1stepを論理10pixelにし、最大60pixel、物理90pixelの往復で保持範囲を超える更新を検査する。標準は1stepが論理2pixelである。入力をOSのマウス操作で注入せず、診断APIのinput leaseを使う。

`results.json`にCPU工程別時間、共通描画の準備、配置再利用の有無、upload、GPU timestamp、各frameと分布を記録する。`inputs.json`にはカメラと入力を保存する。初回の単一方式の診断は`maps-placements-baseline`、中間案の比較は`maps-placements-control`と`maps-placements-final`、全領域保持の最終比較は`maps-placements-complete-control`と`maps-placements-complete`、長いパンは`maps-placements-complete-long`を参照する。

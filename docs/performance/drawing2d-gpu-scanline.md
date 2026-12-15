# GPU走査線方式の実装と5方式の再比較

入力更新時の形状・候補集合の保持については[追加最適化の検証記録](drawing2d-gpu-scanline-retention.md)を参照。

2026-12-06、RTX 4080 SUPER、Windows、Release、wgpuで計測した。[前回の面4方式](drawing2d-fill-methods.md)へ`GpuScanline`を追加し、既存4方式も同じ実行で測り直した。通常rendererは置換していない。

実地図の静止時はGpuScanlineが37.48–43.83 ms、従来のEdgeComputeが171.52–182.80 msで、frame全体では約4倍速かった。一方、CpuScanlineの25.27–28.22 msには届かず、60fpsも未達だった。

## バッチ化による追加最適化（2026-12-06）

GPU走査線を基準に、面ごとのcompute／resolveパスをまとめた。通常のUI rendererは引き続き置換していない。

- 2048×2048のuint被覆アトラス（16 MiB）をrenderer内で再利用する。被覆は毎frame生成する。
- 連続する面をshelf配置し、満杯または線などの共通描画が挟まる位置でバッチを区切る。
- 行タスクを候補数の累乗bucketごとに統合し、バッチを1 compute passで実行する。各タスクが形状と塗り規則を保持する。
- 同じrender passで元の描画順に合成する。連続する形状番号はinstance drawにまとめ、画面外形状による番号の欠落は飛ばす。
- バッチ境界でcompute writeとfragment readを同期する。アトラスの重なる配置を同時実行しない。
- CPUの候補作成は「全行×全辺」の探索から、辺が通る行へ直接参照を登録する方式へ変更した。画面左側の辺も残す。
- 入力更新時も既存容量に収まればupload／device bufferと引数のbind計画を再利用する。前frameのsubmission完了後に更新し、容量不足時のみ再作成する。

### 同一入力での比較

実タイルから取得した同じ描画列を、バッチなし→あり→あり→なしの順に実行した。各runは静止3frameを計測し、別途warmupとCPU走査線を基準とする画素比較を実行した。物理1536×1152、Noto Sans JP、RTX 4080 SUPER、Release。GPU timestampは無効で、画素読戻しとPNG出力は性能区間に含めない。

| 表示 | ラベル数 | バッチなし ms | バッチあり ms |
| --- | ---: | ---: | ---: |
| 基本 | 0 | 39.48–48.25 | 8.99–9.37 |
| 建物・緑地 | 0 | 186.01–200.55 | 18.14–19.93 |
| 通常ラベル | 179 | 393.46–395.31 | 19.42–20.79 |
| 高密度ラベル | 309 | 562.60–589.64 | 19.72–19.79 |

高密度の平均は約576.12→19.75 ms（約29倍）。CPU記録は約356.26→7.41 ms、submit／waitは約219.81→12.32 msだった。後者はGPU実行時間だけを示す値ではない。候補登録と入力更新時のbuffer再利用を変更する前に取得した、バッチ化単独の静止比較である。

16件の画素比較はすべて合格した。高密度ではfill 5,791、stroke 14,848、fill segment 541,085。名前カタログの採用順が実行間で異なるため、改善率は今回の同一入力内で求めた。16.67 msを超えており、高密度表示の60fpsは未達である。静止描画列を再利用する計測なのでUI記録・ラベル配置やタイル到着は含まない。

複数アトラスページへの切り替え、半透明面の描画順、画面外形状によるメタデータの欠番、同じ描画列での2frame目を、バッチなしとの全画素一致で検査するGPUテストを追加した。既存の穴・自己交差・クリップ・パン／ズーム・候補数上限と合わせて6件合格。

### パン・ズームと実GPU時間

候補の行への直接登録を追加後、別セッションの高密度表示（初期ラベル326）で診断APIから入力を注入した。静止・パン・ズーム各6frame、順方向と逆方向の2run。GPU timestamp有効で、通常の経過時間比較とは分ける。前段のCPU基準画像生成だけtimestampを無効にし、2048passのquery容量を消費しない。

| 区間 | frame ms | CPU準備 ms | GPU pass合計 ms |
| --- | ---: | ---: | ---: |
| 静止 | 21.85–37.90 | 0.00 | 10.20–25.58 |
| パン | 244.89–252.05 | 211.16–220.60 | 15.27–18.31 |
| ズーム | 170.31–180.69 | 141.04–145.71 | 13.98–27.44 |

初期の合計pass数は97。GPUの計測値はrun間で大きく変動したため両方を記載した。2run目の静止はcompute 7.58 ms、render 2.62 ms。ここには共通の線描画も含む。画像比較8件はすべて合格した。

パンのfillデータuploadは約30.74 MiB/frame、ズームは約12.15 MiB/frame。静止ではfill uploadは0。共通の線renderer内の転送はこのupload値に含めない。GPU timestampはpass内の処理時間で、コピーやCPU待機を分離測定する値ではない。移動時はCPUでの曲線展開、候補参照、描画データの作成・転送準備が残る。次の対象は形状と候補構造の保持、および変換・clipだけの差分更新である。この表は入力更新時のbuffer再利用を追加する直前の測定である。

buffer再利用を含む最終実装を、timestamp無効・初期ラベル334の別セッションでも再検証した。静止38.74–41.48 ms、パン256.88–271.31 ms（CPU準備228.19–239.66 ms）、ズーム173.06–183.12 ms（準備143.58–151.12 ms）だった。画像比較8件はすべて合格した。採用ラベルや実行状態が異なるためbuffer再利用単独の改善率は算出しない。静止約20 msを安定して出せるとはまだ判断できず、60fps未達という結論は変わらない。保持するupload＋deviceデータの最大容量は約63.9 MiBで、別途16 MiBの被覆アトラスと共通線rendererのリソースを使う。

生データは作業用artifactの`scanline-batch-ab`、`scanline-batch-dynamic`、`scanline-batch-final`に保存した。最終ビルドは警告・エラー0、関連GPUテスト6件合格。

### 論文との関係

Li, Hou, Zhou, *Efficient GPU Path Rendering Using Scanline Rasterization*, ACM TOG 35(6), 2016, DOI 10.1145/2980179.2982434の公開要約は、UltraHDで従来の最先端方式に対し一貫して約2.5倍、極端なケースで30倍超、動的入力で約10倍と報告している。[論文要約](https://www.researchgate.net/publication/309957473_Efficient_GPU_path_rendering_using_scanline_rasterization)、[ACM掲載情報](https://doi.org/10.1145/2980179.2982434)

今回、著者の公開PDF URLは取得できず、本文のGPU型番・絶対時間の表は未確認である。これらの倍率をRTX 4080 SUPER上の今回の地図性能に換算しない。論文は境界fragment中心の負荷配分と帯域削減を行う方式であり、今回の行ごとのsort／scan実装は完全な再現ではない。

## 実装した処理

一般的な`FillPath`、変換、塗り規則を入力とする。線は最適化済みGpuPatchesを使い、面と線の描画順を保つ。

1. CPUで曲線を1/512物理pixelの許容誤差で線分化する。
2. CPUで、各物理行とy範囲が重なる候補辺の参照を登録する。交差位置や被覆はCPUで計算しない。
3. GPUの1作業グループを1物理行へ割り当て、4本のサブ走査線を処理する。
4. GPUで交差位置と向きを計算し、bitonic sortで整列する。
5. GPUで符号付き交差数のBlelloch prefix sumを求め、EvenOdd／NonZeroで内側の区間を決める。
6. 区間を横方向にまとめて処理し、境界も含めて各pixelの16サンプル分の被覆bitを生成する。
7. 共通のresolveで色を合成する。

現在のEdgeComputeが各pixel・各サンプルで候補辺を調べ直すのに対し、GpuScanlineはサブ走査線の交差を共有する。整列した隣接交差間の内部を一括処理するため、内部pixelでの辺の再走査を避けられる。

128 thread／groupで、交差位置、winding、被覆を合計24 KiBの共有メモリに置く。被覆へのORはグループ内だけで行い、global bufferは各pixelにつき1グループだけが書く。共有メモリのatomicにはSlangの`Atomic<uint>`を使う。[SlangのWGSL向けatomic仕様](https://docs.shader-slang.org/en/latest/external/slang/docs/user-guide/a2-03-wgsl-target-specific.html)

候補数を2の累乗に切り上げてbucketに分け、整列・scanのループ長をroot uniformとして渡す。空行やclip外のサブ行でも、グループ内barrierへの到達を揃える。

clipより左側の交差も登録する。そこを省略すると行の開始時点のwindingが分からなくなるため、横区間を生成した後でclipへ切り詰める。

これはGPU走査線の実験実装で、2016年の論文実装そのものを移植したものではない。CPUの候補登録、GPUの交差計算・整列・scan・被覆生成を組み合わせている。

## 条件と検証

前回と同じ16点サンプリング、単色の半透明描画、矩形clipを使う。初期入力の参照を共有して5方式を順方向・逆方向に実行し、静止・パン・ズームを各6frame、計720frame計測した。

合成入力は768×576と1536×1152の面6個＋線、および1024×768の面24個。穴の向き、同じ内周に対する両塗り規則、星の自己交差、二次・三次曲線、線と面の交互描画を含む。

実地図は1536×1152、OpenFreeMap東京の初期9タイル。UI文字込みで`FillPath` 332個、`StrokePath` 14,700個だった。診断APIからパンとホイール入力を注入し、タイル採用後の描画記録を取得した。物理マウスは操作していない。

frame時間はCPU準備・記録・submit・GPU待機などを含み、入力配送、HTTP取得、UI記録、present、画素readback、PNG出力は含まない。ズームは14から13.25で、source zoomや可視タイルの変化も含む。短い計測であり、実ウィンドウの安定FPSや長時間のp99を示すものではない。

各runの静止・パン2段・ズーム1段、合計160比較すべてで、CPU走査線の参照画像との各チャンネルの線形色差が1/16 + 0.009以内だった。bit完全一致を要求した比較ではない。

独立したサンプルごとのwinding判定、反転、矩形clip、半透明の描画順、大きな座標の小さな曲線、スクラッチ再使用のGPU試験にも新方式を加えた。追加試験では、1行に4・260・2048本の候補辺がある場合、clip左の交差、512回重なる輪郭の両塗り規則を確認し、CPU走査線と完全一致した。

Drawing2D 513試験とMaps Session 88試験、計601試験が成功した。Maps側はGPU試験を有効にした。通常のanalyzerを含むRelease buildも成功している。

## 実地図の結果

各回の平均の範囲、単位はms。既存4方式も今回の値。

| 方式 | 静止 | パン | ズーム | 最大frame |
| --- | ---: | ---: | ---: | ---: |
| StencilCover | 27.17–39.46 | 55.78–63.04 | 130.39–148.61 | 180.94 |
| EdgeCompute | 171.52–182.80 | 192.49–199.77 | 272.92–278.62 | 297.93 |
| CpuScanline | 25.27–28.22 | 42.89–44.58 | 120.26–122.41 | 147.18 |
| CurveCompute | 49.56–51.35 | 71.48–71.79 | 147.33–150.74 | 178.44 |
| GpuScanline | 37.48–43.83 | 56.01–60.66 | 140.56–145.32 | 167.56 |

静止時GPU pass合計はEdgeCompute 154.24–162.52 msに対し、GpuScanline 16.34–17.50 msで、約9倍減った。frame全体では、共通の線描画、各面のresolve、CPU記録・submitなども残るため、改善幅は約4倍になった。

GpuScanlineのパン時CPU準備は平均18.99 ms、ズーム時は94.38 msだった。この値は面だけでなく、共通の道路処理の再構築も含む。パン終端やsource zoom変更に伴う大きなframeも残っている。

初期のGPU＋upload用の形状／記述bufferは、EdgeCompute 6.20 MiB、GpuScanline 3.67 MiBだった。global被覆bufferは両方式とも9 MiBで、完成画像はキャッシュしない。GpuScanlineにはこれに加えて、実行中の作業グループごとに24 KiBの共有メモリが必要になる。出力・readback、共通の線描画、CPUコンテナ、driver内部の配置はこの値に含まない。

## 合成入力の結果

1536×1152、面6個＋線。各回の平均の範囲、単位はms。

| 方式 | 静止 | パン | ズーム |
| --- | ---: | ---: | ---: |
| StencilCover | 4.02–4.29 | 3.83–4.17 | 4.28–4.69 |
| EdgeCompute | 5.41–5.53 | 10.27–10.53 | 10.27–10.35 |
| CpuScanline | 13.99–15.69 | 14.40–15.36 | 14.12–15.68 |
| CurveCompute | 6.70–7.93 | 8.01–8.21 | 7.60–7.75 |
| GpuScanline | 7.07–9.25 | 8.62–11.11 | 9.92–13.02 |

1024×768、半透明の面24個。

| 方式 | 静止 | パン | ズーム |
| --- | ---: | ---: | ---: |
| StencilCover | 5.08–5.61 | 5.42–5.48 | 5.24–5.86 |
| EdgeCompute | 12.06–12.14 | 18.04–19.19 | 17.84–17.90 |
| CpuScanline | 25.07–26.51 | 25.92–26.26 | 24.57–24.73 |
| CurveCompute | 8.16–10.80 | 7.56–9.59 | 7.06–8.22 |
| GpuScanline | 8.80–9.84 | 14.06–15.07 | 14.20–14.69 |

GPU走査線の整列・累積和にも費用があり、少数の大きな面ではStencilCoverに届かなかった。今回の合成入力でも常にEdgeComputeより速いわけではない。実地図のような、多数の辺をpixelごとに判定していた入力で改善が大きかった。

## 制限と次の改善点

初期実装は1物理行・1パスにつき候補辺2048本まで、出力各軸2048pixelまで。候補が2050本になる試験では明示的に例外にし、不完全な被覆を出さない。一般入力へ展開する場合は、複数group間の整列・scanか、別方式への明示的な切り替えが必要になる。

共有配列は小さな行でも最大容量を確保する。候補数・行幅ごとのshaderや、短い行をまとめる構成を検討できる。またbitonic sortの代わりに、交差の局所性を利用した整列や異なる並列sortも比較候補になる。

面ごとのCompute pass・resolveは維持している。領域単位で複数の面・文字をまとめ、その中で描画順を保つ処理はまだない。CPU側の候補登録と、共通の道路形状を新規タイル・ズームで再構築する費用も改善対象になる。

## 再実行と生成物

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow --fill-comparison /path/to/synthetic-results
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --fill-map-comparison /path/to/map-results
```

5方式を自動で比較する。`LUMYTE_FILL_VALIDATE_ONLY=1`で画素比較だけを実行できる。公開サーバーへの自動CI試験は追加していない。

今回の結果はworkspace外側の`artifacts/fill-scanline-synthetic`と`artifacts/fill-scanline-map`に保存した。`results.json`、GPU timestampのJSONL、方式別PNGを含む。実装は`FillMethodRenderer2D`の`GpuScanline`分岐と`fill-scanline-compute.slang`、GPU試験は`FillMethodGpuTests`。

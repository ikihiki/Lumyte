# 道路の被覆生成をcomputeへ移して測定する

2026-12-06、Windows x64、RTX 4080 SUPER、native WebGPUで測定した。道路strokeの被覆生成をcompute shaderで行う比較用実装を追加し、[先の3方式](drawing2d-three-stroke-methods.md)も同じ実行で測り直した。今回の試作ではCPU版Sparse StripsよりCPU準備は大きく減ったが、GPUの被覆計算に約42msかかり、パッチ方式を上回る結果にはならなかった。

## 実装した範囲

入力は既存の`StrokePathCommand2D`で、三角形への展開と曲線のflattenはCPUに残す。局所座標の形状bufferはGPUへ保持し、パンでは再転送しない。CPUは配置、clip、16×16pixelの処理領域と、三角形数によるworkgroupの区分を更新する。

GPUでは以下を毎フレーム実行する。

1. workgroupで三角形を64個ずつ読み、画面座標へ変換する。
2. 16×16pixel領域と交差する候補を判定して共有メモリへまとめる。
3. 各pixelの4×4サンプルについて三角形内外を評価し、stroke内の和集合を16bitのmaskへ書く。
4. 別の描画passでmaskのbit数から被覆率を求め、入力順にpaintを一度適用する。

共有の被覆bufferは2048×2048のuint、16MiBとし、部分ごとにcompute生成と合成を繰り返す。各領域の全pixelを書き直すので最終的な地図画像をcacheする方式ではない。実地図では58～59部分に分けて処理した。WebGPUとVulkanの両方で実行できる。

これは曲線処理やパスの準備まで含めてGPUへ移す完全なcompute rendererではない。CPUで走査線区間や画素ごとの被覆を作る処理は移したが、CPUによる形状準備と処理領域の割当は残る。Sparse StripsをGPUへそのまま移植する実装でもない。

## 計測条件

OpenFreeMapの`planet/20261122_124456_pt/`、東京、zoom 14、可視9タイル、道路14,700命令、Segoe UI、論理1024×768、PixelScale 1.5、物理1536×1152を使った。背景、水域、文字は共通rendererで描く。単色strokeと矩形clipを比較対象とする。

診断APIからDown 1回、Move 12回、Up 1回を注入し、最大12×6論理pixelを往復する。入力の消費、カメラの移動と開始位置への復帰を検証し、同じ不変描画列を各方式へ渡した。

各方式はwarmup 15フレーム、前静止8、パン12、後静止8で測った。三角形→パッチ→Sparse Strips→computeと、その逆順の2回を実行した。性能測定は計344フレーム、画素検証は別区間で行った。GPU試験との同時実行は避けている。

CPU準備は方式固有の準備時間である。フレーム時間はCPU準備、共通描画の準備、記録、提出、GPU完了、一時資源の返却を含む。一定量のGPU読戻しcopyは含むが、CPU読戻し、色差計算、hash、PNG生成は性能区間に含めない。UIの入力待ちとpresentを含まないoffscreen計測であり、表示fpsそのものではない。

## 結果

範囲は実行順を変えた2回の平均値であり、単一フレームの最小・最大ではない。

| 方式 | パンのCPU準備 | パンのGPU合計 | パンのフレーム時間 |
| --- | ---: | ---: | ---: |
| 通常のGPU三角形描画 | 12.3～44.2ms | 9.3～11.0ms | 34.8～86.4ms |
| GPUパッチ展開 | 11.5～11.8ms | 8.8～10.0ms | 32.8～33.7ms |
| CPU版Sparse Strips | 327.5～328.3ms | 11.9～14.7ms | 354.2～356.1ms |
| compute被覆生成 | 11.6～14.3ms | 43.8ms | 69.1～76.4ms |

compute方式のGPU合計のうち、被覆生成のcompute passが約42.0ms、合成や共通描画のrender passが約1.9msだった。CPU準備とGPU時間を単純に足してフレーム時間にはしない。記録、転送、待機と共通描画のCPU準備も含むためである。

CPU版Sparse Stripsに対して被覆生成を移す効果は確認できた。パン時のstroke関連uploadも約43.1MiBから約8.57MiBへ減った。ただし被覆計算のGPU費用が大きく、今回の試作ではGPUパッチ方式より遅かった。

compute方式は前静止でも平均55.1～58.9ms、後静止で55.6～56.6msだった。パン24フレームすべてが16.67msを超え、最大は84.8msだった。**静止・ドラッグとも安定60fpsは未達である。**

GPUとUpload stagingの可変領域は約86.9MiBだった。これは形状buffer、配置と処理領域のbuffer、16MiBの被覆bufferなどの合計で、CPUの配列、共通renderer、出力と読戻し画像、driverの内部領域は含まない。静止時の方式固有uploadは0で、パン時も形状bufferを再利用した。

## compute時間を含む診断

従来のtimestamp診断はrender passだけを計測していたため、native WebGPUのcompute passにも開始・終了queryを追加した。JSONLの`totalMilliseconds`は両方の合計とし、`computeMilliseconds`、`renderMilliseconds`、各passの`kind`を保存する。computeを選んだのにcompute queryがない場合、比較ツールは失敗する。

今回のcomputeの各測定frameで58～59個のcompute passを確認した。約43.8msというGPU合計からcomputeの約42msを除外していない。GPU timestampはbuffer転送やpass間のbarrierを含むGPU全体の経過時間と同一ではない。frameのGPU完了までの時間も併記して評価する。

## 画質と回帰確認

通常の三角形描画を基準に、compute方式の差は最大1,507画素、最大linear色成分差は約0.04065だった。全体1,769,472画素に対する差で、CPU／GPUの端点規則、変換と丸めの差を含む。全結果は今回設定した1サンプル分のcoverage差と量子化を考慮した検査範囲内だったが、全画素一致ではない。

VulkanとWebGPUの試験では、computeも既存の方式一覧へ加えて同じ入力を描く。strokeの自己重なり、半透明の描画順、round／miter／bevel、butt／square、矩形clip、半画素移動、DPI 1／2、静止の再uploadが0であること、パン時の形状bufferの再利用を確認する。画面の列0にかかる処理も回帰試験へ含める。

## 解釈と次の検討対象

今回のkernelではCPUの被覆生成を除く目的は達成したが、その費用を十分小さなGPU処理へ置き換えられていない。compute pass内の候補探索、共有メモリへの整理、サンプル評価は一つの計測区間に含むため、内部のどれが支配するかはまだ分離していない。

実装上は、各形状のbounds内にある空の領域にもworkgroupを割り当てること、領域ごとに三角形を読み直すこと、workgroup内の同期と候補の直列整理が残る。これらは改善候補であり、vendor profilerで支配率を確認した結果ではない。CPUで事前計算した索引の保持、GPUでの全体binning、処理領域の圧縮、近似精度の変わらないサンプル評価の簡略化は比較していない。

この結果からcompute方式全般が遅いとは結論しない。Velloの完全な移植やGPUによる曲線の展開も行っておらず、今回のkernelと共通基盤での測定結果である。既定rendererの方式は切り替えていない。

## 再実行と出力

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font /path/to/font.ttf --drawing-comparison /path/to/output
```

比較オプションは現在、computeを含む4方式を実行する。`inputs.json`、`results.json`、方式とroundごとのJSONL、別区間の`-validation.jsonl`、静止・パンのPNGを保存する。今回のraw出力は`C:\src\Lumyte\artifacts\maps-compute-comparison`にある。

実装は`StrokeMethodRenderer2D`、`stroke-method-compute.slang`、`stroke-method-compute-resolve.slang`へ接続した。公開APIを追加せず、比較用の内部方式として扱う。

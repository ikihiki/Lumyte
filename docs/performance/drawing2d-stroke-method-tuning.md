# 4方式の描画処理を個別に最適化する

2026-12-06、Windows x64、RTX 4080 SUPER、native WebGPUで測定した。[配置と候補の保持](drawing2d-stroke-placements.md)に加え、CPU三角形・GPUパッチ・CPU Sparse Strips・computeの方式固有の処理を変更した。比較用の内部rendererであり、既定rendererの切り替えは行っていない。

## CPU三角形

GPUへ送る各三角形から、vertex shaderで使わないヘッダーを除き、4個から3個のVector4へ圧縮した。GPUとupload stagingの形状bufferを25%縮小する。プリミティブ番号は維持し、CPU側の管理情報は残す。

被覆resolveでは、clip境界にかからないpixelについて、16個のR8サンプルを4回の線形補間で平均する。2×2サンプルの中点を読むので、4個の値の平均になり、それを4回平均して従来の16値の平均を得る。R8はlinearの被覆値で、色画像のsRGB補間ではない。clip境界では16サンプルを個別に判定する経路を残す。

## GPUパッチ

被覆resolveにはCPU三角形と同じ変更を使う。線分パッチの法線をCPUで事前計算し、既存recordの空き要素へ保持する。vertex shaderで各頂点のnormalizeと半幅の乗算を繰り返す費用を除く。roundパッチは、円周の分割数ごとに単位円の座標をCPUで作り、形状bufferの末尾に共有する。vertex shaderで毎回sin／cosを計算する処理を、座標の読取りへ置き換えた。形状と拡大率が同じ間はこのbufferを再利用する。

今回のOpenFreeMap比較styleはbutt／miterであり、円周座標共有の性能を測る入力ではない。roundはGPU試験で正確性を確認し、この地図の性能差を円周座標共有だけの効果とはしない。CPUとshaderの法線や三角関数の丸めには差があり得るため、全画素一致を採用条件にはしない。パス、stroke幅、分割数、16サンプルの被覆合成は維持する。

## CPU Sparse Strips

従来は各subrowの区間を合併した後、外接矩形内をpixel単位で走査し、被覆bitを数えていた。変更後は合併した区間の端で被覆数が変わるイベントを作り、一定の被覆数が続く区間を出力する。空のpixelを走査するための配列とループを除く。

同じX範囲と被覆数の区間が隣接する行へ続けば、縦方向にも一つの矩形へまとめる。形状内で矩形は重ならず、被覆数に応じて色を一度だけ適用する。形状間は元の描画順で連結する。

単色paintと正規化した矩形clipは主threadで準備し、不変の形状データから被覆を生成する仕事を最大8threadへ分ける。workerは別々の出力を作り、完了後に入力順で連結する。CPU処理の並列化であり、複数のGPU frameを同時に実行する変更ではない。workerは行・区間・イベントの作業領域を借り、使った行だけを初期化する。保持する作業領域は最大8個で、形状ごとの出力配列と最終の連結配列も再利用する。GPUへはListの実要素を直接コピーし、毎frameの大きなToArrayを除く。CPUで保持するメモリは増え得る。

## compute

三角形bufferを3個のVector4へ圧縮する。候補リストは64pixel領域単位から16×16pixelのworkgroup単位へ絞る。線形変換後の三角形のboundsを保持し、小数部分の変化と数値誤差に備えた2pixelの余白を含めて候補を選ぶ。この索引とdispatch記述は配置とともに保持する。

候補がない処理単位も、前frameや前ページの被覆が残らないよう0を書き込む。候補リストが空なら幾何の読取りと16サンプルの評価を省略する。clear用の別dispatchや16MiBのページ全体copyを使わず、通常のdispatchへ混ぜる。

候補数ごとに8・16・32などへ細かくdispatchを分ける試作は、GPU計算を減らしてもCPUの記録費用が増えた。最終版は64以上のbucketへまとめ、workgroup内の候補整理だけを実際の候補数に制限する。各laneが自分の候補flagを初期化する直後の同期を省き、共有データ利用前には同期を残す。pixel内の16サンプルの重心座標は基点と傾きから評価し、全ての有効サンプルが埋まれば候補探索を終える。サンプル数は減らさない。

同期と数式の変更だけの初期試作では、compute時間の差は小さかった。このため処理単位の候補索引と、候補が空の場合の計算の省略を追加した。GPUによるパス展開や全体binningへ全面的に置き換えたものではない。

## 共通の処理と計測条件

新しい描画列を受け取る際、stroke命令を集める配列を再利用する。14,700参照の配列を毎回確保する処理を除く。水域や文字などの共通rendererの準備、描画記録、GPU完了待ちは残る。

物理1,536×1,152pixel、scale 1.5、同じdataset、フォント、9タイルの地図を使用する。診断APIから入力を注入して描画列を取得し、各方式を正順・逆順に実行する。各方式の動的経路を最低2周・最低5秒温めた後、15回warmup、静止8、パン12、後静止8frameを測る。長いパンも4方式すべてで測り、最大の移動は物理90pixelとする。

最終コードで`LUMYTE_STROKE_TUNING=0`を指定した従来経路と、変数を解除した変更後を比較する。配置保持、周辺領域の方針などは揃える。CPU三角形とGPUパッチは入力全体の配置を保持し、computeは周辺64pixelを保持する。最終画像や地図タイル画像のcacheは使わず、coverageを毎frame生成する。

画素比較は計測区間から分離し、変更前のCPU三角形を基準にする。許容誤差はlinear色成分差`1/16 + 0.008`以下とし、全画素一致とは区別する。CPU三角形とSparse Stripsの選択ケースでは同じ方式の変更前との全画素一致も検査する。

`RecordMilliseconds`は共通描画の準備を含む記録からFinishまで、`SubmitWaitMilliseconds`はsubmitからGPU完了待ちまでの壁時計時間とする。`CommonPrepareMilliseconds`は記録時間の内数なので二重に足さない。GPU timestampはpass内だけを測り、buffer転送やpass間の待機を含まない。frame時間はそれらのGPU完了待ちを含める。

描画列は事前取得し、UI側の入力処理、描画列の記録、タイル到着、presentationはこのframe値に含めない。実UIでの安定60fpsをこの測定だけでは判断しない。

## 最終結果

同じ最終コードで変更の有無を切り替え、9タイル、14,700個のstroke、入力とカメラ記録の一致を確認した。以下は正順・逆順の各回の平均範囲で、単位はms。

| 方式 | パンCPU準備・変更前 | パンCPU準備・変更後 | パンGPU・変更前 | パンGPU・変更後 | パンframe・変更前 | パンframe・変更後 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| CpuTriangles | 1.53～1.81 | 1.73～1.76 | 4.12～4.54 | 4.28～4.39 | 14.17～15.24 | 14.81～15.42 |
| GpuPatches | 1.45～1.75 | 1.38～1.86 | 4.38～4.46 | 4.04～4.08 | 14.63～15.53 | 14.18～15.73 |
| SparseStrips | 313.90～337.50 | 68.33～73.03 | 9.62～11.19 | 2.26～7.20 | 336.00～365.04 | 78.16～92.89 |
| ComputeTiles | 1.37～1.64 | 1.57～1.65 | 9.16～9.71 | 6.66～7.75 | 17.62～19.65 | 15.95～16.90 |

CPU三角形はframe時間の改善を確認できなかった。GPUパッチはGPU時間が減ったが、記録と待機も含むframe時間の範囲は変更前と重なった。被覆の読取り削減や法線の事前計算がGPU全体の費用を全て解消するわけではない。

CPU Sparse StripsはCPU準備が約4.6倍速くなり、frame全体でも約4倍へ改善した。ただし約78～93msであり、60fpsには届かない。computeも平均を短縮したが、まだ全frameの期限を守れていない。

| 方式 | 状態 | p50 | p95 | p99 | 最大 | 16.67ms超過 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| CpuTriangles | static | 12.67 | 14.76 | 14.76 | 14.76 | 0/16 |
| CpuTriangles | pan | 14.92 | 16.96 | 17.87 | 17.87 | 3/24 |
| CpuTriangles | settle | 12.90 | 15.05 | 15.05 | 15.05 | 0/16 |
| GpuPatches | static | 13.58 | 17.07 | 17.07 | 17.07 | 1/16 |
| GpuPatches | pan | 15.03 | 16.15 | 16.74 | 16.74 | 1/24 |
| GpuPatches | settle | 12.91 | 21.19 | 21.19 | 21.19 | 1/16 |
| SparseStrips | static | 10.10 | 18.81 | 18.81 | 18.81 | 4/16 |
| SparseStrips | pan | 87.78 | 98.74 | 109.19 | 109.19 | 24/24 |
| SparseStrips | settle | 10.14 | 16.17 | 16.17 | 16.17 | 0/16 |
| ComputeTiles | static | 15.41 | 16.36 | 16.36 | 16.36 | 0/16 |
| ComputeTiles | pan | 16.42 | 17.76 | 18.40 | 18.40 | 7/24 |
| ComputeTiles | settle | 14.05 | 15.98 | 15.98 | 15.98 | 0/16 |

| パンの変更後 | CPU準備 | 記録全体 | うち共通描画準備 | submit／wait |
| --- | ---: | ---: | ---: | ---: |
| CpuTriangles | 1.73～1.76 | 5.23～5.63 | 3.71～4.02 | 7.79～7.95 |
| GpuPatches | 1.38～1.86 | 5.16～5.97 | 3.60～3.95 | 7.59～7.81 |
| SparseStrips | 68.33～73.03 | 4.50～4.62 | 4.02～4.15 | 5.25～15.17 |
| ComputeTiles | 1.57～1.65 | 4.20～4.58 | 3.40～3.64 | 9.65～11.07 |

GPU時間に対して記録とsubmit／waitの壁時計時間が残っている。ここには共通描画のCPU準備、driver処理、転送、GPU完了とtimestamp読戻しの待機などを含む。CPUを実際に使用した比率や、driver内部の各処理の寄与率へ分解した数字ではない。

| 方式 | パンupload・変更前 MiB | 変更後 MiB | 可変GPU／staging・変更前 MiB | 変更後 MiB |
| --- | ---: | ---: | ---: | ---: |
| CpuTriangles | 0.90 | 0.90 | 159.29 | 145.86 |
| GpuPatches | 0.90 | 0.90 | 135.91 | 135.91 |
| SparseStrips | 43.06 | 39.68 | 107.88 | 99.49 |
| ComputeTiles | 0.90 | 0.90 | 96.16 | 102.55 |

CPU三角形のGPUとstagingの形状bufferは25%縮小し、合計約13.42MiBを削減した。固定の被覆textureなども含む上表全体の容量が25%減る意味ではない。CPU Sparse Stripsの出力はパン平均で約141万行から約130万矩形になり、uploadは約43.06MiBから約39.68MiBになった。主な速度改善は出力数だけでなく、空pixelの走査、行の索引、配列確保とコピーの削減、並列化による。

容量は比較用rendererの可変GPU／upload stagingだけで、CPUの作業領域と出力配列、共通renderer、出力と読戻し画像、driver内部の容量を含まない。CPUの確保削減のため保持する配列は増えており、この表をプロセス全体のメモリ量とは扱わない。

全方式・全snapshotの画素検査は許容範囲内だった。

| 方式 | 最大差分画素数 | 最大linear色成分差 |
| --- | ---: | ---: |
| CpuTriangles | 161 | 0.04065234 |
| GpuPatches | 124 | 0.04065234 |
| SparseStrips | 1476 | 0.04065234 |
| ComputeTiles | 1507 | 0.04065234 |

### 長い往復の変更後

最大で論理60pixel・物理90pixelの往復を、同じ9タイルと14,700個のstrokeで4方式とも測った。入力の消費、カメラの移動と復帰、全snapshotの画素検査が成功した。以下の単位はms。

| 方式 | パンframe平均範囲 | p50 | p95 | p99 | 最大 | 16.67ms超過 | 配置再利用 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| CpuTriangles | 15.35～16.32 | 15.56 | 18.27 | 18.63 | 18.63 | 9/24 | 24/24 |
| GpuPatches | 14.18～15.53 | 14.64 | 16.57 | 16.64 | 16.64 | 0/24 | 24/24 |
| SparseStrips | 77.27～87.96 | 81.53 | 89.83 | 89.96 | 89.96 | 24/24 | 0/24 |
| ComputeTiles | 22.75～24.95 | 16.36 | 62.61 | 75.60 | 75.60 | 9/24 | 20/24 |

GPUパッチはこの長い往復の24frameすべてで16.67ms以内だった。一方、短い往復は24frame中1件が16.74msだったため、**安定60fpsを達成したとは扱わない。** 入力列を事前取得しているため、実UIの入力・記録・presentationを含む検証も別に必要になる。

computeは64pixelの保持範囲を超えると配置と処理単位の索引を再構築する。長い往復では24frame中4件が再構築で、最大75.60msだった。短いパンの平均が改善しても、この境界の費用は解消していない。CPU Sparse Stripsも大幅に改善したが、CPU被覆生成の費用が残り60fpsには届かない。

今回の入力ではCPU三角形とGPUパッチが最速の範囲にある。次の改善対象は共通描画と記録・待機、CPU被覆の区間生成、computeの境界更新である。平均だけで方式を採択せず、対応する形状、保持容量、入力変化時の費用も含めて評価する。

## 採用しなかったcomputeの試作

ページ開始時にゼロのGPU bufferから16MiBをcopyして初期化する試作は、compute時間が約7.1～7.4msから約6.1～6.3msへ減っても、frameは約16.6～17.7msから約17.7～19.5msとなり、全体は速くならなかった。GPUとstagingの初期化用bufferで32MiBも増えるため採用しなかった。

全入力の領域を保持するcomputeも試した。移動に伴う配置の再構築は除けたが、ページ数が約12から25へ増え、パンのframeは約21.8～24.3msだった。この方式をcomputeの標準にはせず、周辺領域の保持を残す。`LUMYTE_STROKE_ALL_REGIONS=1`で比較できる。

## 回帰検証

Drawing2Dの513件、Maps.Sessionの実GPU試験を含む84件を実行した。WgpuとVulkan、DPI 1／2、半透明の自己重なりと描画順、clip、小数移動、stroke幅と命令構造の変更、画面外からの進入を含む。追加したCPU試験では、重複する三角形から大きな矩形を一つにまとめること、部分被覆と空の行を保つこと、作業領域の再利用で前の被覆が残らないことを検査する。GPUでは入力からstrokeがなくなって再び追加される場合も検査する。

## 再実行と出力

```powershell
$env:LUMYTE_STROKE_TUNING = '0'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --drawing-comparison C:/src/Lumyte/artifacts/maps-tuning-results-control
Remove-Item Env:LUMYTE_STROKE_TUNING
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --drawing-comparison C:/src/Lumyte/artifacts/maps-tuning-results
$env:LUMYTE_STROKE_PAN_STEP = '10'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --drawing-comparison C:/src/Lumyte/artifacts/maps-tuning-results-long
```

`results.json`にframe、CPU工程、記録、submit／wait、GPU timestamp、転送、可変GPU／staging容量、strip／矩形数、画素比較を保存する。`inputs.json`に入力とカメラ、方式別JSONLにGPU timestamp、PNGに画質検査用の出力を保存する。

初期試作のraw出力は`maps-tuning-control`と`maps-tuning-initial`、ページcopyで初期化する試作は`maps-tuning-final-control`、`maps-tuning-final`、`maps-tuning-final-long`、全領域保持のcomputeは`maps-tuning-compute-clear`、最終は上記3ディレクトリにある。初期試作と最終は実装が異なり、最終比較の値として混ぜない。

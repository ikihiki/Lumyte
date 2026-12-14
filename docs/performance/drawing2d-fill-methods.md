# 複雑な面の4描画方式の比較

2026-12-06、RTX 4080 SUPER（driver 617.14）、Windows、Release、wgpuで実行した。実装はDrawing2D内部の実験用で、通常のrendererは置換していない。

合成図形ではStencil then Coverが有力だった。一方、実地図とUI文字を含む入力ではCPU走査線方式が最も軽かった。今回の実地図では4方式とも16.67 msを超え、60fpsには達していない。

## 実装

入力は通常の`FillPath`と塗り規則で、外部に三角形やGPU bufferを要求しない。線は既存の最適化済み`GpuPatches`で描き、面と線の順序を保つ。

| 実験名 | 面の処理 |
| --- | --- |
| `StencilCover` | 輪郭の各辺と共通原点からGPUで三角形を生成し、向き付き加減算／反転でステンシルへ記録。塗り規則で選択した部分を被覆へ変換して合成する |
| `EdgeCompute` | 輪郭を線分に分割し、16×16領域ごとに右向き半直線と交差し得る辺を登録。Computeでサンプルごとのwindingを求める |
| `CpuScanline` | CPUで各サブ走査線の交差を整列し、windingから塗る区間を求める。被覆率が同じ横区間を矩形にしてGPUへ送る |
| `CurveCompute` | 二次・三次ベジェをy極値で単調な部分へ分け、制御点をGPUへ送る。各サンプルのyとの交差を24回の二分探索で直接求める |

`CurveCompute`は曲線をGPUで直接評価する系統の実験で、Loop–Blinnの陰関数評価そのものではない。VelloやNV_path_renderingの実装を移植したものでもない。

全方式で4×4の16点サンプリング、EvenOdd／NonZero、単色の半透明合成を使う。線分化する方式の許容誤差は1/512物理pixelとした。矩形clip、変換、反転、画面外の形状も試験する。任意のパスclipやgradientはこの実験rendererの対象外で、未対応入力は例外にする。

## 処理領域と正しさの修正

初期実装で各面に画面全体を割り当てると、小さな水面や文字にも大量の仕事が発生した。最終実装は面の境界とclipから処理矩形を求め、Computeの候補・dispatch、CPU走査、resolveをその範囲へ限定する。

Stencilでは被覆テクスチャの必要部分を矩形描画で消去し、cover時にステンシル値も0へ戻す。輪郭のfanを同じ矩形へscissorしないと、cover外に残った値が後続の面に混ざったため、fanにもscissorを適用した。スクラッチは再利用するが、完成画像のキャッシュは使わない。

曲線を画面座標のまま評価すると、画面下部の小さな文字で精度を失った。サンプル位置を原点として曲線を評価することで修正した。大きな座標上の小さな曲線と、スクラッチを連続使用するGPU回帰試験を追加した。

Stencilは8bitのwindingで、256の倍数へwrapするような極端な多重巻きは未対応。この方式の一般入力への適用には、桁あふれの扱いも別途必要になる。

## 比較条件

合成入力は、逆向きの内周を持つ穴、同じ向きの内周に対する両塗り規則、自己交差する星、二次・三次曲線の交差、半透明の線と面の交互描画で構成する。

| 入力 | 物理解像度 | 内容 |
| --- | --- | --- |
| 合成・小 | 768×576 | 面6個とGpuPatchesの線を混在 |
| 合成・大 | 1536×1152 | 同じ入力を拡大 |
| 合成・重なり | 1024×768 | 面の組を4回重ね、面24個を描く |
| 実地図 | 1536×1152 | OpenFreeMap東京9タイルを初期状態とし、UI文字込みで`FillPath` 332個、`StrokePath` 14,700個 |

実地図は診断APIから6回のパンと6回のホイールズームを注入し、各段でタイル採用を待って通常UIの記録を取得した。物理マウスは操作していない。入力、HTTP取得、UI記録は計測区間に含まない。ズームは14から13.25へ変化し、途中でsource zoomや可視タイルが変わる。

各入力について4方式を順方向・逆方向に1回ずつ実行する。各runで全18入力をprewarmし、初期入力を再準備した後、静止6frame・パン6frame・ズーム6frameを計測する。合計576計測frame。表は2回のrunの平均値の範囲で、単位はms。短い標本であり、安定60fpsや長時間のp99を示すものではない。

frame時間はCPU準備、記録、submit、GPU完了待機、使用済み共通描画の後処理を含む。画素のreadbackとPNG出力は計測frameに含めない。GPU timestampはpass内部の時間で、転送・pass間barrier・CPU記録を含まない。presentも含まないため、表の逆数を実ウィンドウのFPSとしては扱わない。

## 実地図の結果

| 方式 | 静止 | パン | ズーム | 計測中の最大frame |
| --- | ---: | ---: | ---: | ---: |
| StencilCover | 36.48–36.68 | 61.69–72.23 | 148.79–153.39 | 184.91 |
| EdgeCompute | 184.13–187.26 | 202.30–210.58 | 280.05–291.45 | 305.74 |
| CpuScanline | 31.13–32.46 | 50.05–52.26 | 139.47–141.70 | 166.90 |
| CurveCompute | 52.93–53.63 | 78.26–81.64 | 160.38–164.59 | 177.89 |

| 方式 | 静止時GPU pass合計 | 初期の形状要素数 |
| --- | ---: | ---: |
| StencilCover | 8.11–11.30 | 47,249辺 |
| EdgeCompute | 160.74–167.03 | 47,249辺 |
| CpuScanline | 5.32–5.92 | 47,249辺 |
| CurveCompute | 34.57–34.79 | 3,944線分／単調曲線 |

UI文字の曲線も面の入力に含まれる。曲線直接評価では要素数を約1/12へ減らせたが、サンプルごとの二分探索は重い。線分Computeは候補の辺を16サンプルで繰り返し判定するため、GPUが主な負荷になった。

初期の形状／記述bufferは、GPUとupload用を合わせてStencilCover 1.54 MiB、EdgeCompute 6.20 MiB、CpuScanline 1.77 MiB、CurveCompute 0.92 MiBだった。これとは別に、Stencilの4倍解像度の被覆＋depth/stencilは180 MiB相当、Computeの被覆bufferは9 MiBを使う。Stencilの値はdepth/stencilを4 byteとして計算した概算で、driverの実配置は含まない。出力・readback、共通の線描画、CPU上のコンテナもこの値に含めていない。

Stencilでは面ごとのmask／resolve、CPU走査線でも面ごとの描画passが残る。GPU timestampだけではframe全体の費用を説明できず、多数の小さな描画の記録と切り替えも無視できない。

パン終端やズームでは共通の道路処理も再準備する。準備時間は面だけの値ではなく、新規タイルや拡大率変更による道路形状の再構築も含む。先の道路中心の比較とは、UI文字を含めた全`FillPath`の処理経路と計測条件が違い、直接比較できない。

## 合成入力の結果

1536×1152、面6個と線の混在。

| 方式 | 静止 | パン | ズーム |
| --- | ---: | ---: | ---: |
| StencilCover | 4.50–4.68 | 4.32–4.76 | 5.57–9.51 |
| EdgeCompute | 5.75–10.57 | 10.44–13.28 | 11.05–12.61 |
| CpuScanline | 15.22–15.45 | 14.73–15.44 | 13.71–14.36 |
| CurveCompute | 6.06–6.87 | 6.66–7.39 | 6.28–7.16 |

1024×768、半透明の面24個。

| 方式 | 静止 | パン | ズーム |
| --- | ---: | ---: | ---: |
| StencilCover | 5.42–5.88 | 6.15–6.40 | 5.83–6.32 |
| EdgeCompute | 11.53–13.89 | 19.47–20.43 | 17.79–18.93 |
| CpuScanline | 25.80–25.90 | 25.25–25.70 | 24.42–24.53 |
| CurveCompute | 7.58–7.98 | 7.00–7.85 | 8.08–8.78 |

今回のような少数の大きな面では、StencilCoverが軽い。曲線の直接評価も、細分化した多数の辺を判定するComputeより有利だった。方式全般の優劣ではなく、この初期実装と入力に対する結果である。

## 画素検証と回帰試験

各runの静止・パン2段・ズーム1段をCPU走査線の参照画像と比較した。合計128比較すべてで、各チャンネルの線形色差が1/16 + 0.009以下だった。GPUラスタライズの辺の扱いや曲線近似が異なるため、bit完全一致は要求しない。

別のGPU試験では、CPU走査線とは独立したサンプルごとの右向き半直線のwinding判定とも比較する。両塗り規則、穴の向き、自己交差、反転、clip、半透明の描画順、移動・拡大、画面下部の小さな曲線、スクラッチの再使用を確認した。

Drawing2D 513試験とMaps Session 87試験、計600試験が成功した。Maps側はGPU試験を有効にして実行した。通常のanalyzerを含むRelease buildとMarkdown検証も行う。

## 再実行

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow --fill-comparison /path/to/synthetic-results
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --fill-map-comparison /path/to/map-results
```

`LUMYTE_FILL_VALIDATE_ONLY=1`を指定すると、prewarmと性能計測を省略して4方式の画素比較だけを行う。公開サーバーへの自動CI試験は追加していない。

生成物は`results.json`、GPU timestampのJSONL、方式ごとの初期画像PNG。実地図では初期のコマンド数と、直線パスの2種類の準備結果の一致を`inputs.json`へ保存する。今回の最終生成物はworkspace外側の`artifacts/fill-method-results-final`と`artifacts/fill-map-results-final`にある。

実装は`FillMethodRenderer2D`、`FillExperimentGeometry2D`、`fill-fan.slang`、`fill-edge-compute.slang`、実行入口は`FillMethodBenchmark`。GPU試験は`FillMethodGpuTests`に置く。

GPU走査線方式を加えた後の5方式の再比較は[GPU走査線の比較資料](drawing2d-gpu-scanline.md)を参照。上の4方式の値は、その追加前の計測を保持している。

## 次の改善候補

- 多数の小さな面と文字を、面ごとのpassではなく領域単位でまとめ、領域内の描画順を保持する。
- EdgeComputeは領域の初期windingと境界辺を分け、内部を一括処理する。現在は右側の候補辺を各サンプルで再走査している。
- CurveComputeは単調曲線の直接評価を保ちつつ、二次曲線の解法や保守的な内部判定で24回の探索を減らす。
- CPU走査線は辺の行別登録、並列化、静止時のCPU形状の再利用を進める。現状は静止時にも走査線の準備とGPUへの再転送を行う。
- 共通の道路処理は、新規タイルやズームで全形状を再構築する費用を減らす。

これらを実装して再測定するまでは、通常rendererへの採用や安定60fpsを結論づけない。

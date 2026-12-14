# 建物と日本語ラベルを増やした地図の比較

2026-12-06、RTX 4080 SUPER、Windows、Release、wgpuで確認した。実ウィンドウには日本語の地名・道路名・水域名・公園名・POI名を表示し、上部の4ボタンで情報量を切り替えられるようにした。

少ない図形での方式順位は、文字を増やすと変わった。今回の画素基準を満たす方式では、基本表示はCPU走査線、建物・緑地はStencil、文字ありの2密度はGPU走査線が最も軽かった。Stencilは文字の境界で画素基準を超え、文字ありの速度だけで採用できる結果ではない。

## 表示内容と入力

OpenFreeMap東京、初期zoom 14を使う。日本語fontは環境にある`NotoSansJP-VF.ttf`を明示指定した。追加レイヤーは元の名前と属性を保ってデコードする。[OpenMapTilesのschema](https://openmaptiles.org/docs/schema/)

| モード | 表示内容 |
| --- | --- |
| Base | 水面と道路 |
| Geometry | 建物、土地利用、緑地、水路を追加 |
| Labels | Geometryに、衝突回避した通常サイズの名前を追加 |
| Dense | 同じ地図形状に、小さい文字と狭い衝突余白、短い道路名の反復間隔を使用 |

LabelsとDenseの差は文字の設定である。ハローやPOI点記号は加えず、文字の輪郭が増える費用を比較した。道路名は線に沿わせ、地名・POIなどは点に配置する。点として供給される交通・公園ラベルにも対応する。

最大4096組の名前について、通常と高密度の2サイズをRecordの外で整形する。今回の整形累計は約468 msだった。名前の到着順とカタログ上限により、別起動では採用集合が変わり得る。以下の表は、同じ起動内で取得した各密度の固定入力による結果である。

| モード | 採用ラベル | 命令総数 | FillPath | StrokePath | 面パスのsegment総数 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Base | 0 | 15,039 | 333 | 14,700 | 9,824 |
| Geometry | 0 | 18,717 | 3,863 | 14,848 | 447,015 |
| Labels | 195 | 19,880 | 5,026 | 14,848 | 504,524 |
| Dense | 335 | 20,822 | 5,968 | 14,848 | 549,477 |

Labelsでは文字の輪郭が1,163個、Denseでは2,105個増えた。可視採用はBase／Geometryで9タイル、文字ありで余白を含む12タイルだったが、文字以外の描画命令は揃っている。335件は字数ではなく、配置した文字列の数である。

実画面は`GpuPatches`による線と、共通rendererによる面・文字の描画で確認した。以下の計測は面を各実験方式へ切り替えたもので、実画面のFPSとは異なる。

## 計測条件

1536×1152のoffscreen描画で、線は共通のGpuPatchesに固定した。各密度のUI記録を固定し、5方式を順方向・逆方向に実行する。各runで4frameをprewarmし、静止3frameを測定した。計120計測frame、各表の値は2回のrunの平均値の範囲、単位はmsである。

CPU準備、コマンド記録、submit、GPU完了待機などを含む。入力・HTTP・タイルデコード・文字整形・UI記録・present・画素readback・PNG出力は含まない。短い静止試験で、ドラッグ中の性能や安定FPSを示すものではない。

詳細表示では、面ごとのCompute・resolveなどのpassが2048個を超える。既存のtimestamp収集上限を超えるため、全密度・全方式でGPU timestampを無効にした。GPU単独時間や、その上限までの部分的な合計をGPU時間としては報告しない。以前のtimestamp有効の計測との直接比較もしない。

## 静止時の結果

| モード | StencilCover | EdgeCompute | CpuScanline | CurveCompute | GpuScanline |
| --- | ---: | ---: | ---: | ---: | ---: |
| Base | 31.5–36.8 | 189.7–193.8 | 22.9–27.1 | 46.5–48.6 | 33.3–39.1 |
| Geometry | 177.9–200.9 | 403.0–408.6 | 553.9–565.9 | 279.6–293.6 | 211.5–224.1 |
| Labels | 342.3–385.5※ | 1259.6–1319.1 | 673.6–684.2 | 629.2–642.0 | 459.1–491.2 |
| Dense | 460.7–539.0※ | 2098.0–2106.2 | 770.1–784.8 | 961.0–971.1 | 678.8–749.6 |

※Stencilの文字あり2モードは画素基準未達。高速でも、同じ品質で描けた結果としては扱わない。

情報を増やすと、現在の面ごとのpass・dispatchの構成が重くなる。GPU走査線も、Denseでは平均約714 msのうちコマンド記録が約476 ms、submit後の待機が約238 msだった。これはGPU単独時間とPCIe転送時間の分離ではない。

基本表示で最速だったCPU走査線は、建物と多数の文字が加わると、被覆を毎frame計算・転送する費用が増えた。文字ありではGPU走査線がCPU走査線を上回ったが、実験renderer全体の費用は依然として大きい。静止時に入力が同一でも、被覆を毎frame生成する条件は維持している。

UI記録の1回の観測はBase 17.7 ms、Geometry 15.0 ms、Labels 54.7 ms、Dense 39.9 msだった。これは短い単発観測で、初回の処理なども含み得る。上表には含めず、名前の整形時間や描画時間とも分ける。

## 画素検証で分かったこと

CPU走査線を参照とし、各チャンネルの線形色差が1/16 + 0.009以内かを確認した。40比較のうち、36比較は通過した。StencilのLabelsとDenseが各2回、計4比較で基準を超えた。

LabelsのStencilは1回あたり405チャンネル、Denseは78チャンネルが基準を超えた。最大差は約0.24で、完全一致や許容差内の描画とは報告しない。三角形の基準点を形状の近くへ変更しても、この差は解消しなかった。比較用の結果を保存し、通常rendererへの採用判断は保留する。

EdgeCompute、CpuScanline、CurveCompute、GpuScanlineは全密度で基準内だった。実ウィンドウはStencilを面描画に使っていない。文字列の表示、読み込み完了、診断APIによるパン・ホイールを別に確認した。

## 実装と範囲

`OpenMapTilesCartography`を追加し、従来のBaseGeometryとはresource identityを分けた。新しい名前はsampleのresource stageから有限カタログへ渡し、UI所有者上で最大16組・約5 msを目安に段階的に整形する。`MapSession.SetStyle`で不変な描画規則を差し替え、`LastRecordedLabels`で最後の成功した記録の採用数を観測する。[追加契約の設計記録](../adr/maps/MAPS-0001-ui-map-rendering.md#表示規則の差し替えと文字レイヤー追加提案)

詳細モードのデコード上限は累積256 MiB、1タイルの予約272 MiB、sessionの常駐・記録の予算はそれぞれ2 GiBとした。整形済み文字、HTTP入力cache、UI/GPU資源などは別で、process全体の上限ではない。ラベル表示は最大512件。地理範囲は従来どおり東京の登録75タイル、zoom 12～14である。

デコードとschema identityの試験120件、Maps SessionのGPUを含む試験90件、Drawing2Dの試験513件、計723件が成功した。新規試験では点・線の交通ラベル、公園の点・面、style差し替えの通知・schema不一致・停止後拒否、採用ラベル数の更新、大きな座標の回転した細い輪郭を確認する。これらの成功と、上のStencilの実データ画素差は区別する。

## 再実行と生成物

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --stroke-method GpuPatches
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --detail-comparison /path/to/detail-results
```

比較結果はworkspace外側の`artifacts/map-detail-results-final`へ保存した。`details.json`に入力、各モードの`results.json`に時間・画素差、`validation-failures.json`に基準未達のモードがある。方式別PNGには地図と帰属表示も含める。公開タイルの保存や自動CI取得は追加していない。

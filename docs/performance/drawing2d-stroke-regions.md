# 道路被覆の領域分割と作業リソースの再利用

2026-12-06、Windows x64、RTX 4080 SUPER、native WebGPUで測定した。[computeの初回測定](drawing2d-compute-stroke-method.md)から、形状の外接矩形を丸ごと処理する費用を減らした。比較用の内部rendererへの変更であり、既定rendererの切り替えは行っていない。

## 変更した処理

CPU三角形、GPUパッチ、computeの3経路に、形状ごとの領域索引を追加した。標準は物理64pixelの格子で、線形変換後のプリミティブの外接矩形が触れるセルへ候補を登録する。セルが空なら処理しない。roundパッチは変換後の円の保守的な外接矩形を使う。

索引は形状、stroke style、変換の線形成分が同じ間は保持する。パンでは整数移動量を適用し、画面とclipの範囲へ切り詰める。小数部分を含む移動に備えて候補の範囲に余白を持たせる。セル同士は整数pixelの境界で接し、同じstroke内の領域は重ならない。候補の被覆を合併した後に色を適用し、stroke間は元の描画順を維持する。

大きな形状ではセル寸法を倍増し、形状あたりのセル数を4,096以下、プリミティブ参照数を`max(4096, primitiveCount * 32)`以下に抑える。索引は画像ではなく、領域とプリミティブ番号の配列である。現在の比較用実装にはsession全体での索引メモリ上限は追加していない。

computeは各領域の候補リストを読み、16×16pixelのworkgroupへ分ける。従来の、形状全体の全三角形を各workgroupで調べる方式から候補を限定する方式へ変更した。64pixel領域内でも空のworkgroupは残り、候補の外接矩形は保守的である。完全なGPU binningやGPUでのパス展開は今回追加していない。

R8の作業texture、computeの被覆buffer、配置用のGPU／upload buffer、引数テーブルを再利用する。配置bufferの容量不足と形状bufferの変更時は関連付けを更新し、古い参照を解放してからリソースを返却する。GPU完了後にupload領域を更新し、再転送の前後にbarrierを置く。作業bufferの余裕は必要要素数の25%とし、転送量は実際に使う範囲のみとする。

作業領域の被覆は毎フレーム生成する。最終画像や地図タイル画像の再利用、フレームレートの引き下げ、サンプル数の削減は行っていない。CPU Sparse Stripsの被覆生成アルゴリズムは変更していない。

## 計測条件

診断APIから同じ12回のパン入力を注入し、カメラが移動して元に戻ることを確認する。物理1,536×1,152pixel、scale 1.5、OpenFreeMapの同じdatasetと画面を使用する。各方式は15回warmup、静止8、パン12、後静止8フレームを実行し、4方式の正順と逆順を測る。画素比較とPNG生成は計測区間から分離する。

同一の最終コードで`LUMYTE_STROKE_REGIONS=0`を指定した分割なしと、環境変数を解除した分割ありを比較する。両方とも作業リソース再利用を含む。したがって、この比較は主に領域分割の効果を示し、リソース再利用単独の短縮量を示すものではない。

## 結果

9タイル、stroke 14,700個で、両実行の入力とカメラ記録は一致した。以下は正順・逆順の各回の平均値の範囲で、単位はms。初回形状生成はwarmupに含めてこの表から除く。

| 方式 | パンGPU・分割なし | パンGPU・分割あり | パンframe・分割なし | パンframe・分割あり |
| --- | ---: | ---: | ---: | ---: |
| CpuTriangles | 8.71～9.27 | 4.47～6.89 | 33.08～79.82 | 35.03～66.46 |
| GpuPatches | 8.78～8.78 | 4.34～4.57 | 31.03～35.47 | 25.70～29.31 |
| SparseStrips | 10.66～16.24 | 14.27～14.84 | 338.33～373.65 | 339.73～347.57 |
| ComputeTiles | 45.29～51.81 | 9.10～9.11 | 75.65～87.56 | 34.10～34.27 |

computeの被覆生成だけでは43.44～49.96msから7.64～7.66msへ減った。GPUパッチのGPU時間は約半分になり、CPU三角形も低下した。computeは今回の実装で約8割減った。CPU Sparse Stripsには領域索引を使っていないため、実行間の差を最適化の効果とは扱わない。

ページ数は分割なしの58～59から、CPU三角形とcomputeが14、GPUパッチが14～15へ減った。GPUパッチのパンuploadは約4.42MiBでほぼ同じ、computeは約13.05MiBから約8.30MiBとなった。これは現在の両経路が候補リストを配置bufferへ格納する構成での比較で、以前のcompute測定のupload値とは実装が異なる。

| 方式 | 分割後の静止frame平均 | 分割後のパンCPU準備平均 | 静止の期限超過 | パンの期限超過 |
| --- | ---: | ---: | ---: | ---: |
| CpuTriangles | 19.42～26.77 | 17.88～36.16 | 11/16 | 24/24 |
| GpuPatches | 11.17～13.47 | 11.56～14.04 | 0/16 | 24/24 |
| SparseStrips | 13.16～15.18 | 311.40～318.65 | 0/16 | 24/24 |
| ComputeTiles | 15.75～17.18 | 14.26～14.30 | 6/16 | 24/24 |

**静止・ドラッグとも安定60fpsという目標には未達である。** GPUパッチはGPU側が約4.6msになった一方、パンのCPU準備と記録・共通描画・転送・GPU完了待ちを含むframe時間が残る。オフスクリーンの測定であり、UIのpresentationを含む表示fpsではない。

以下は分割ありの2回分をまとめた分布で、単位はms。

| 方式 | 状態 | p50 | p95 | p99 | 最大 |
| --- | --- | ---: | ---: | ---: | ---: |
| CpuTriangles | static | 23.57 | 33.55 | 33.55 | 33.55 |
| CpuTriangles | pan | 50.58 | 75.91 | 80.07 | 80.07 |
| CpuTriangles | settle | 15.40 | 42.03 | 42.03 | 42.03 |
| GpuPatches | static | 11.49 | 16.39 | 16.39 | 16.39 |
| GpuPatches | pan | 24.95 | 37.11 | 43.04 | 43.04 |
| GpuPatches | settle | 11.42 | 25.58 | 25.58 | 25.58 |
| SparseStrips | static | 14.16 | 16.38 | 16.38 | 16.38 |
| SparseStrips | pan | 344.17 | 376.21 | 382.15 | 382.15 |
| SparseStrips | settle | 28.68 | 37.78 | 37.78 | 37.78 |
| ComputeTiles | static | 16.08 | 18.97 | 18.97 | 18.97 |
| ComputeTiles | pan | 30.60 | 44.65 | 49.96 | 49.96 |
| ComputeTiles | settle | 15.92 | 18.39 | 18.39 | 18.39 |

CPU三角形の正順の実行と逆順の実行ではCPU準備に大きな差が残った。固定回数のwarmupだけでJITやGC、実行順の影響が解消したとは扱わず、両方の範囲と分布を残す。平均の改善を全フレームの期限達成とは読み替えない。GPU計測にもtimestampの計測費用を含む。

分割ありの画素検査は全方式で許容範囲内だった。

| 方式 | 最大差分画素数 | 最大linear色成分差 |
| --- | ---: | ---: |
| CpuTriangles | 192 | 0.04065234 |
| GpuPatches | 186 | 0.04065234 |
| SparseStrips | 1476 | 0.04065234 |
| ComputeTiles | 1507 | 0.04065234 |

raw出力は`C:\src\Lumyte\artifacts\maps-regions-baseline`と`C:\src\Lumyte\artifacts\maps-regions-final`に保存した。

## 画質と回帰検証

画素検査の基準は、領域分割を無効にしたCPU三角形の描画である。分割後のCPU三角形を基準に他方式だけを比較する構成にはしていない。GPUの端点規則と数値計算の差を考慮し、linear色成分差が`1/16 + 0.008`以下であることを検査する。全画素一致とは別の条件である。

WgpuとVulkanで、半透明の自己重なりと描画順、矩形clip、DPI 1／2、小数移動に加え、64pixel境界を越える負の移動、stroke幅変更時の形状とバインド情報の無効化を検査した。CPU試験では、shearをかけた円の境界が候補から落ちないことと、大きな三角形の索引が上限内へ収まることを確認した。Drawing2Dは510件、Maps.Sessionは実GPU試験を含む83件が通過した。

## 残っている費用

パンでは配置の構築、候補リストとdispatch記述の組み立て、uploadが残る。また、水域や文字などの共通rendererもフレームごとに準備する。GPU timestampはpass内だけを測り、これらのCPU費用、転送、pass間の待機全体を表さない。CPU準備時間とGPU時間の単純な合計をフレーム時間にはしない。

次は、画面端の領域の出入りだけを更新する配置管理、形状側の候補リストをGPUに保持してパン時の再送を減らすこと、共通描画の準備の再利用が検討対象になる。computeでは空workgroupの除外とworkgroup内の共有メモリ・同期・サンプル評価も残るが、今回のtimestampからそれぞれの支配率は分離できない。

## 再実行と出力

比較オプションは4方式を実行する。

```powershell
$env:LUMYTE_STROKE_REGIONS = '0'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --drawing-comparison C:/src/Lumyte/artifacts/maps-regions-baseline
Remove-Item Env:LUMYTE_STROKE_REGIONS
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/segoeui.ttf --drawing-comparison C:/src/Lumyte/artifacts/maps-regions-final
```

`results.json`に分割の有無、各フレームの時間、期限超過数、upload、可変GPU／staging容量、ページ数、画素比較を保存する。`inputs.json`には入力とカメラを、方式別JSONLにはrender／computeのGPU timestampを保存する。出力の画像は画質検査用であり、描画時の画像cacheには使用しない。

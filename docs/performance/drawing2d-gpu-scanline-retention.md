# GPU走査線の形状・候補集合の保持

2026-12-06、RTX 4080 SUPER、Windows、Release、wgpu。対象は比較用`FillMethodRenderer2D`で、通常のUI rendererは置換していない。[前段のバッチ化](drawing2d-gpu-scanline.md)を有効にしたまま、入力更新時のCPU準備と転送量を改善した。

## 変更した処理

不変の`Path2D`と平行移動を除いた変換をキーに、展開した辺とY方向の区間索引を保持する。同じPath参照は高速に検索し、参照が異なる場合も内容のhashと全segmentの一致で再利用する。回転・拡大縮小は完全一致を条件とし、近似精度の異なる辺を使い回さない。

制御点から求めるboundsを先に保持し、画面とclipに交わる形状だけ曲線展開・GPU格納・Y索引の生成を行う。画面外の形状を無条件に展開していた中間実装は採用していない。

辺と保持した候補集合は専用GPU bufferに置く。パンの平行移動はframe metadataで渡し、GPUで辺へ加算する。候補辺番号はfloat4の4成分に詰める。新しい辺・候補集合だけを追加転送し、frame bufferは色、clip、atlas配置、行タスクを更新する。

行候補は整数のローカル行番号をキーにする。小数平行移動の全範囲を含む保守的なY区間と丸め誤差の余裕から候補集合を生成し、GPUに保持する。GPUは毎frame、実際の変換後の辺と16サンプルで交差・被覆を再計算する。画像や被覆結果は保持しない。clipの左側の交差も残す。

保守的な候補集合が2048辺を超える場合や、大きな座標で丸め誤差の余裕を保証できない場合は、保持した区間索引からそのframeの正確な行候補を生成する。正確な行でも2048辺を超える場合は従来どおり明示的に失敗する。

共通のGpuPatches道路描画では、Path参照が違ってもsegment列が完全に一致する場合に既存の形状・配置を再利用する。線幅・変換・形状が変化した場合は再構築する。この内容比較は今回の保持経路で有効にし、他の比較方式の既定値は変更していない。

## 計測方法

OpenFreeMap東京、高密度の日本語ラベル、Noto Sans JP、物理1536×1152。診断APIでパン6frameとズーム6frameを注入し、静止6frameと合わせた同じ描画列を各方式に渡す。物理マウスは操作しない。

保持なし→あり→あり→なしの順に実行する。各runで18frameのwarmupと初期形状への復帰を行い、18frameを計測する。計測外で静止・パン・ズームの4frameをCPU走査線の基準画像と比較する。合計72frame、画素比較16件。計測時間にPNG出力・画素読戻しは含めない。UI記録・ラベル配置・タイル到着も計測区間外である。

```powershell
$env:LUMYTE_FILL_METHOD = 'GpuScanline'
$env:LUMYTE_FILL_GPU_TIMINGS = '0'
$env:LUMYTE_SCANLINE_RETAIN_COMPARE = '1'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --fill-map-comparison C:/path/to/results
```

`Preparation`には形状・候補・共通描画・buffer準備の時間、形状と行候補のhit／生成数、辺・候補の保持用bufferとframe用bufferの転送量を記録する。共通描画は`CommonPreparation`で形状・配置・descriptor・upload・bindingに分ける。GPU timestampは別実行とし、CPU準備や転送時間と混同しない。

## 同一入力での結果

最終実装のCPU比較は初期ラベル311。各値は2runの区間平均の範囲で、GPU timestampは無効。生データは作業用artifactの`scanline-retained-lazy-ab/results.json`に保存した。

| 区間 | 保持なし frame ms | 保持あり frame ms | 保持なし upload MiB/frame | 保持あり upload MiB/frame |
| --- | ---: | ---: | ---: | ---: |
| 静止 | 35.58–39.82 | 34.31–36.86 | 0 | 0 |
| パン | 250.38–255.08 | 87.47–94.08 | 30.38 | 7.00 |
| ズーム | 151.00–206.59 | 170.57–174.90 | 11.89 | 6.60 |

パンの平均は252.73→90.77 ms、約2.8倍。面のuploadは約77%減った。静止・ズームはrun間の差も大きく、明確な改善とは判断しない。いずれも16.67 msを超え、60fpsは未達。ズームでは線形変換やPath座標が変わるため、新しい形状・候補集合の作成が残る。

| パン時のCPU準備 | 保持なし ms | 保持あり ms |
| --- | ---: | ---: |
| 全体 | 216.69–223.43 | 62.89–63.88 |
| 面の形状・bounds | 44.93–71.88 | 12.21–12.48 |
| 面の候補集合・行タスク | 46.09–49.25 | 30.79–31.54 |
| 共通描画 | 91.51–124.97 | 15.64–17.18 |

候補集合のhitは約97,272行/frame、新規作成は約21,738行/frameだった。保持する形状の切り替え、画面へ入る行、キャッシュの全破棄などがあり、実地図の全frameで形状追加転送が0になるわけではない。frame用データの作成、候補集合の初回生成、共通道路描画の更新は引き続き費用がかかる。

最大の面用GPU＋upload容量は保持なし63.38 MiB、保持あり99.72 MiB。保持ありの概算CPUキャッシュはこの測定で最大約144.71 MiBだった。これは保持対象が増えることとの交換条件であり、メモリ削減の変更ではない。

### 実GPU処理時間

GPU timestampを有効にした別セッションで、4段階の表示情報をそれぞれ同じ入力のまま比較した。各runは静止3frameの平均。`scanline-retained-gpu`に48frameと画素比較16件を保存した。高密度の初期ラベルは347で、CPU比較のセッションとは別入力である。

| 表示情報 | 保持なし GPU pass合計 ms | 保持あり GPU pass合計 ms |
| --- | ---: | ---: |
| 基本 | 3.73–7.36 | 3.92–6.96 |
| 建物・緑地 | 9.40–10.83 | 11.32–15.38 |
| 通常ラベル | 9.54–9.88 | 9.92–10.00 |
| 高密度ラベル | 10.76–15.23 | 11.40–16.18 |

高密度のGPU時間は約6%増えた。computeは7.98–11.76→8.64–12.63 msで、renderはほぼ同程度。保守的な行候補の増加と平行移動の適用にはGPU費用がある。今回の効果は主にCPU準備・転送量の削減であり、GPU自体が高速化したとは言わない。timestampにはCPU準備、コピー、完了待ち、presentを含めない。

CPU比較16件とGPU比較16件の画素検査はすべて合格した。16サンプルと塗り規則は変更していない。今後の対象は、frame用行タスクの保持、部分更新、ズーム時の道路形状の再構築、短い行に使う共有メモリの削減である。

## メモリと再構築条件

キャッシュの概算CPU使用量が128 MiB、または保持用GPUデータが32 MiBを超えると、次の入力更新時に保持内容を全破棄して作り直す。1frameの追加でCPU概算256 MiB、保持用データ128 MiBを超える形状は明示的に拒否する。候補集合の保持が上限に達した場合はframe用の候補作成へ戻す。

GPUのupload／device bufferは容量が足りる間は再利用し、不足時に拡張する。キャッシュの全破棄後もbuffer容量は維持するため、そのframeは再構築と転送が発生する。概算CPU量は管理オブジェクトやコンテナの実容量を厳密に測った値ではなく、プロセス全体の上限ではない。`DataBytes`は面のframe用と保持用のGPU／upload buffer、`ScratchBytes`は面の被覆作業領域で、共通道路rendererのメモリや転送は含めない。

## 検証

関連GPUテスト9件が合格した。既存の穴・自己交差・両塗り規則・クリップ・混在描画順・最大候補数・atlas再利用に加えて、次を確認した。

- 別Pathオブジェクトで内容が同じ形状の小数座標パンは、辺の追加転送0でCPU基準の被覆と一致する。
- 画面外への移動からの復帰、clip変更、反転・ズームが古い被覆を使わない。
- 保守的な行候補が上限を超えても、正確な行候補が上限内なら正常に描画する。
- 内容が同じ道路Pathは配置を再利用し、線幅と形状の変更は再利用しない。再構築する経路と全画素が一致する。

ビルドは警告・エラー0。通常UIの表示方式を切り替える変更は含まない。

## ライブ画面のCPU内訳（2026-12-06）

後続のタイル命令列・CPU事前計算の保持を導入した状態で、Desktopの面・文字をGpuScanline、道路をGpuPatchesで描画した。1536×1152物理pixel、Dense、日本語、12 tile、ドラッグ後335 label、保持予算64 MiB。診断APIから60回の移動を約1.05秒で配送し、カメラの往復を確認した。OSのマウスは操作していない。入力頻度と完成frame数は別である。

ドラッグはCPUスタック・割当サンプリングと工程イベントで計測した。構築後の静止は別の5秒間を工程イベントとGCイベントだけで計測した。どちらもイベント欠落0。以下は呼出しごとの経過時間であり、GC停止やawaitを含み得る。特に提出・完了待ちはCPUの実計算時間ではない。

| 処理 | 静止平均 ms | ドラッグ平均 ms |
| --- | ---: | ---: |
| UI保持シーン更新・地図と文字の再記録 | 0.03 | 28.20 |
| 参照をhost描画先へ配置 | 0.14 | 0.18 |
| fill renderer準備全体 | 20.24 | 25.15 |
| 上記の面の形状・bounds | 0.88 | 2.23 |
| 上記の候補・行タスク生成 | 9.05 | 10.39 |
| 上記の道路等の共通準備 | 3.23 | 3.42 |
| 上記のbuffer準備 | 0.23 | 0.36 |
| GPU命令の記録 | 7.01 | 7.51 |
| 提出・GPU完了待ち | 19.83 | 21.47 |

準備全体とその内訳を加算しない。内訳に含まれない約6.85／8.75 msには命令走査・射影・clipとバッチの組立てがある。frame wallは静止94完成frameで平均52.76 ms、ドラッグ11完成frameで88.39 msだった。短い計測であり、長時間のFPSや実GPUのtimestampとは扱わない。

スタックでは`MapSession.RecordLabels`、`OutlineBounds`、`PlacementBounds`が目立った。沿線文字の配置・衝突判定でglyphの輪郭boundsを再走査する処理が残る。また`FillMethodRenderer2D.PrepareAsync`と`FlushScanlineBatch`では行ごとの候補・taskをListへ詰め直している。辺の保持だけではこのframe用の作業は消えない。

ドラッグ約1.05秒の全thread合計の推定割当は696 MB。そのうち`PrepareAsync`が194 MB、`FlushScanlineBatch`が132 MB、`RecountDrawingContents`が102 MBだった。最後の処理はcacheの追加・追い出しで共有ownerの全体再集計をする。実GC停止は9回・合計94 ms・最大16.03 ms。サンプラーによるGC以外のruntime停止はこの値から除外した。

静止中はUI保持シーン更新が0.03 msまで下がっている一方、preview入力の変更判定は95回すべてtrueで、renderer準備が毎回実行されていた。再利用がこの境界で途切れる原因の特定が必要である。改善候補は、この再準備抑止、glyph boundsの保持、行taskと一時コンテナの再利用、CPU所有量の差分集計となる。

生データは作業用artifactの`maps-live-profile/scanline-cpu-live.nettrace`、`scanline-cpu-drag.json`、`scanline-cpu-settled.json`、`scanline-cpu-input.json`に保存した。sampleの`Lumyte-Maps-Fill-Preview`を購読すると工程内訳を採取できる。解析toolの第3引数に`drag`などの入力phase名を渡すと、その完結区間だけを集計する。購読していない通常実行ではJSONイベントを生成しない。

## CPU準備の改善後（2026-12-06）

文字boundsと候補・道路長の保持、衝突grid、共有ownerの差分集計、行taskの中間コピー削減、frame用scratchの再利用を実装した。標準Buttonが毎回内容参照を変えていたため、静止時も地図全体の準備が無効になっていた。背景slotのない標準Buttonは既存の子の保持経路を利用する。空のscene entryだけの内容更新も、実際の描画内容が変わらなければ全体再準備にしない。

さらにMapsは、原命令列とPathが予算に収まれば、予算や解析上限を超える任意の派生解析だけをhostへ回す。全tile passを直接記録へ戻す回数を減らし、パン中の大きなPathの作り直しを避ける。原入力の予算・取消・描画上限・精度の検査は維持し、汎用compilerの既定動作は従来どおり厳密な一括成功・失敗とする。

同じDesktop設定と診断入力で再計測した。1536×1152、12 tile、Dense、347 label。名前catalogの先着4,096件の到着順が異なるため、前節の335 labelとの厳密な同一入力A/Bではない。以下は改善前の参考値と今回の実測値を併記し、変更単独の速度向上率とは扱わない。正しさは固定入力の直接記録と比較したテストで確認する。

| 処理 | 改善前ドラッグ ms | 改善後ドラッグ ms | 改善後静止 ms |
| --- | ---: | ---: | ---: |
| UI保持シーン更新・地図と文字の再記録 | 28.20 | 4.96 | 0.013 |
| fill renderer準備全体 | 25.15 | 14.87 | <0.001 |
| 上記の面の形状・bounds | 2.23 | 1.00 | 0 |
| 上記の候補・行タスク生成 | 10.39 | 3.98 | 0 |
| 上記の道路等の共通準備 | 3.42 | 3.15 | 0 |
| 上記のbuffer準備 | 0.36 | 0.35 | 0 |
| GPU命令の記録 | 7.51 | 8.39 | 5.15 |
| 提出・GPU完了待ち | 21.47 | 13.09 | 13.23 |
| アプリ全体のframe wall | 88.39 | 45.64 | 22.40 |

ドラッグのfill値は変更あり20回の平均。区間内には変更なし2回も含まれ、アプリの完成frameは21回、約1.00秒の入力移動は60回だった。UI再記録は22回、中央値3.75 ms、p95 4.38 ms、最大31.56 msであり、平均にはGC停止を含み得る。frame wallは中央値39.40 ms、p95 68.65 ms。工程は並列実行やframe境界をまたぐため、表を単純加算しない。提出・完了待ちをCPU実計算やGPU timestampと解釈しない。

別の約5秒の静止計測では222完成frame、fill変更あり0/222回、行taskと形状の準備も0回だった。描画自体は毎frame実行する。frame wallは中央値22.24 ms、p95 24.21 msで、静止時も60fpsには未達。次の対象は共通描画のleaf解決・型別命令列、GPU命令の記録・binding、移動時の行taskの部分更新である。

ドラッグ区間の全thread推定割当は191.68 MB。中間計測では最大だった`MapSession.BuildPath`の80.47 MBは、最終計測の割当サンプルには現れなかった。これは割当0の証明ではない。最終計測の最大callerは`DrawingCommandPlacement2D.Resolve`の38.67 MBで、続いて`DrawList2D`構築17.45 MB、`WgpuRenderEncoder.PrepareDraw`14.81 MB、binding構築13.43 MB。工程別の割当と区間長・frame数を区別し、保持量と混同しない。実GC停止はドラッグ3回・68.81 ms・最大27.03 ms、静止15回・15.50 msだった。静止計測では割当サンプリングを有効にしていない。

`MapSession.Record`だけを32回ずつ測るwarm診断では、静止平均2.42 ms・0.959 MB/回、パン2.24 ms・0.950 MB/回、ズーム2.51 ms・0.959 MB/回だった。この診断はCPU記録だけでGPU準備とframe時間を含まない。最終表示は保持109件、推定67,100,432 bytes（64 MiB以内）、構築中0件。保持できない文字の原入力には直接記録を続け、最後の容量不足は診断履歴として残る。

Drawing2D CPUテスト523件、Maps CPU/GPUテスト116件と追加の大きなPath共有ケース、UIテスト506件、保持描画のhostedテスト11件が合格した。固定入力でのラベル配置・衝突の独立参照、解析を遅延した曲線のGPU画素、非batch走査線・atlas再利用、標準Buttonと背景slotの順序を含む。sample Release buildは警告・エラー0。

最終生データは作業用artifactの`maps-live-profile/cpu-deferred-live.nettrace`、`cpu-deferred-drag.json`、`cpu-deferred-settled.json`、`cpu-deferred-warm.json`、`cpu-deferred-input.json`、`cpu-deferred-live.png`。中間計測は`cpu-plan-*`に保存した。スタック解析はdomainの名前空間で始まるcallerを抽出し、`System.List<Lumyte...>`をdomain関数として誤集計しない。

## 道路配置・binding準備と行ブロックの実験（2026-12-06）

道路・haloの同一形状のstroke列では、全regionを保持している場合に参照配置を直接受け取り、変換済みcommand・正規化style・型別DrawListの生成を省く。Path、幅、cap/join、線形変換の一致を全件確認してから状態bufferだけ更新する。不変な資源tableの登録snapshotとremapもwgpu側で再利用する。Write・有効なRelease・Disposeでは無効化し、記録済みsnapshotとroot引数の値は変更しない。native bind groupとroot用bufferの構築は残る。

行ブロック方式も実装して比較した。32行ごとの局所taskを保持し、frameは可視な候補数classの範囲とshape番号・移動量を送る。GPUはworkgroupの一つのlaneで範囲を検索してtaskを共有し、従来の被覆処理へ渡す。短い形状の構築・保持費用が増えたため、適用を64行以上へ絞った。候補上限・座標・容量を超える場合は正確な既存の行経路へ戻す。

### 行ブロックの同一入力比較と採否

CPU計測とGPU timestamp計測は別processで行い、それぞれ一度採取した18個のDrawListを4runで共有した。保持なし→あり→あり→なしの順で、1runにつき静止6・パン6・ズーム6frameを測る。道路配置とbinding準備の変更は全runで有効とし、行ブロックの有無だけを変えた。1536×1152、Dense。CPU比較は335 label、GPU比較は347 labelであり、この二つのprocess間では同一入力としない。

| CPU比較の区間平均 | 行ブロックなし（2runの範囲） | 行ブロックあり（2runの範囲） |
| --- | ---: | ---: |
| 静止 frame ms | 19.71–24.07 | 20.87–23.92 |
| パン frame ms | 71.76–91.95 | 65.56–67.96 |
| ズーム frame ms | 165.83–174.73 | 173.48–176.12 |
| パン upload MB/frame | 5.80 | 4.94 |

パン全体にはcacheの再構築と長いframeが含まれる。区間内の中央4frameだけを見ると、frame平均は29.66–35.57→31.33–32.06 ms、準備は9.63–10.37→9.29–10.82 ms、候補・行taskは2.29–2.66→2.08–2.61 msだった。同じ中央4frameのuploadは2.797→1.702 MB/frame、約39%減。中央4frameを区間全体の結果の代わりに扱わない。CPU時間とframeの安定した改善を示す結果ではない。

| GPU pass合計の区間平均 ms | 行ブロックなし | 行ブロックあり |
| --- | ---: | ---: |
| 静止 | 10.60–10.84 | 11.84–11.86 |
| パン | 11.01–11.50 | 11.54–14.97 |
| ズーム | 8.76–9.53 | 6.97–8.41 |

静止では約1 msの追加費用があり、パンも改善していない。ズームのrun差を含めて、GPU全体の高速化とは判断しない。最初の全形状を対象にした方式、各laneが範囲を検索する方式も測ったが、保持量と追加のGPU費用を解消する結果にはならなかった。したがって行ブロック保持は通常起動では無効とし、比較用に残す。行taskの部分更新そのものを採用済みの高速化とは報告しない。

CPU比較16件・GPU比較16件の画素検査はすべて従来の1/16 sample許容値以内だった。別途、固定した曲線の小数パンでは行ブロックあり／なしのGPU全画素一致、atlas rolloverと非batch経路、保守的候補が多すぎる場合の正確な候補へのfallbackも検証した。

生データは`scanline-row-plan-adaptive-cpu-ab/results.json`、`scanline-row-plan-adaptive-gpu-ab/results.json`と各GPU JSONL。初期方式の記録は`scanline-row-plan-ab`、`scanline-row-plan-gpu-ab`、`scanline-row-plan-final-gpu-ab`に残した。`LUMYTE_SCANLINE_ROW_PLAN_COMPARE=1`で再現できる。

### 採用した変更の最終ライブ計測

行ブロックを無効に戻し、道路の参照配置・binding対応表・配置用scratchリストの再利用を有効にした通常設定を測った。1536×1152、Dense、12 tile、317 label、GpuScanline fill/textとGpuPatches stroke。診断APIから60回の移動を約1秒で配送し、24完成frameを得た。前回の347 labelと今回の317 labelはcatalog到着順が違うため、次の数値を厳密な同一入力A/Bや変更単独の改善率とは扱わない。

| 処理の平均 ms | 前回ライブ（参考） | 最終ドラッグ | 最終静止 |
| --- | ---: | ---: | ---: |
| UI保持シーン更新・地図と文字の再記録 | 4.96 | 4.25 | 0.014 |
| fill renderer準備全体 | 14.87 | 12.94 | <0.001 |
| 上記の面の形状・bounds | 1.00 | 1.00 | 0 |
| 上記の候補・行task | 3.98 | 3.46 | 0 |
| 上記の共通描画 | 3.15 | 3.14 | 0 |
| 上記のbuffer準備 | 0.35 | 0.19 | 0 |
| GPU命令の記録 | 8.39 | 5.68 | 4.95 |
| 提出・GPU完了待ち | 13.09 | 13.09 | 13.08 |
| アプリ全体のframe wall | 45.64 | 40.31 | 22.41 |

ドラッグのfill値は変更あり23回、UI更新は25回、frame wallは区間内で完結した24frameの平均。frame wallの中央値38.31 ms、p95 56.07 ms。各変更frameで14,848 strokeの配置を直接更新し、行ブロックのhit/buildはともに0だった。静止計測は別の約5秒、222完成frame、fill変更0/223回。静止時の再準備削減は維持したが、静止とドラッグの双方で60fpsには届いていない。提出・完了待ちはCPU実計算時間や実GPU timestampではない。

全threadのドラッグ区間推定割当は123.79 MB、実GC停止2回・合計13.61 ms・最大13.56 ms。前回は191.68 MB・21完成frameだった。最終計測の上位callerは`WgpuRenderEncoder.PrepareDraw`15.68 MB、`WgpuShaderBinding`14.71 MB、`MapSession.RecordLabels`10.77 MB。以前大きかったcommand解決とDrawList生成は上位から外れたが、割当0を保証しない。静止のGC停止は12回・11.64 msで、静止では割当サンプリングを有効にしていない。

途中の計測では配置用Listを毎回作り、値型placementの大きな配列が割当の上位になったため、その容量も再利用した。行ブロックありの中間ライブ結果は`cpu-row-plan-*`に残す。転送削減だけを成果として採用せず、GPU費用を含む測定で既定の有効化を見送った。

Maps CPU/GPUテスト118件、wgpu資源remapの置換・Release・Disposeと旧snapshotの不変性、read/write登録、unmanaged rootを確認するnativeテスト3件が合格した。変更後のGPU比較では曲線・小数移動、幅・色・clip変更、元のDrawListへの復帰、失敗後の再描画、非batchとatlasの再利用を確認する。比較用stroke rendererの既存の非等方変換によるpaint変換の未対応は維持し、両経路が同じ拒否になることも確認した。Release buildは警告・エラー0。

最終生データは`maps-live-profile/cpu-placement-final-live.nettrace`、`cpu-placement-final-drag.json`、`cpu-placement-final-settled.json`、`cpu-placement-final-warm.json`、`cpu-placement-final-input.json`、`cpu-placement-final-live.png`。イベント欠落はいずれも0。表示は12/12 tile、保持113件、推定67,091,680 bytes、構築中0件を確認した。

残る対象はnative bind group・root引数buffer・pipeline選択時の割当と記録費用、移動時の候補生成、CPUとGPUの提出同期である。frameを重ねるための領域と完了確認を用意せずにwaitだけ外す変更は行っていない。

独自Direct3D12 backendを同じ地図命令列で測った結果と、測定前に必要だったdescriptor heap枯渇の修正は[Direct3D12の測定記録](drawing2d-direct3d12-map.md)を参照。通常Desktopのbackend切替を含む測定ではない。

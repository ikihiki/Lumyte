# 16バイト量子化MTSDFキー版の再トレース

2026-12-12、commit `94866511`を再計測した。Direct3D12、RTX 4080 SUPER、1536×1020、Dense、Meiryo、MTSDF、GPU走査線。静止600 frame、パン・反復パン各60 frame。全1,219 frame、event loss 0、sample間隔中央値1.995 ms。

前回と同じdotnet-sampled-thread-time・gc-verbose・Map/RenderGraphイベントを採取した。確保元stack診断プロバイダーは無効。GPUはwhole-command-buffer timestampで、presentationを含めない。マップを操作する診断経路がpan/zoomを注入し、マウス操作は使用していない。

## 前回との比較

前回は`23378050`の量子化前で、双方329 labelsで、静止・パン・反復パンのtile ready数・要求数・label数・可視node数の系列は一致した。別processで同じ手順を実行しており、非同期生成やtile準備の進行時刻は揃えていない。warmupも前回228 frame、今回246 frameである。値の差を量子化だけの厳密な改善率とは扱わない。

| 区間 | frame p50: 前回→今回 | 記録完了p50: 前回→今回 | GPU p50: 前回→今回 |
| --- | ---: | ---: | ---: |
| 静止 | 2.95→2.84 ms | 1.25→1.22 ms | 0.038→0.042 ms |
| パン | 95.62→94.09 ms | 23.61→24.90 ms | 45.09→43.03 ms |
| 反復パン | 46.83→47.80 ms | 10.86→11.45 ms | 16.58→16.42 ms |

全体として動作中の速度はほぼ変わらず、60fpsは未達だった。反復パンのframe p95は64.67 ms、記録完了p95は22.49 ms、GPU p95は19.86 ms。

## 反復パンの内訳

| 区間 | 平均/frame |
| --- | ---: |
| Renderer開始前 | 18.49 ms |
| うちMap更新 | 18.14 ms |
| 2D宣言・準備 | 6.10 ms |
| Graph compile | 0.47 ms |
| 資源準備＋命令記録 | 7.20 ms |
| 記録後の提出・GPU完了待ち | 17.53 ms |
| frame全体 | 49.97 ms |

Map更新はRenderer前の内数。GPU実行平均16.52 msは完了待ちの内数で、別に足さない。EnsureAllocationは資源準備・記録の内数で0.092 ms/frameだった。

関数sample換算では、Mapの`ValidateRecordingBudget`が約7.42 ms/frame、その内側の`ComputeRecordingCost`が6.78 ms、`RecordLabels`が6.68 ms、その内側の`LabelCandidates`が3.46 ms。DirectX12の`PrepareDraw`が2.63 ms、その内側の`ValidateResources`が1.16 msだった。親子は重複するため合算しない。これらはthread-time sampleの滞在相当値で、正確な稼働CPU時間ではない。

## MTSDF生成と割当

| 指標 | 前回 | 今回 |
| --- | ---: | ---: |
| 静止開始時の生成完了数 | 213 | 203 |
| 反復パンの生成完了数 | 357→363（+6） | 337→348（+11） |
| 反復パン終了時のpending | 2 | 2 |
| 全手順終了時の生成完了数 | 369 | 353 |
| 全手順終了時のpending | 0 | 0 |
| 反復パンのmanaged割当 | 23.32 MiB/frame | 35.83 MiB/frame |
| うちMTSDF worker | 9.42 MiB/frame | 21.26 MiB/frame |
| 反復パンのGC停止 | 1.87 ms/frame | 2.35 ms/frame |

総生成数は減ったが、反復パン中の生成はなくならなかった。表の生成数は完了数で、要求発行数ではない。区間境界をまたぐworkerの進行も違うため、+6と+11だけでcache miss率や退行を断定しない。

コード上で残る経路として、`TextDrawingContext2D.Resolve`は同時生成上限2件に達すると未登録要求を待ち行列に保持せず、その場ではpathへ回す。初回パン中に受付されなかった範囲が、再訪時に初めて生成される可能性がある。新しく表示されるUnicode範囲や異なる生成条件でもjobは必要になる。今回のtraceには個々のkeyや受付しなかった理由のイベントがないため、11件の内訳は未確定である。

描画側のmanaged割当は9.25 MiB/frame、Map stackは2.54 MiB/frame、その他・未分類は2.78 MiB/frame。DirectX12の共有packet描画におけるpipeline検索文字列だけでも2.66 MiB/frameが残った。量子化はこの描画ごとの文字列生成や、Mapの予算再計算・ラベル候補処理を変更していない。

今回の追加は計測結果だけで、描画実装は変更していない。次の調査で生成を分類するには、keyと要求受付・延期のイベントを記録する必要がある。GPUのpass別内訳も現在の全体timestampからは分離できない。

[集計データ](data/text-quantized-key-trace-20261212/summary.json)に比較値と主要stackを保存した。生trace、全解析、GPU timestamp、frame結果は`artifacts/map-quantized-mtsdf-trace-20261212`にあり、Gitには含めない。

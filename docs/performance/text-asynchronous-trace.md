# 非同期Text準備後の関数トレース

## 取得条件

commit `8940d242`を、RTX 4080 SUPER、Direct3D12、GPU走査線、MTSDF、Meiryo、Dense、1536×1020 offscreenで測定した。dotnet-traceの`dotnet-sampled-thread-time`・`gc-verbose`とMap/RenderGraphイベントを採取し、診断APIからpan・zoomを注入した。確保理由stack専用providerは無効。実装コードは変更していない。

全1,385 frame、イベント欠落0、観測sample間隔中央値1.995ms。warmupは412 frameで208範囲の準備が完了し、静止・復帰時は328 labelだった。前回の非trace測定は329 label・203範囲で、生成の進行も違うため、数値の差を非同期化による改善率や悪化率と断定しない。

## フレーム時間

数値は中央値。命令記録完了はRenderer開始からGPU命令の準備が終わるまで。GPUはwhole-command-buffer timestampをframeの直前完了時刻へ対応させた概算で、pass別内訳とpresentationは含めない。

| 区間 | frame数 | Frame | 命令記録完了 | GPU概算 |
| --- | ---: | ---: | ---: | ---: |
| 静止 | 600 | 3.476ms | 1.406ms | 0.173ms |
| Pan | 60 | 54.084ms | 17.945ms | 12.167ms |
| 大移動 | 60 | 129.882ms | 57.885ms | 54.024ms |
| 復帰 | 60 | 4.547ms | 1.843ms | 0.066ms |
| 再Pan | 60 | 80.452ms | 12.853ms | 41.797ms |
| Zoom停止後 | 60 | 2.830ms | 1.085ms | 0.128ms |

静止frameのp95は6.063msで60fps予算内だった。Pan・再Panは未達である。非同期化によって準備を待たずに表示できても、CPU workerの割り当て・GCや既存のMap更新・GPU負荷は残る。

## 再Panの壁時計内訳

| 区間 | 平均/frame |
| --- | ---: |
| Renderer開始前 | 22.544ms |
| うちMap更新 | 20.889ms |
| うちTextの結果回収・転送 | 1.587ms |
| 2D宣言・準備 | 5.520ms |
| Graph compile | 0.363ms |
| 資源準備＋命令記録 | 7.611ms |
| 記録後の提出・GPU完了待ち | 44.356ms |
| Frame全体 | 80.677ms |

Map更新とText進行はRenderer開始前の内数。GPU実行を完了待ちへ別途加算しない。EnsureAllocationは記録内の平均0.009ms/frameで、現在の主な負荷ではない。

## 関数sample

以下は再Pan中のinclusive sample数を観測間隔で時間換算した概算である。親子の呼び出しは重複するため加算できず、厳密な関数壁時計時間やactive CPU時間を示さない。

| 関数 | sample換算/frame | 区間 |
| --- | ---: | --- |
| MapSession.ValidateRecordingBudget | 9.110ms | Renderer外 |
| MapSession.ComputeRecordingCost | 8.279ms | 上記の内側 |
| MapSession.RecordLabels | 7.647ms | Renderer外 |
| MapSession.LabelCandidates | 3.890ms | 上記の内側 |
| MapSession.UpdateSceneLabel | 0.299ms | Renderer外 |
| Direct3D12RenderEncoder.PrepareDraw | 3.225ms | Renderer内 |
| Direct3D12ShaderBinding.ValidateResources | 1.496ms | 上記の内側 |

DistanceFieldGenerator2D.GenerateはRenderer実行中の時間帯に80.299ms/frame、その他の時間帯に38.869ms/frame分のsampleがあった。別のworkerが並行して動くため、この合計はframeの壁時計時間を超えうる。Rendererから生成を同期呼び出ししているという意味ではない。

## 生成と割り当て

再Pan開始時はMTSDF生成完了324範囲・pending36、終了時は完了360範囲・pending0だった。可視labelの準備待ちは再Pan全frameで0。前回の非trace測定とは異なり、このrunでは大移動後の未処理要求が再Pan中にも残っていた。完了数の増加は残キューの消化と整合するが、keyごとの要求イベントを採っていないため、同じkeyの再生成をこのcounterだけで判定しない。

| 割り当て元 | 推定MiB/frame |
| --- | ---: |
| MTSDF worker | 81.672 |
| 描画側 | 8.653 |
| Map更新 | 2.458 |
| その他・未分類 | 2.855 |
| 合計 | 95.638 |

再PanのGC停止は平均3.060ms/frame。MTSDF workerの主な割り当てはPerpendicularDistanceSelectorBaseが28.615MiB/frame、Single配列13.310MiB、Double配列11.320MiB、MultiDistanceSelectorが8.316MiBだった。輪郭範囲取得に伴うParley AddFontのByte配列も2.269MiB/frameある。

描画側ではDirect3D12GraphicsPipeline.Resolveのpipeline検索文字列が2.983MiB/frame。Scene配置配列もScene.Borrow由来0.867MiB/frame、DrawingComponentSceneState2D.Append由来0.789MiB/frameが残っている。値はAllocationTickによる推定で、全オブジェクトを逐一計測した値ではない。

## 次に調べる箇所

- MTSDF生成のselector・一時配列と、範囲取得時のfontコピーの再利用。
- Mapの記録予算とlabel候補の再計算を減らすcache。
- Direct3D12のdrawごとのpipeline検索文字列と資源検証。
- GPU pass別timestamp。全体timerだけでは約42msの内部を分離できない。

[集計データ](data/text-asynchronous-trace-20261212/summary.json)にフレーム値、関数sample、割り当てstackを保存した。生trace・全解析・frame結果・GPU timestampは`C:/src/Lumyte/artifacts/map-async-text-trace-20261212`にあり、Gitには含めない。生traceは`map-mtsdf.nettrace`、全解析は`analysis.json`である。

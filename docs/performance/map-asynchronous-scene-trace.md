# Map解析非同期化後の関数トレース

commit `b908f01d84a9bab421c242fb5e41d1da14c925f9`のMapサンプルをdotnet-traceで採取した。実装は変更していない。Map解析は別workerで実行され、所有スレッドにはScene snapshot作成、描画側には2D命令の準備とDirect3D12のdraw準備が残っている。最も長い再パンのframeでは提出・GPU完了待ちが大きかった。

## 採取・解析条件

RTX 4080 SUPER、Direct3D12、GPU走査線、MTSDF、Dense、Meiryo、1536×1020 offscreen、画面タイル分割なし。診断APIからpan・zoomを注入し、マウスは操作していない。dotnet-trace 10.0.750501で`dotnet-sampled-thread-time,gc-verbose`とMap／RenderGraphのEventSourceを取得した。bufferは1,024MiB、GPUはwhole-command-buffer timestampのみ。詳細な確保理由stack専用provider、Nsight、GPU scope計測は併用していない。

全1,339 frame、23 thread、イベント欠落0、未完了frame／stage marker 0、観測sample間隔中央値1.995ms。GPUのgraphics-session記録も1,339件で、frame順と完了timestampを一対一で照合した。欠測、重複対応、frame外のGPU記録は0。Text転送などの補助GPU記録351件は分離した。

関数のsampleはcall stackでMap worker、MTSDF worker、Map所有側、Scene snapshot、描画へ分類した。単にRenderBegin–RenderEndの時間帯へ入った別workerのsampleを、描画スレッドの時間とはみなさない。共有poolの同じOS threadは、別の時刻にMap・Text・描画を実行することがある。

## フレーム時間

値はms、`frames/results.json`の経過時間。Map欄は`map.Advance()`、`drawing.Update()`、**`drawing.Scene.Borrow()`を含む**。tupleの最初の要素としてBorrowが評価された後にStopwatchを読むため、純粋なMap Updateだけの時間ではない。以前の非traceレポートの区間説明もこの定義へ訂正した。

| 区間 | frame数 | Frame p50/p95 | Map更新＋snapshot p50/p95 | Renderer＋待ち p50/p95 | GPU p50/p95 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 静止 | 600 | 3.535 / 5.488 | 0.569 / 0.802 | 2.857 / 4.756 | 0.173 / 0.174 |
| 再パン | 60 | 49.980 / 69.464 | 3.609 / 6.876 | 45.615 / 65.652 | 25.884 / 50.572 |
| ズーム中 | 12 | 60.885 / 68.667 | 3.494 / 5.774 | 54.693 / 64.308 | 25.101 / 26.509 |

静止は60fps予算内、再パンは未達。前の非trace runは329 labels、今回の静止・最終状態は320 labelsで、非同期資産の進み方と計測負荷も異なる。前回との速度増減をこの差から主張しない。presentationは含まない。

## 再パンの壁時計内訳

EventSourceのframe markerを使い、子stageを親から引いて二重計上を避けた。FrameEndは結果の保存処理より後なので、上の`results.json`とはframeあたり約0.1–0.3msの差がある。

| 区間 | 平均ms/frame |
| --- | ---: |
| Renderer前：Text進行・Map更新・snapshot等 | 4.779 |
| 2D宣言・準備 | 6.076 |
| Graph compile | 0.360 |
| 資源準備・GPU命令記録 | 9.582 |
| 記録後の提出・GPU完了待ち | 31.139 |
| その他の管理・marker間 | 0.244 |
| 合計 | 52.180 |

Renderer前の内数は、Map更新＋snapshotが平均3.897ms、Text進行が0.809ms。記録の内側のEnsureAllocationは平均0.012msで、小さい。GPU実行は平均28.685msで提出・完了待ちの内数であり、別に足さない。

最遅frameの確認：

| 再パンindex | EventSource Frame | 提出・完了待ち | GPU | GC停止との重なり |
| --- | ---: | ---: | ---: | ---: |
| 4 | 81.960ms | 56.180ms | 52.653ms | 3.725ms |
| 2 | 78.867ms | 53.959ms | 51.432ms | 5.254ms |
| 3 | 69.679ms | 53.840ms | 51.664ms | 0ms |

GC停止がないframeも約70msで、今回の長いframeをGCだけでは説明できない。GPU shader内の内訳はこのwhole-buffer timerとCPU traceでは分離していない。

## 関数sampleと実行場所

以下は再パン中のinclusive sample数×観測間隔÷frame数であり、厳密な関数壁時計時間やactive CPU時間ではない。親子の値を加算しない。

| 関数／処理 | sample換算ms/frame | 実行場所 |
| --- | ---: | --- |
| MapDrawingScene2D.Update | 0.898 | 所有スレッド |
| DrawingScene2D.Borrow | 2.660 | 所有スレッド |
| うちDrawingScene2D.EnsurePlan | 0.532 | Borrowの内側 |
| MapSession.SceneBuild.ExecuteAsync | 1.962 | Map worker |
| うちBuildSceneLabelPlan／PlaceLabels | 1.962 | 同じworker stack |
| DrawingComponentSceneState2D.Append | 5.785 | 描画側の2D準備 |
| Direct3D12RenderEncoder.PrepareDraw | 3.458 | GPU命令記録 |
| うちDirect3D12ShaderBinding.ValidateResources | 1.662 | PrepareDrawの内側 |

Update／snapshotはOS thread 23480、Map解析はそれとは別の9 worker threadで観測された。再パンではMap準備完了数が36→66、30件のjobが完了。診断counterによるworker実経過時間のp50/p95は3.745/6.277ms/job。1 jobを複数frameにまたがせるため、frame単位のsample換算値と同じ意味ではない。

MTSDF workerのsample換算は93.794ms/frameだった。複数workerが並行するためFrame壁時計を超えうる。描画から同期で93ms待っているという意味ではない。

## 割り当てとGC

AllocationTickによる推定値。各frameの全threadの確保を実行元stackで分類した。全オブジェクトを逐次計測した値ではない。

| 確保元 | 推定MiB/frame |
| --- | ---: |
| MTSDF worker | 53.569 |
| 描画側 | 8.425 |
| 所有側Scene snapshot | 2.328 |
| Map Update | 0.353 |
| Map解析worker | 0.162 |

MTSDF側ではPerpendicularDistanceSelectorBase 19.058MiB、Single配列9.113MiB、Double配列7.228MiB、MultiDistanceSelector 5.764MiB/frameが目立つ。描画側にはDirect3D12GraphicsPipeline.Resolveを確保元とする文字列3.131MiB/frameがある。Resolveの関数時間は今回のsample表から数値化していない。

Scene.Borrowにはentriesの配列だけでなく、ImageResourceRegistry2D／DrawingPacketStore2Dのretainに伴う参照graphの探索と列挙の確保も含まれる。再利用の検討対象はflattenした配置一覧と、参照する画像・packetの寿命情報である。

GC停止との重なりは平均3.438ms/frame、うちRenderer区間が3.049ms/frame。これも壁時計の内数であり加算しない。sample確保元と後続GCの因果を一つのframeに対応させてはいない。

可視文字のPendingTextLabelsは再パン全60 frameで0だった一方、MTSDFのPendingBlocksは33→16、Generationsは312→329。開始時の未完了要求を背景で消化していることと整合する。key別の要求eventは取得していないので、これだけで同じkeyの再生成とは判定しない。

## 結果と保存物

Map解析の別スレッド化を確認した。所有側に残るScene snapshot、2D Append、Direct3D12のdraw準備、MTSDF生成の一時領域は引き続き改善候補。大きいframeではGPU実行時間も支配的であり、CPU側だけで60fpsに到達したとはいえない。

zoom-settledは全60 frameでMap公開済み、Map・可視文字・glyphのpendingすべて0。最終復帰も320 labels、Ready/Desired 12/12、全pending 0、Map準備エラーなし。コード変更はなく、解析の整合性検査を実施した。

[集計JSON](data/map-asynchronous-scene-trace-20261212/summary.json)に設定、DLL hash、CPU/GPUの対応検証、各phase、sample分類、割り当て、GC、遅いframeを保存した。生データはGitに含めず、`C:/src/Lumyte/artifacts/map-async-scene-trace-20261212`へ保存している。

- `map-mtsdf.nettrace`：生trace、142,998,402 byte。
- `map-mtsdf.speedscope.json`：フレームグラフ表示用に変換したsample。
- `analysis.json`：既存analyzerの結果。renderInclusiveは全threadの時間帯分類なので描画threadの時間と誤認しないこと。
- `analysis-roles.json`：実行元stack・thread・frame別の詳細。
- `frame-summary.json`、`analysis-role-summary.json`、`pan-repeat-slow10.json`：照合と集計。
- `capture.ps1`、`capture.json`：採取コマンドと設定。

追加のanalyzerは`C:/src/Lumyte/artifacts/map-thread-trace-analysis`。既存のmaps-scene-traceを複製し、`threads` modeでstack分類・GC重複・排他的stage区間を集計した。ソースhashも集計JSONに保存した。

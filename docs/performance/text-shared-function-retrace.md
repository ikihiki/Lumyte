# 共通GPUページ化後の関数再トレース

2026-12-11、commit `23378050`の実マップをdotnet-traceで再採取した。Direct3D12、RTX 4080 SUPER、1536×1020、Dense、Meiryo、MTSDF、GPU走査線、329 labels。静止600 frame、パン・反復パンは各60 frame。全1,201 frame、event loss 0、観測sample間隔の中央値1.995 ms。

thread-time sampling、gc-verbose、Map frameとRenderGraphのイベントを採取した。作成元stackを記録するAllocationプロバイダーは無効にした。GPU時間は各frame終了直前に完了したgraphics-sessionのwhole-command-buffer timestampを対応付けた。presentationは含めない。

## 区間の時間

| 区間 | frame p50 | 命令記録完了p50 | GPU p50 |
| --- | ---: | ---: | ---: |
| 静止 | 2.95 ms | 1.25 ms | 0.038 ms |
| パン | 95.62 ms | 23.61 ms | 45.09 ms |
| 反復パン | 46.83 ms | 10.86 ms | 16.58 ms |

反復パンの平均を区間で分けると以下になる。p50同士は合算せず、平均を使って対応を示す。

| 区間 | 平均/frame | 意味 |
| --- | ---: | --- |
| Renderer開始前 | 18.51 ms | Map更新18.28 ms、TextのAdvance、UI dispatcher等 |
| 2D宣言・準備 | 4.91 ms | Sceneの部品分け、可視参照列、cache比較など |
| Graph compile | 0.36 ms | 依存・実行順・barrier計画 |
| 資源準備＋命令記録 | 6.89 ms | RenderGraph stage 5。GPU完了待ちを含まない |
| 記録完了後〜Renderer終了 | 17.56 ms | 提出とGPU完了待ち等。GPU実行平均16.45 msを内包 |
| frame全体 | 48.40 ms | frame末尾の統計・lease解放等も含む |

EnsureAllocationはstage 5の内数で平均0.199 ms/frame、呼出し283回/60 frameだった。バッファ確保は現在の中心ではない。記録完了p95は19.68 ms、frame p95は58.93 ms、GPU p95は18.44 ms。動作中の60fpsは未達。

## 時間の大きい関数

以下はsample数×観測sample間隔÷frame数によるthread滞在相当の概算であり、正確な関数の稼働CPU時間ではない。inclusive値は親子で重複するため合算しない。非同期workerの値は複数threadの合計になり、frameの経過時間を超えることがある。

| 対象 | 反復パンの概算/frame | コードで確認した処理 |
| --- | ---: | --- |
| MapSession.ValidateRecordingBudget | 7.88 ms | 各layer・tileの記録量と候補数を確認 |
| その内側のComputeRecordingCost | 7.05 ms | feature・path・segmentを走査。破線の断片数に平方根等を使う |
| MapSession.RecordLabels | 6.38 ms | ラベル候補、配置、衝突判定等 |
| その内側のLabelCandidates.MoveNext | 2.99 ms | 候補列の列挙・準備 |
| DrawingPacketCommandBuffer2Dの描画callback | 3.66 ms | 各page/recordの引数設定とdraw |
| その内側のDirect3D12RenderEncoder.PrepareDraw | 2.83 ms | pipeline解決、資源確認、native state/binding設定 |
| その内側のDirect3D12ShaderBinding.ValidateResources | 1.20 ms | tableの全登録資源の生存確認 |
| DrawingPacketCommandBuffer2D.Append | 2.26 ms | 保存済みpacket検索、可視runと使用streamの参照列 |

Map側では`ValidateRecordingBudget`の条件に`paint.Dash is not null`があり、同じzoomでも破線のcostを毎回計算する。候補数の予算確認を止める必要はなく、tile内容・style・zoomに依存するcostを再利用する余地がある。上の7.05 msすべてを破線だけに帰属する計数は今回行っていない。

DirectX12の画像経路は現状、recordごとに`Bindings.Draw`を呼ぶ。`PrepareDraw`ではtableのsnapshotとbinding自体を再利用しているが、pipelineの解決と全登録資源の生存確認、native state/bindingの設定は各drawで通る。descriptor heap新規作成が支配しているという結果ではない。

GPUの16.45 msは全体値であり、GPU走査線・文字shader・その他passごとの内訳は今回のtimestampでは分離できない。描画回数の削減は候補だが、特定shaderだけがGPU時間の原因だとは断定しない。

## 割当とGC

反復パンのAllocationTickによる推定managed割当は23.32 MiB/frame、GC停止は平均1.87 ms/frame。このうちRendererの時間帯に重なるGC停止は0.80 ms/frame。GPU buffer容量や生存heap量とは異なる。

stackから分類した割当は、MTSDF workerが9.42 MiB/frame、scene-renderが8.47 MiB/frame、Map更新が2.66 MiB/frame、その他・未分類が2.76 MiB/frameだった。Rendererの時間帯にもMTSDF workerが走るため、時間帯だけでRendererの割当と判定しない。解析ツールへ時間帯とstack文脈の両方を追加した。

`Direct3D12GraphicsPipeline.Resolve`→`PrepareDraw`→共有packet描画のstackに属する`System.String`だけで2.55 MiB/frameだった。コードでは、variantのcache hit時も`string key = snapshot.Key + ":" + depthFormat + ":" + string.Join(',', formats)`を各drawで組み立てる。値型keyや解決済みpipelineの保持により削減できる候補である。

Scene entry配列にも、`DrawingComponentSceneState2D.Append`から約0.70 MiB/frame、`DrawingScene2D.EnsurePlan`から約0.87 MiB/frameの割当が見える。可視順の参照列についても配列の再利用余地が残る。

## 反復パンでも残るMTSDF生成

反復パンでは生成済みblock数が357→363、最終pendingが2だった。完全に準備済みの内容だけを動かした条件ではない。新しい範囲の生成が裏で続き、MSDF処理の一時object・配列とGCの負荷が重なる。

MTSDF workerの`DistanceFieldGenerator2D.Generate`は反復パンのRenderer時間帯で約8.58 ms/frame、Renderer外で約3.66 ms/frameのsample換算だった。これは描画threadの直列準備時間ではない。panでは生成block数213→269で、worker負荷がさらに大きい。

範囲輪郭の`ParleyUnicodeGlyphSource2D.LoadRange`は未取得範囲ごとに一時engineを作り、fontを登録する。反復パンでも`AddFont`由来のbyte配列が約1.06 MiB/frame見える。Unicode範囲という単位を維持したまま、font/engineの共有と距離場生成の一時領域再利用を検討できる。

## 改善の優先順位

1. Mapの記録量・破線costの再利用と、ラベル候補・衝突計算の更新範囲を縮める。
2. DirectX12の各drawで作る文字列keyと、変更していない描画状態の再解決を減らす。
3. 共通pageの参照列の配列再利用と、painter順を保つdraw結合を検討する。
4. MTSDFの範囲生成でfont登録と一時割当を共有する。GPU側はpass別timestampを追加して内訳を測る。

今回は再トレースと解析ツール・報告の追加だけで、描画アルゴリズムは変更していない。[集計データ](data/text-shared-function-retrace-20261211/summary.json)に数値と主要stackを保存した。生traceは`artifacts/map-shared-function-retrace-20261211`に保存し、Gitには含めない。

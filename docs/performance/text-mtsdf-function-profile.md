# MTSDF描画のdotnet-trace関数プロファイル

2026-12-11、PR #225の`73ae336f`にsampleのEventSource markerだけを追加して採取した。描画アルゴリズムやcacheの挙動は変更していない。

以前の「描画準備が重い」という集計を分解した結果、batch結合そのものより、GPU資源の解決・確保、2Dからのtemplate構築、graphのbarrier計画、draw前の資源検証を優先して調べる根拠が得られた。最適化の効果はこの採取では検証していない。

## 条件と計測方法

RTX 4080 SUPER、Direct3D12、Release、1536×1020、PixelScale=1.5、Dense、Meiryo TTC。地図全体を描くMtsdf単独実行。sample診断がpan/away/return/zoomを注入し、マウスは操作していない。

使用したdotnet-traceは`10.0.750501`。`dotnet-sampled-thread-time,gc-verbose`と、sampleのframe marker、RenderGraphのControl/Stagesイベントを収集した。正常完了2293 frame、Managedサンプル57114件、event loss=0。静止は1800 frame、panとpan-repeatは各60 frame。GPU timestampとframeの件数も一致した。

サンプルで観測した同一threadの間隔中央値は約1.995msだった。これを件数へ掛けた値は概算のthread滞在相当時間であり、稼働CPU時間や正確な関数所要時間ではない。Managedとして記録されたGC poll・lock待ちもあり、ExternalはNative実行と待機を区別できない。子関数を含むinclusiveの行は重複する。

profilingのオーバーヘッドがあるため、以前の無採取benchmarkと絶対時間を直接比較しない。名前catalogや採用label数も独立した実行間では一致を保証しない。

## GPU待ちを除いた変換区間

Renderer開始から、RenderGraph stage 5が命令記録完了を通知する時点までを実測した。submitとGPU完了待ちは含めない。Session前処理、前frameの資源退役、2D命令変換、graph compile、buffer準備、GPU命令記録と、その間のGC等による停止を含む経過時間である。

| 区間 | frame数 | 平均ms/frame | p50 ms | p95 ms |
| --- | ---: | ---: | ---: | ---: |
| 静止 | 1800 | 1.49 | 1.44 | 1.82 |
| pan | 60 | 145.83 | 139.61 | 218.23 |
| pan-repeat | 60 | 191.42 | 196.92 | 245.60 |

段階別の平均は次のとおり。内側の項目は親へ含まれるので加算しない。

| 段階 | 静止 ms/frame | pan ms/frame | pan-repeat ms/frame |
| --- | ---: | ---: | ---: |
| Renderer開始→graph compile開始：2D変換・template構築等 | 0.91 | 54.12 | 65.74 |
| graph compile全体（stage 1） | 0.03 | 16.02 | 14.98 |
| └ barrier等のplan（stage 4） | 0.01 | 15.27 | 14.09 |
| 資源準備＋命令記録（stage 5） | 0.54 | 75.67 | 110.69 |
| └ EnsureAllocation（stage 6の合計/frame） | 0.006 | 38.66 | 72.24 |

再panではEnsureAllocationが25913区間、平均約432回/frameだった。これは新規作成・再利用を含む資源解決回数であり、新規GPU buffer数ではない。

## 関数別サンプル

再panのRender区間に絞ったManagedサンプル。換算値は`サンプル数 × 1.995ms ÷ 60 frame`で、子呼出しを含む。JITや停止の影響があるため小数点以下は精密な測定精度を意味しない。

| 関数 | inclusiveサンプル | 滞在相当ms/frame | 処理 |
| --- | ---: | ---: | --- |
| GraphicsPipelineTemplateBuilder.SubPipeline | 578 | 19.2 | typed stageとsubpipelineの構成 |
| GraphicsPipelineBuilder.Compile | 425 | 14.1 | graphの依存・順序・barrier計画 |
| Direct3D12RenderEncoder.PrepareDraw | 353 | 11.7 | draw前のbinding準備・検証 |
| DrawingRecordCompiler2D.Compile | 328 | 10.9 | 2D命令からdraw record、paint、clip等を生成 |
| Direct3D12Device.CreateBuffer | 318 | 10.6 | buffer作成経路のManaged部分 |
| Direct3D12ShaderBinding.ValidateResources | 270 | 9.0 | binding登録資源の生存確認 |
| CompiledGraphicsPipeline.FollowingReaderScope | 148 | 4.9 | 後続passを走査してreader scopeを計算 |
| ArgumentTablePlan.Materialize | 141 | 4.7 | 論理参照からbindingを具体化 |
| DrawingPacketSceneState2D.PrepareBatch | 39 | 1.3 | batchの再利用判定・再構築 |

`FollowingReaderScope`はSelfも148サンプルであり、後続pass走査そのものが現れている。`CreateBuffer`はSelfが314サンプル。ただしNative側はこの表に含まない。CreateBuffer直近のExternalが1773サンプル、約59ms/frame相当あり、資源確保経路のNative処理または待機が大きい。これをCPU計算時間とは断定しない。

Selfの上位にはGC poll=1224サンプル、Monitor.Enter_Slowpath=878サンプルもあった。これらを通常の関数計算時間として合算してはいけない。

## managed割り当てとGC

全threadのframe区間内に発生したAllocationTickと、GC停止イベントから集計した。MTSDF生成worker、Map更新、Renderer、計測自身の割り当ても含む。

| 区間 | 推定割り当て MiB/frame | GC停止 平均ms/frame |
| --- | ---: | ---: |
| 静止 | 2.13 | 0.049 |
| pan | 184.88 | 25.30 |
| pan-repeat | 91.61 | 20.38 |

再panで多い型は`Int32[]`、`GraphicsResourceField`のHashSet/Dictionary entry配列、`GraphicsPipelineUse`のenumerator、`ArgumentKey`のentry配列、文字列だった。GPUテクスチャ容量とは別のmanaged allocation churnである。

静止ではMTSDF生成・転送・run再構築がすべて0。再panには4範囲・524288 bytesの追加転送と8 runの更新があるため、完全に事前準備済みの区間ではない。ただし生成の少ない区間でもgraph構成・buffer確保・検証が続いている。

## 次に改善する箇所

1. GPU bufferの保持key・容量・退役条件を確認し、既存streamを再利用できるframeでの再確保を止める。
2. 毎frame構築するtyped templateとresource schemaを保持し、配置・可視集合・描画順の更新から分離する。
3. barrier計画の後続pass走査と、drawごとの同じ資源の重複検証を減らす。
4. 各変更後に同じtraceを取り、実測区間・関数サンプル・割り当てを比較する。

PrepareBatchだけの改善を最大の対策とはしない。現在のsample比率では、資源確保や実行graph側の再準備の影響が大きい。

## 再現と成果物

[採取・解析ツール](../../tools/benchmarks/maps-scene-trace/README.md)、[数値summary](data/text-mtsdf-function-profile-20261211/summary.json)を参照。

rawの`map-mtsdf.nettrace`、`.etlx`、`analysis.json`、`frames/results.json`、`gpu.jsonl`は作業環境の`C:/src/Lumyte/artifacts/text-function-trace-v3-20261211`へ保存した。大きいraw traceはGitへ含めない。

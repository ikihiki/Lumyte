# Map Sceneの関数時間をdotnet-traceで調べる

Release sampleを使い、EventPipeの関数サンプルとframe/RenderGraphの区間イベントを同時に採取する。マウス操作は不要で、sampleの診断経路がpan/zoomを注入する。

```powershell
$env:LUMYTE_MAP_TEXT_RENDERER='Mtsdf'
$env:LUMYTE_FILL_BACKEND='Direct3D12'
$env:LUMYTE_GLYPH_PROFILE_ONLY='0'
$env:LUMYTE_SCENE_PROFILE_STATIC_FRAMES='1800'
$env:LUMYTE_DIRECT3D12_GPU_TIMINGS='C:/traces/map/gpu.jsonl'
dotnet-trace collect --profile dotnet-sampled-thread-time,gc-verbose `
  --providers 'Lumyte-Maps-Scene-Profiling:0xFFFFFFFF:4,Lumyte-RenderGraph-Profiling:0x3:4' `
  --buffersize 256 --output C:/traces/map/map-mtsdf.nettrace --show-child-io -- `
  samples/Lumyte.Maps.Sample/bin/Release/net10.0/Lumyte.Maps.Sample.exe `
  headless --openfreemap --font C:/Windows/Fonts/meiryo.ttc --map-detail Dense `
  --scene-viewport-profile C:/traces/map/frames

dotnet run --project tools/benchmarks/maps-scene-trace/TraceAnalysis.csproj `
  -c Release -- C:/traces/map/map-mtsdf.nettrace C:/traces/map/analysis.json
```

出力先は事前に作成し、再採取には新しいdirectoryを使う。Windows上のdotnet-trace 10では`dotnet-sampled-thread-time`を使用した。別versionでは`list-profiles`で対応を確認する。実行中にビルドや解析を並行しない。

`LUMYTE_SCENE_PROFILE_STATIC_FRAMES`は1〜6000を指定でき、省略時は通常の60 frameである。EventSourceはframeとRendererの開始・終了を示し、RenderGraph providerのkeywordはControl=1、Stages=2である。

## 出力の読み方

- `commandReadyWall`: Renderer開始からRenderGraph stage 5の終了、すなわちcommand記録完了まで。submitとGPU完了待ちを含めない。Sessionの前処理や前frameの退役を含む経過時間であり、純粋なCPU実行時間ではない。
- `declarationWall`: Renderer開始から外側のgraph compile開始まで。2Dの変換・template構築・Invoke等を含む。
- `graphStages`: stage 1=graph compile、2=依存関係、3=実行順、4=barrier等のplan、5=資源準備と命令記録、6=EnsureAllocation、7=解放。2/3/4は1の内側、6は主に5の内側なので合算しない。
- `graphOperations`のoperation 2はGPU完了待ちを含む。stage 5と混同しない。
- `renderInclusive`はRender区間中のManagedサンプルで、関数の子呼出しも数える。`renderSelf`はスタックの最下段に現れた関数のみ。同じサンプルが複数のinclusive行へ入るため合算できない。JITのinline先は呼出し側へ帰属することがある。
- `externalNearest`はManaged以外のサンプルの直近Lumyte関数。Native実行や待機を含み、CPU消費時間として扱わない。
- サンプル間隔の中央値×件数は、概算のthread滞在相当時間であり、正確な関数呼出し時間や稼働CPU時間ではない。GC待ちやlock待ちも別に確認する。
- AllocationTickのbyteは全threadの推定managed割り当てであり、GPU allocationや生存heap容量ではない。`gcPauseMs`はGC停止区間とframe区間の交差を合計する。

解析はframe markerとevent lossを検証し、`.etlx`をtraceと同じdirectoryへ生成する。対象traceを変更したら対応する`.etlx`も作り直す。

測定結果は[性能報告](../../../docs/performance/text-mtsdf-function-profile.md)を参照。

## Buffer作成理由の診断

providersに`Lumyte-Graphics-Allocation-Profiling:0xFFFFFFFFFFFFFFFF:4`を追加し、解析の末尾引数に`allocations`を指定する。32bit keyword maskではこのproviderのイベントを取得できなかったため、64bit全bit指定を使用する。解析はイベント欠落と確保イベントが空でないことを検証する。

`Owner`/`OwnerReleased`は保持先の寿命、`Request`はslotの型・要求数、`Acquire`は再利用=0・初回=1・容量拡張=2・解放後=3を記録する。`UnownedCreated`はRenderGraph管理のsession/transient作成である。診断有効時は解放stackも取得するため、性能比較用traceとは分ける。

結果は[buffer作成理由](../../../docs/performance/text-buffer-creation.md)を参照。

共通packetページは`PacketPageCreated`で転送元・GPU側の一組を記録し、`PacketPrepared`で内容の初回コンパイルを記録する。`allocations`解析の`PacketPages`を物理buffer数へ換算する場合は2倍する。既存のowner確保数と合わせて確認し、RenderGraphを介さないページ確保を見落とさない。

## Renderer前後と割当元

`beforeRenderWall`はframe開始からRenderer開始まで。`outsideRenderInclusive`/`outsideRenderSelf`はRenderer時間帯の外の関数sampleである。`renderGcPauseMs`はRenderer区間に重なるGC停止を示す。

`renderAllocatedBytes`/`outsideRenderAllocatedBytes`は時間帯による区分であり、別threadのMTSDF生成も含む。`allocationContexts`と`allocationSites`はAllocationTickのstackからMTSDF worker・scene-render・Map更新・その他へ分類する。stackが欠ける場合や未知の経路はその他へ入る。関数sampleのinclusive値と同様、時間帯内という理由だけで描画threadの実行時間と扱わない。

最新の[共通ページ化後の再トレース](../../../docs/performance/text-shared-function-retrace.md)にMap更新と描画記録の内訳を示す。

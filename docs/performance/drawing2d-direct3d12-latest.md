# 最新のDirect3D12逐次描画の測定（2026-12-07）

## 条件と範囲

PR #216の実装commit `517a2479`に反復計測用の診断だけを追加した。描画の最適化は追加していない。RTX 4080 SUPER、Release、1536×1152、DPI 1.5、Dense、324 labels。初期命令はfill 5,861件、stroke 14,848件。仮想スクロールを有効にし、Map入力cacheは256MiB、2D資産cacheは既定のCPU推定1GiB／GPU1GiB／1024件とした。

通常Desktopは引き続きWgpuである。今回は独自Direct3D12の画面外描画で、最新の`ProgressiveFillRenderer2D`とCPU・GPU寿命を統一したcacheを通す。UI命令列を先に採取し、既存のMapウィンドウは測定前に停止した。

初期内容がCompleteになるまで待ち、静止120frame、パン60段階（合計72論理pixel）、zoom 60段階（合計0.75段階縮小）、元のカメラへ戻って完成を待ってから静止120frameを3周した。動的区間は入力を一つ進めるごとに一回描画する。60Hzの実時間入力やswapchainのpresentationを測るものではない。

同じ採取済み命令列で、timestampなしのCPU測定とtimestampありのGPU測定を順に別deviceで実行した。CPUのframe時間は計画・2D準備・命令記録・submitと完了待ちを含む。Mapの命令記録、入力の配送、画像readback、画面への表示は含まない。

## CPU測定

単位はms。各工程は中央値で、超過数は16.67msを超えたframe数である。

| 区間 | frame数 | 2D準備 | GPU命令記録 | submit・完了待ち | frame中央値 | frame p95 | 超過数 | Complete |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 初期の静止 | 360 | 0.0030 | 1.58 | 6.17 | 7.79 | 8.15 | 1 | 360/360 |
| パン | 180 | 2.54 | 1.67 | 6.20 | 11.11 | 18.21 | 13 | 0/180 |
| zoom | 180 | 2.28 | 1.19 | 3.75 | 7.56 | 13.56 | 7 | 0/180 |
| 復帰後の静止 | 360 | 0.0035 | 1.60 | 6.17 | 7.83 | 8.27 | 3 | 360/360 |

初期準備は265frame、2,745.99msでCompleteになった。元のカメラへ戻ると各周とも一回の描画でCompleteになった。静止区間のupload中央値は0byteで、表示77単位はすべて最新内容だった。

静止720frameのうち716frameは16.67ms以内だったが、最大23.96msで、すべてのframeを期限内に処理できたわけではない。描画部分の通常の時間には60fpsに向けた余裕があるものの、画面表示を含む60fpsの保証とは扱わない。

## GPU実行時間

timestampでDirect3D12 command buffer全体を測った別採取値。CPUのsubmit・完了待ちへ加算しない。

| 区間 | frame数 | GPU中央値 ms | GPU p95 ms |
| --- | ---: | ---: | ---: |
| 初期の静止 | 360 | 5.84 | 5.84 |
| パン | 180 | 5.86 | 5.90 |
| zoom | 180 | 3.35 | 3.89 |
| 復帰後の静止 | 360 | 5.84 | 5.84 |

各phaseのtimestamp件数は描画frame数と一致した。最後の復帰区間にだけ画像保存用の一回が追加されるため、その最後の値は除外した。timestampありの静止frame中央値は8.38msであり、CPU表はtimestampなしの値を使う。

## 移動中の表示と制約

パンではPendingとFallbackの中央値がともに70単位だった。zoomではPending 48単位、Fallback 44.5単位だった。CPU・GPU両採取とも動的区間のCompleteは0/180、現在のFailedは0、frameのErrorはなかった。

移動中は以前の内容を再投影して表示し、最新内容の完全表示には追いついていない。zoom中の短いGPU時間を、同じ完全な内容を高速に描けた結果として扱わない。移動中も完全表示で60fpsを維持する目標は未達である。

最後のMap入力cache診断には`The tile drawing result exceeds its reserved CPU budget.`の履歴があった。Mapは通常記録で表示を継続し、最終画像も確認した。入力cacheが全内容を事前構築できた測定ではない。CPU推定保持量はmanaged heap全体の実測値ではない。

以前の約1.1msというDirect3D12命令記録値は一括描画であり、今回の77表示単位の逐次描画との速度比には使わない。通常DesktopのWgpu測定の約25msとも、描画先・入力・構成が違うため厳密なA/Bではない。

## 再現と成果物

出力directoryを先に作成し、次を実行する。診断追加後のReleaseビルドは警告・エラー0で成功し、CPU・GPU各1,080frameを完走した。

```powershell
$env:LUMYTE_FILL_BACKEND = 'Direct3D12'
$env:LUMYTE_FILL_PROGRESSIVE_COMPARE = '1'
$env:LUMYTE_FILL_PROGRESSIVE_PROFILE = '1'
$env:LUMYTE_FILL_GPU_TIMINGS = 'Compare'
$env:LUMYTE_FILL_DIAGNOSTICS = '0'
$env:LUMYTE_VIRTUAL_SCROLL = '1'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --drawing-cpu-bytes 268435456 --drawing-content-profile C:/path/to/profile/map-warm.json --fill-map-comparison C:/path/to/profile
```

`LUMYTE_FILL_GPU_TIMINGS=Compare`は、この逐次計測では同じ入力に対するCPU測定とGPU測定の連続実行を指定する。backend間比較は`LUMYTE_FILL_BACKEND=Compare`で別に指定する。

成果物は`C:/src/Lumyte/artifacts/d3d12-latest-20261207`の`cpu/results.json`、`gpu/results.json`、GPUのphase別JSONL、`summary.json`、`summarize.py`、`cpu/final.png`、`gpu/final.png`に保存した。実行ログは`maps-live-profile/d3d12-latest-profile-run.log`、ビルドログは同directoryの`d3d12-latest-profile-build.log`にある。

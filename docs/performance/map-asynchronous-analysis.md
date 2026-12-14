# Map Scene解析の別スレッド化

`MapDrawingScene2D.Update()`に残っていた形状命令の生成、ラベル候補の解析、曲線配置と衝突判定をresource CPU executorへ移した。描画スレッドは入力のsnapshot取得、cameraの更新、完了結果のSceneへの反映、Text APIとの接続を行う。MVTの取得・decodeは以前から非同期であり、今回の対象はその後のScene準備である。同期APIの`MapSession.Record()`は維持する。

## 実行と保持

- `ResourceManager.ExecuteCpuWorkAsync<MapTileContent>`へ不変tile/style/cameraを渡す。liveなMapSession、Entry、Scene、Text contextをworkerから変更しない。MapとTextの生成は独立して進行する。
- adapterごとに実行中は1 job。実行中のパンをキューへ積まず、完了後に最新要求をsnapshot化する。同じstyle/zoom/sourceの図形命令と解析情報は再利用する。
- 準備中も以前の地図と文字をcamera transformで移動・拡縮する。style/zoom/sourceが古い結果は公開しない。同じ可視tile構成でcameraだけ進んだ完了結果は移動して採用でき、最新配置の再解析を次回更新へ残す。
- 新倍率の文字が未準備なら旧表示を維持する。`PendingMapPreparations == 0`はCPU準備の完了であり、新しい表示の公開は`IsMapPresentationReady`、可視文字の待ちは`PendingTextLabels`で区別する。
- 保持命令、解析結果、未完了jobの予約をCPU予算へ含める。非単色paintのoverlayも別に保持量を計上する。予約前に不要な保持内容を退避し、一時的なexecutorのキュー満杯は次の更新で再試行する。
- jobが必要なsourceだけをpinする。取消要求では解放せず、executorの実完了で解放する。adapterの破棄は公開を取り消し、MapSessionの非同期破棄が残るjobをdrainする。

ホストは所有スレッドで`Update()`を継続して完了を採用する。workerから`MapSession.Changed`を発火しない。Sceneをborrowしている間は更新しない。初回・resize直後の`ViewportSize`は要求済みサイズを返し、以前の表示に使うサイズと分離した。

## 比較条件

変更前はcommit `8f925900`、変更後は本変更のRelease build。RTX 4080 SUPER、Direct3D12、GPU走査線、MTSDF、Dense、Meiryo、1536×1020のoffscreenを使用した。画面タイル分割は無効、whole-command-buffer GPU timestampのみ有効。dotnet-trace、Nsight、GPU scope計測は併用していない。ビルド・テストと計測を同時に走らせていない。

所有スレッドのMap時間は`map.Advance()`、`drawing.Update()`、`drawing.Scene.Borrow()`を含む経過時間。worker時間、Text進行、2D Renderer実行は含まない。Frame時間にはText進行、Map更新、2D準備・記録・GPU完了待ちを含み、presentationは含まない。GPU時間はFrame時間の内数で、加算しない。

最終runは初期warmupに加え、zoom後のtile取得、Map公開、可視文字の完成を待ってからzoom-settled区間を測った。CPU準備だけを待った予備runは、旧倍率の表示を維持していたためzoom-settledの評価から除いた。

## 結果

単位はms。静止120 frame、再パン60 frame。

| 区間・指標 | 変更前 | 変更後 |
| --- | ---: | ---: |
| 静止 Map p50 | 0.622 | 0.562 |
| 静止 Map p95 | 0.764 | 0.810 |
| 静止 Frame p50 | 3.566 | 3.455 |
| 静止 Frame p95 | 6.930 | 5.151 |
| 再パン Map p50 | 22.595 | 2.683 |
| 再パン Map p95 | 28.058 | 5.900 |
| 再パン Frame p50 | 54.044 | 27.962 |
| 再パン Frame p95 | 66.260 | 85.043 |
| 再パン Renderer p50 | 30.900 | 24.528 |
| 再パン Renderer p95 | 38.586 | 82.832 |
| 再パン GPU p50 | 11.404 | 10.086 |
| 再パン GPU p95 | 19.439 | 10.660 |

描画スレッドのMap処理は大きく減った。ただしFrame p95は悪化しており、パン中の60fpsは達成していない。長いフレームはRenderer区間に残っている。この区間には2D準備・GPU命令記録・提出と完了待ちを含むため、今回の測定だけで原因を一つに絞ることはできない。

再パンでは30 jobが完了し、worker経過時間は観測したjobのp50が3.554ms、p95が4.797msだった。所有スレッドと重なって動くためFrame時間へ足し合わせない。1 jobへ集約することでラベル配置の解析頻度も下がっており、毎frame同じ解析を実行した比較ではない。

静止区間のReady/Desired/Labels/visibleの系列は一致する。再パンのラベル数は変更前326–357、変更後329–357で、公開タイミングによる系列差がある。従って再パンの数値は、この非同期動作を含む実サンプルの参考比較であり、同一の描画命令列を固定した純粋なスレッド分離の改善率ではない。

zoom-settledは変更後の全60 frameでMap公開済み、CPU準備・可視文字・glyph生成待ちがすべて0。tile content buildsは120から168へ進み、新倍率の表示へ切り替わった。元のcameraへ戻すと240 builds、329 labels、Ready/Desiredは12/12、すべてのpendingは0。Map準備エラーは発生しなかった。

元のcameraへ戻した最終PNGは変更前後でバイト一致し、差分画素0%。SHA256は`434e512bf31ec2600985cf837878ed9b721a6ac9b8b79ec76fca61ce9598d931`。zoom-settledの表示量はbaselineと異なるため、その区間の速度差は直接比較しない。

## 検証と成果物

- Map CPU全115件成功。最後の公開準備診断・必要sourceへのpin絞り込み後、関連37件も成功。
- 実GPUのSceneRasterizationGpuTests 9件成功。
- 別スレッド実行、同時1 job、連続パン中の進捗、古いstyle/zoom/sourceの棄却、取消後のpin寿命、キュー満杯の再試行、低予算での退避、overlayの保持量、未完了時のresize、文字待ちと公開完了の区別を確認。

[集計JSON](data/map-asynchronous-analysis-20261212/summary.json)に設定、p50/p95、観測worker、表示量、画像比較を保存した。生ログと画像は`C:/src/Lumyte/artifacts/map-async-analysis-20261212`にあり、最終比較は`before`と`after-settled`。`after`は公開完了を待たない予備runである。

実行はRelease build済みsampleに以下の設定を渡す。

```powershell
$env:LUMYTE_MAP_TEXT_RENDERER='Mtsdf'
$env:LUMYTE_FILL_BACKEND='Direct3D12'
$env:LUMYTE_SCENE_RASTERIZATION='GpuScanline'
$env:LUMYTE_GLYPH_PROFILE_ONLY='0'
$env:LUMYTE_SCENE_PROFILE_STATIC_FRAMES='120'
$env:LUMYTE_SCANLINE_TILE_SIZE='0'
$env:LUMYTE_DIRECT3D12_GPU_SCOPES='0'
$env:LUMYTE_DIRECT3D12_GPU_TIMINGS='C:/path/to/output/gpu.jsonl'
./samples/Lumyte.Maps.Sample/bin/Release/net10.0/Lumyte.Maps.Sample.exe headless --openfreemap --font C:/Windows/Fonts/meiryo.ttc --map-detail Dense --scene-viewport-profile C:/path/to/output/frames
```

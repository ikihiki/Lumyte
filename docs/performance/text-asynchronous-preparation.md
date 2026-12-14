# Textの非同期準備とMap表示待機

## 変更と確認

Textに`Prepare`、`TryGetDrawing`、`GetDrawingAsync`を追加した。Unicode範囲要求はFIFOへ残り、同時生成上限を超えても再要求を必要としない。Try取得は新規生成・GPU転送を開始せず、恒久pathを含む文字列全体の資産が揃うまでfalseを返す。

Mapは初回に小さな矩形アイコンを出し、既存内容を更新する間はその内容を保持する。同じstyleのzoom変更では新しい倍率の文字資産を事前要求し、未準備なら以前の地図を拡大・縮小する。Scene Viewportは非同期結果を借用外で公開し、古い要求・削除・解放後の結果を破棄する。汎用仮想化の既存非同期producer契約は維持した。

## 測定条件

RTX 4080 SUPER、Direct3D12、GPU走査線、MTSDF、Meiryo、Dense、1536×1020。実際のOpenFreeMapデータで診断APIからpanとzoomを更新した。dotnet-traceは併用していない。静止120frame、他の通常phaseは60frame、連続zoomは12frame。warmupは全203範囲の準備後に12frame安定するまで進め、338frameで完了した。

測定値は中央値ms。frameにはText転送進行・Map更新・Renderer実行を含む。GPUはwhole-command-bufferのtimerを同じframeの直前完了timestampへ対応させた概算であり、pass別時間ではない。以前のdotnet-trace併用測定とは条件が違うため、速度改善率を示す比較には使わない。

| Phase | Frame | Map更新 | Renderer実行 | GPU概算 | 最終可視文字待ち |
| --- | ---: | ---: | ---: | ---: | ---: |
| 静止 | 3.405 | 0.626 | 2.707 | 0.173 | 0 |
| Pan | 50.510 | 19.443 | 29.350 | 12.127 | 17 |
| 大移動 | 121.764 | 10.873 | 105.415 | 54.847 | 71 |
| 復帰 | 3.979 | 1.198 | 2.705 | 0.075 | 0 |
| 再Pan | 74.387 | 18.958 | 52.474 | 37.601 | 0 |
| Zoom停止後 | 2.294 | 0.347 | 1.926 | 0.037 | 0 |
| 元の画面 | 2.863 | 0.617 | 2.200 | 0.037 | 0 |

正確な集計とcounterは[summary.json](text-asynchronous-preparation-20261212/summary.json)を参照する。生ログはローカルの`C:/src/Lumyte/artifacts/map-async-text-profile-20261212`にある。表のRenderer値は同集計を正本とする。

## 結果と制約

初回329labelはすべて準備待ちアイコンで、path fallbackは0だった。静止開始時には203範囲が完成し、可視文字待ちは0。全phase終了時は361範囲・8,026glyph、未処理範囲0、path fallback0、GPU画像62,062,592byteだった。最終画像で日本語の文字列表示と地図の表示を確認した。

静止とzoom停止後は60fpsの予算内だった。Panと再Panは予算を超えており、非同期化だけで60fpsへ到達したわけではない。再Panは文字資産の待ちも生成も0で、Map更新とRenderer・GPUの処理が残っている。初回frameはpipeline初期化を含み約2秒で、この変更では初期化時間を短縮していない。

# 共通2Dコマンド保存とパケット参照描画

2026-12-11、文字の集約batchによる命令結合とgroup再分割を削除し、パケットの準備データを共通GPUページへ保存する方式に変更した。MTSDF textureは引き続き文字側が所有する。2Dの公開APIは変更していない。

## 保持と更新

CPUの入力は既存の不変な`DrawList2D`とpacket storeを使う。viewportへ配置可能な軽量距離場画像の命令を、Scene node・内容revision・local形状・出力寸法のvariantで準備する。可視集合と描画順はcache keyに含めない。

GPUのrecords、paint directory、numeric、image paint、metadataを型別の共通ページに保存する。各ページは約64 KiBのGPU側と転送元の一組で、deviceの最大buffer容量以内に収める。パケットはページ内の範囲を借り、順序変更ではその参照とtransform・viewport clipだけを更新する。範囲ごとのbindingも準備結果とともに保持する。

削除・内容変更ではCPU準備とGPU範囲を同時に退役させる。Sessionの直列実行とGPU完了契約の下で空き範囲を戻し、隣接空き領域を結合して再利用する。追加ページのために既存データを移動しない。空いた物理ページはRendererの高水位容量として保持し、予約容量をSession予算へ計上する。

複雑なclip、paint、path混在、配置条件を満たさない入力はBuilderで選んだ部品へ渡す。従来の画面座標とclipの意味を維持する。最終pixel cacheは表示の上位層に残し、その更新でパケットの保存先を交換しない。

## 実マップ計測

Direct3D12、RTX 4080 SUPER、1536×1020、Dense、Meiryo、MTSDF、GPU走査線。dotnet-traceのthread sampling・GC collection・RenderGraph/確保イベントを使用し、event lossは0。GPU時間は完了timestampで対応するwhole-command-buffer計測を使う。presentationは含めない。

| 区間 | frames | GPU buffer作成数 | 共通ページ追加（組） | パケット準備数 | 命令記録完了p50 | GPU p50 | frame全体p50 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 静止 | 600 | 0 | 0 | 0 | 1.31 ms | 0.045 ms | 3.28 ms |
| パン | 60 | 810 | 6 | 263 | 25.56 ms | 50.84 ms | 103.26 ms |
| 反復パン | 60 | 4 | 0 | 16 | 11.36 ms | 18.57 ms | 50.67 ms |

buffer作成数はRenderGraphのowner確保と共通ページの二本一組を合算した。反復パンで残る4本はfallback側のpaint directoryとimage paintの容量拡張で、共通ページの追加は0。初回に見えるパケットやMap側で内容を変更したパケットには準備が残る。全区間で共通ページは23組、予約容量は3,019,520 bytesだった。

変更前の診断traceでは静止0本、パン7,494本、反復パン21,498本を作成していた。反復パンの命令記録完了p50は195.41 ms、GPU p50は97.88 ms、frame全体p50は318.90 msだった。ただし変更前320 labels、変更後342 labelsで、別々に取得したlive fixtureである。厳密な同一データのA/B比較や改善率として扱わない。診断イベントの処理負荷も含まれる。

確保とCPU記録の大幅な削減は確認できたが、動作中の60fpsは未達。反復パンの命令記録完了p95も40.58 msである。共有ページ化だけではdraw callやArgumentTable切替は減らず、GPU実行・描画順を保つ範囲結合・Map側の更新処理が次の対象になる。

## 検証

- CPUの範囲allocatorでalignment、断片化、空き領域の結合と再利用を確認。
- ValidationDevice付き実Direct3D12で24個のMTSDFパケットを描画。複数回の描画順変更、画面外への移動と復帰、削除・追加で標準Rendererの画素と比較し、panと順序変更で準備回数・共通ページ数が増えないことを確認。削除後の追加も同じページを再利用。
- MTSDF準備前のpath、転送量制限、halo、path混在、拡大時のpath切替を既存GPUテストで検証。
- 検証層が検出した文字側MTSDF転送元のHostWrite→CopyRead barrier不足も修正。
- シェーダーは変更していない。既存の検証済みshader/native成果物を使い、変更したC#をanalyzer付きでCompile・出力コピーして検証した。

数値は[data](data/text-shared-packet-buffer-20261211/summary.json)、設計契約は[ADR](../adr/graphics/GRAPHICS-0083-retained-glyph-runs.md#共通コマンド保存とフレーム参照列)を参照。

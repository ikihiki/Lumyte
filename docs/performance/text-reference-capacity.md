# 参照を含むGPU bufferの容量再利用

2026-12-11、PR #225の関数プロファイル後に、参照付き配列の完全一致サイズ制限を削除した。

## 変更

確保容量とshaderへ公開する範囲を分離する。`GraphicsOwnedAllocation`は要求が保持容量を超えた場合だけ物理bufferを置換し、縮小と容量内の再増加では同じbufferを使う。既存の`GraphicsPipelineShaderDataBuffer.Count`と`ShaderDataSlice`で当該frameの論理範囲を渡す。余剰領域のGPU byte列は消去しない。

検証層は不変の要素別依存snapshotを保持し、GPU参照のoffset/sizeが示す範囲だけを推移的に検証する。部分更新とGPUコピーは該当要素の依存を置換し、未更新部分を保持する。未初期化・転送失敗で未知となった要素を読む場合は拒否し、未使用のtailは検証へ混ぜない。buffer全体のmetadata revisionは引き続き記録・提出時に照合する。

公開APIは変更していない。既存の直列SessionとGPU完了待ち、登録・資源寿命の契約は維持する。物理容量を保持するため、縮小しても予約byteは直ちに減らない。容量拡張時の余裕確保や、全frameの再確保をなくす変更は含まない。

## 検証

- 参照付き配列の8→4→7→9→3→9で、物理確保が8と9の二回だけになることを確認。
- 未初期化tail、古いtail、部分更新、offset付きコピーをCPUで検証。
- 実Direct3D12＋ValidationDeviceで画像数8→3→7→10→2→10を描画し、画素と古い参照の混入がないことを確認。
- 関連Graphics CPUテスト88件成功・1件skip、RenderGraph CPU 272件成功、Drawing2D CPU 554件成功、Map Scene GPU 4件成功。

広いGraphics CPU suiteでは既存の`RectanglePoolTests.ReturnsOnlyCompletedUsesAsync`が期待10・実際16で失敗した。allocator二ファイルを変更前へ戻した再実行でも同じ失敗を確認した。このテストの修正は今回に含めない。旧仕様の完全一致サイズを要求していた`RendererOwnedStorageTests`は、新仕様の容量保持と有効sliceの確認へ更新した。

## dotnet-trace再採取

[前回](text-mtsdf-function-profile.md)と同じRTX 4080 SUPER / Direct3D12 / Release / 1536×1020 / Dense / Meiryoで採取。静止1800 frame、panと再pan各60 frame。event loss=0、合計2295 frame。

独立した二回の実行で名前catalogの採用内容は完全一致ではないため、次は参考比較であり、厳密な同一fixtureの差分や因果効果の割合とは扱わない。profilingのオーバーヘッドも含む。

| 指標 | 変更前 | 変更後 |
| --- | ---: | ---: |
| 静止：Renderer開始→命令記録完了 p50 | 1.44ms | 1.44ms |
| pan：同 p50 | 139.61ms | 112.85ms |
| 再pan：同 p50 | 196.92ms | 171.37ms |
| 再pan：資源解決・確保 合計平均/frame | 72.24ms | 59.42ms |
| 再pan：managed割り当て概算/frame | 91.61MiB | 77.63MiB |
| 再pan：GC停止 平均/frame | 20.38ms | 17.05ms |

命令記録完了はsubmitとGPU完了待ちを含まない。資源解決・確保は`EnsureAllocation`のstage 6を合計した値で、新規作成と再利用の両方を含む。全体の命令記録区間の内側なので重複加算しない。

今回の変更で縮小時の不要な再確保を取り除いたが、16.67msのframe予算には達していない。可視集合の変化によるstream再準備、owner/slot対応、実行グラフ構築と資源検証は残る。今後は新規確保・容量拡張・owner退役を個別に数えて切り分ける。

[比較数値](data/text-reference-capacity-20261211/summary.json)、[採取ツール](../../tools/benchmarks/maps-scene-trace/README.md)を参照。変更後のraw traceは作業環境の`C:/src/Lumyte/artifacts/text-reference-capacity-trace-20261211`へ保存した。

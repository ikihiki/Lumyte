# MTSDFパン時のGPU buffer作成理由

2026-12-11、PR #225の容量再利用修正後にDirect3D12で測定。RTX 4080 SUPER、Dense、Meiryo、MTSDF、GPU走査線。RenderGraph管理のbufferについて、物理確保、再利用、容量拡張、所有者の作成・解放をEventSourceで記録した。event lossは0。診断イベントと解放stack採取の負荷があるため、このtraceの時間を従来の性能traceと直接比較しない。

## 実測

| 区間 | frames | 物理作成 | 初回確保 | 容量拡張 | 既存buffer再利用 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 静止 | 600 | 0 | 0 | 0 | 0 |
| パン | 60 | 7,494 | 5,638 | 1,856 | 16,504 |
| 反復パン | 60 | 21,498 | 21,450 | 48 | 4,195 |

静止時は保持済み画像の合成でこの確保経路を呼ばない。反復パンでは358.3個/frame、初回確保が99.78%。21,450個すべてが同じframeに作られた新しいownerへの確保だった。新規ownerは155、解放ownerは71。既存ownerの容量拡張は0.8個/frameにとどまる。session/transientの非owner経由buffer作成はこのtraceでは0。

反復パンの作成量は合計48,743,936 bytes（平均約2.21 KiB/個、約0.775 MiB/frame）。大量の小さいbufferが問題であり、巨大bufferの容量不足が中心ではない。確保区間の計測合計は4,144.85 ms（69.08 ms/frame）だが、解放、予約、backend作成と待機を含む経過時間である。

## どのデータか

反復パンの作成数。各行にGPU側Automaticと転送用Uploadが同数ずつある。

| データ | Automatic | Upload |
| --- | ---: | ---: |
| DrawRecord2D | 2,153 | 2,153 |
| DrawDirectoryEntry2D | 2,153 | 2,153 |
| ImagePaintData2D | 2,153 | 2,153 |
| Vector4（数値データ） | 2,145 | 2,145 |
| DrawImageMetadata2D | 2,145 | 2,145 |

MTSDF atlas textureの生成回数ではない。通常の画像描画に渡す命令・paint・参照metadataのbufferである。

## なぜ新規ownerになるか

全21,498個のowner作成元は次の経路だった。

```text
NextInvocation
  → DrawingComponentSceneState2D.GetLane
  → DrawingPacketSceneState2D constructor
  → DrawingScanlineSceneState constructor
  → DrawingRetainedSceneState.Append
```

PreparedContent側でまとめた画像batchが、走査線部品の通常画像描画経路へ入り、batch nodeごとに独立した保持ownerを持つ。MTSDF画像rectはsolid path用の走査線対象ではないため、この画像経路を使用する。

`DrawingPacketSceneState2D.GroupMembers`は可視memberと順序からgroupを組む。長いgroupの分割や8範囲を超える断片化で新しいgroup IDを発行する。さらに同一groupの呼出し順序をoccurrenceとしてbatch keyにする。新しいkeyには新しいbatch nodeが割り当てられる。元の文字packetがキャッシュ済みでも、この集約batchのidentityが変わるとGPU保持ownerを引き継げない。

古いgroupが不要になると`RemoveBatch`→`DrawingScene2D.Remove`でnodeを無効化する。今回観測したowner解放stackはすべて`DrawingRetainedSceneState.ReleaseRetiredNodes`→`Node.Dispose`→`GraphicsRendererStorage.Release`だった。新しいbatchには空のslot群が作られ、以前の最大容量を使えない。初回確保21,450個のうち、group再分割とoccurrence変化それぞれの寄与は今回のイベントでは分離していない。

各draw-record pageは命令・directory・paint・数値・画像metadataを別streamで持ち、転送元とGPU側も分かれる。page数の増加がbuffer個数を増幅する。Direct3D12 backendはbufferごとに`CreateCommittedResource`を呼ぶため、小さなstreamの大量再作成にも個別の物理確保コストがかかる。

## 次の改善箇所

最優先は集約batchのidentityとGPU保持先の安定化。可視集合の組み替えだけでownerを交換せず、packet単位の保持領域と描画順の参照列を分離する。次に小さいstreamをarenaへまとめ、転送領域も再利用する。容量の余裕確保だけでは、今回99.78%を占める新ownerへの初回確保は減らない。

この調査では確保方針を変更していない。RenderGraphを介さず直接作られるbackend資源全体の計数ではない。結果は[data](data/text-buffer-creation-20261211/summary.json)を参照。

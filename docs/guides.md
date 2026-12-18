# 利用ガイド

名前が分からなくても、作りたいものから始められます。途中の例も一つずつ実行できます。

## 作って学ぶ

- **ゲーム**：[完成版を遊ぶ](features/game/README.md) → [時間と移動](features/game/movement.md) → [当たり判定と得点](features/game/collection.md) → [ポーズと再開](features/game/worlds.md)
- **入力**：[キー割り当て](features/input/README.md) → [入力モニター](features/input/monitor.md) → [WASD で移動](features/input/movement.md) → [長押しでチャージ](features/input/hold.md) → [キー設定を保存](features/input/settings.md)
- **UI**：[最初のボタン](features/ui/getting-started.md) → [設定画面](features/ui/tutorial.md) → [商品管理](features/ui/tutorial/products.md) → [ゲームメニュー](features/ui/tutorial/game.md) ／ [地図を置く（MapView）](features/ui/map-view.md)
- **アニメーション**：[時刻と値](features/animation/README.md) → [キーフレーム](features/animation/keyframes.md) → [往復](features/animation/reverse.md) → [足音の合図](features/animation/markers.md) → [入力と遷移](features/animation/transitions.md)
- **音声**：[最初の効果音](features/audio/lessons/first.md) → [再生位置](features/audio/lessons/seek.md) → [BGM と効果音](features/audio/lessons/mixer.md) → [ポーズ中の決定音](features/audio/lessons/game.md)

## 描いて動かす

- 文字を描く：[仕組みとフォント](features/graphics/text-browser.md) → [DrawText](features/graphics/drawing2d/text.md) → [段落の折り返し](features/graphics/drawing2d/text-wrap.md) → [部分装飾](features/graphics/drawing2d/text-style.md)
- 形を決める：[基本図形](features/graphics/drawing2d/shapes.md) → [円を塗る](features/graphics/drawing2d/paint.md) → [線端と接合](features/graphics/drawing2d/strokes.md) → [曲線](features/graphics/drawing2d/curves.md)
- 画像を描く：[DrawImage](features/graphics/drawing2d/image.md) ／ [静的 SVG](features/graphics/drawing2d/svg.md)
- 地図を描く：[2D で描く](features/graphics/drawing2d/map.md) → [ブラウザーで触る](features/maps/browser.md) → [同梱データで試す](features/maps/README.md) → [東京駅周辺を表示](features/maps/openfreemap.md)
- 塗りを選ぶ：[穴の開け方](features/graphics/drawing2d/paths.md) → [グラデーション](features/graphics/drawing2d/gradients.md) → [レイヤーの合成](features/graphics/drawing2d/layers.md)
- 画面を動かす：[回転・拡大](features/graphics/drawing2d/transform.md) → [クリッピング](features/graphics/drawing2d/clip.md) → [時間と速度](features/animation/player.md)

## 仕組みを知る

- 入力から表示まで：[入力](features/input/README.md) → [状態の更新](features/signals/README.md) → [宣言的な構成](features/composition/README.md) → [UI の仕組み](features/ui/overview.md)
- 素材から画面まで：[リソース](features/resources/README.md) → [2D 描画](features/graphics/drawing2d/shapes.md) → [GPU の役割](features/graphics/gpu.md)
- GPU の処理：[描画の記録と完了](features/graphics/gpu.md) → [シェーダーと描画状態](features/graphics/shaders.md) → [RenderGraph](features/graphics/render-graph.md)
- 処理の流れ：[実行の準備](features/execution/README.md) → [バッファの所有と返却](features/execution/ownership.md) → [パイプライン](features/pipelines/README.md) → [診断](features/diagnostics/README.md)

## 実装中に調べる

[サンプル一覧](samples.md) ／ [UI 部品カタログ](features/ui/components.md) ／ [UI API](features/ui/api.md) ／ [症状から調べる](features/ui/troubleshooting.md) ／ [ビルド・テスト](development.md) ／ [設計理由](design.md)

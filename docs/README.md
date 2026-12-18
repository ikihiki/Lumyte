# Lumyte ドキュメント

C# でゲームやアプリを作るためのガイドです。最初はブラウザーだけで試せます。手元でビルドする場合は[開発環境](development-environment.md)を準備します。

## まず動かす

- **[最初の 2D ゲーム：コインラン](features/game/README.md)** — 5 枚のコインを集めます。移動・当たり判定・得点の順に仕組みを追います（WebGPU）。
- **[操作で値を変える](features/signals/README.md)** — ボタンで数を増やし、合計や通知がどう変わるか試します（WebGPU 不要）。
- **[設定画面を作る](features/ui/tutorial.md)** — 通知と音量を編集し、確認して保存します（WebGPU）。
- **[地図を動かす](features/ui/map-view.md)** — 同梱のタイルをドラッグ・ズームします。外部サービスのキーも WebGPU も不要です。[独立した WebGPU 版](features/maps/browser.md)もあります。

## 目的から選ぶ

- 描く：[図形](features/graphics/drawing2d/shapes.md) ／ [描画 Playground 一覧](features/graphics/drawing2d/shapes.md#描画-playground) ／ [文字システム](features/graphics/text-browser.md) ／ [文字を描く](features/graphics/drawing2d/text.md) ／ [画像](features/graphics/rendering.md) ／ [SVG](features/graphics/drawing2d/svg.md) ／ [地図](features/graphics/drawing2d/map.md)
- 入力を試す：[キー割り当て](features/input/README.md) ／ [入力モニター](features/input/monitor.md) ／ [タッチ](features/input/touch.md) ／ [ゲームパッド](features/input/gamepad.md) ／ [長押し](features/input/hold.md)
- 動かす： [アニメーションのしくみ](features/animation/README.md) ／ [キーフレーム](features/animation/keyframes.md) ／ [再生とシーク](features/animation/player.md) ／ [効果音](features/audio/lessons/first.md) ／ [BGM と音量](features/audio/lessons/mixer.md) ／ [ポーズ](features/game/worlds.md)
- データを扱う：[画像の読み込み](features/resources/images.md) ／ [設定を保存](features/resources/settings.md) ／ [状態遷移](features/state-machines/README.md)
- 描画の仕組みを知る：[GPU と画面表示](features/graphics/gpu.md) ／ [シェーダー](features/graphics/shaders.md) ／ [RenderGraph](features/graphics/render-graph.md) ／ [メモリの寿命](features/execution/ownership.md)
- UI を作る：[クイックスタート](features/ui/getting-started.md) ／ [完成例](features/ui/showcase.md) ／ [部品の見本](features/ui/components.md) ／ [地図を置く（MapView）](features/ui/map-view.md) ／ [レシピ](features/ui/recipes.md) ／ [トラブルシューティング](features/ui/troubleshooting.md)

## もっと調べる

[利用ガイド](guides.md)は機能別の手引き、[サンプル一覧](samples.md)は実行環境ごとの入口です。プレビューの「実行」を押すと掲載した C# が Wasm で動きます。手元では[共通ランチャー](../samples/README.md)を使います。

エンジンに変更を加えるときは[開発・テスト](development.md)、判断の背景は[設計・ADR](design.md)へ。詳細な API、設計記録、検証資料は対象コミットの GitHub にリンクしています。

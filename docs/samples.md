# サンプル一覧

例はどれも単独で始められます。ガイドの「実行」はその場で動くプレビュー、「ブラウザーで実行」はサンプル専用の画面です。
前の例の状態を引き継ぎません。やり直すときはプレビューの「リセット」、専用画面では再読み込みを使います。

## 最初の5分：動かして選ぶ

- **ゲーム（WebGPU）**：[コインランを遊ぶ](features/game/README.md) ／ [移動を調整する](features/game/movement.md)
- **描画（WebGPU）**：[図形](features/graphics/drawing2d/shapes.md) ／ [色とサイズを比較](features/graphics/drawing2d/paint.md) ／ [動きを比較](features/animation/easing.md)
- **計算だけで試す（WebGPU 不要）**：[当たり判定](features/game/collection.md) ／ [ポーズの仕組み](features/game/worlds.md) ／ [スコアと通知](features/signals/README.md) ／ [キー割り当て](features/input/README.md)
- **音を鳴らす**：[コイン音](features/audio/lessons/first.md)を 1 回鳴らして、[一時停止と停止](features/audio/lessons/transport.md)の違いを試します（Web Audio）。
- **SVG・地図の Playground（WebGPU 不要）**：[SVG の倍率と回転](features/graphics/drawing2d/svg.md) ／ [道路の幅と配色](features/graphics/drawing2d/map.md) ／ [MapView の移動とズーム](features/ui/map-view.md)
- **手元で試す**：[設定の永続化](features/resources/settings.md) ／ [東京駅周辺の地図](features/maps/openfreemap.md)

[専用画面の一覧](#ブラウザーで直接開く) ／ [ローカルの実行 ID](#手元での実行と検証) ／ [値とボタンの例](#値の変化を試すwebgpu不要)

## 描画 Playground とアニメーション

[2D 描画の一覧](features/graphics/drawing2d/shapes.md#描画-playground)や[文字システム](features/graphics/text-browser.md)から、見本の画像を比べて選べます。Playground で値を変えると、表示とコピーできる C# の両方に反映されます。「描画のみ」は記録中の `canvas` 用、「プレビュー全体」にはフォント・画像の準備と入力処理も含まれます。

- 基本図形とパス：[FillRect](features/graphics/drawing2d/rect.md) ／ [FillRoundedRect](features/graphics/drawing2d/rounded-rect.md) ／ [FillCircle](features/graphics/drawing2d/paint.md) ／ [DrawLine](features/graphics/drawing2d/line.md) ／ [StrokePath](features/graphics/drawing2d/strokes.md) ／ [QuadraticTo・CubicTo](features/graphics/drawing2d/curves.md) ／ [FillPath](features/graphics/drawing2d/paths.md) ／ [DrawMesh](features/graphics/drawing2d/mesh.md)
- 変換と塗り：[Translate・Rotate・Scale](features/graphics/drawing2d/transform.md) ／ [ClipRect](features/graphics/drawing2d/clip.md) ／ [ClipPath・ClipPathUnion](features/graphics/drawing2d/clip-path.md) ／ [LinearGradient・RadialGradient](features/graphics/drawing2d/gradients.md) ／ [DrawPaintGraph](features/graphics/drawing2d/layers.md)
- 画像と描画の再利用：[DrawImage](features/graphics/drawing2d/image.md) ／ [DrawCoverageMask](features/graphics/drawing2d/mask.md) ／ [DrawDistanceField](features/graphics/drawing2d/distance-field.md) ／ [Replay・DrawContent](features/graphics/drawing2d/content.md) ／ [DrawPacket](features/graphics/drawing2d/packets.md)
- 文字を配置する：[DrawText](features/graphics/drawing2d/text.md) ／ [AddFont](features/graphics/drawing2d/text-fonts.md) ／ [WrappingLength](features/graphics/drawing2d/text-wrap.md) ／ [Alignment](features/graphics/drawing2d/text-align.md) ／ [LetterSpacing・LineHeight](features/graphics/drawing2d/text-spacing.md) ／ [Bounds・AdvanceBounds](features/graphics/drawing2d/text-bounds.md)
- 文字を装飾・解析する：[TextRuns](features/graphics/drawing2d/text-style.md) ／ [DrawTextRun](features/graphics/drawing2d/text-run.md) ／ [DrawGlyphRun](features/graphics/drawing2d/text-glyphs.md) ／ [BaseDirection](features/graphics/drawing2d/text-bidi.md) ／ [FontFeatures](features/graphics/drawing2d/text-features.md) ／ [COLR](features/graphics/drawing2d/text-color.md) ／ [CreateDetailedLayout](features/graphics/drawing2d/text-selection.md)

### アニメーション

**動きを見る（WebGPU または SVG）**：時刻を止め、スイッチのある見本では設定を切り替えて同じ瞬間を比べられます。

- 基本：[移動と拡大](features/animation/player.md) ／ [イージング](features/animation/easing.md) ／ [キーフレーム](features/animation/keyframes.md) ／ [コマの切り替え](features/animation/hold.md)
- 補間：[時間ベジェ](features/animation/timing.md) ／ [空間ベジェ](features/animation/path.md) ／ [Hermite](features/animation/hermite.md) ／ [回転](features/animation/rotation.md)
- 組み合わせ：[直列と並列](features/animation/sequence.md) ／ [時間差](features/animation/stagger.md) ／ [往復](features/animation/reverse.md) ／ [時間の再割り当て](features/animation/remap.md) ／ [ブレンド](features/animation/blend.md)

**1 ステップずつ値を読む（WebGPU 不要）**：時刻を進めて、再生状態や今回だけ届くイベントを確認します。

- 時刻と値：[透明度](features/animation/README.md) ／ [チャンネル](features/animation/channels.md) ／ [一時停止と中断](features/animation/controls.md) ／ [ループ](features/animation/loop.md) ／ [終端の値](features/animation/fill.md)
- ゲームと連携：[足音](features/animation/markers.md) ／ [待機へ戻る](features/animation/state-machine.md) ／ [同時入力](features/animation/transitions.md) ／ [着地の時刻](features/animation/state-events.md)

## 入力 Playground（WebGPU 不要）

[ジャンプのキー割り当てを変える](features/input/README.md)ところから始めます。キーボードがない場合も画面のキーや固定時間のボタンで試せます。

- **最初の入力**：[入力モニター](features/input/monitor.md) ／ [入力記録と更新](features/input/records.md)
- **デバイス別の操作**：[キーボード](features/input/keyboard.md) ／ [マウス](features/input/mouse.md) ／ [タッチ](features/input/touch.md) ／ [ペン](features/input/pen.md) ／ [ゲームパッド](features/input/gamepad.md)
- **操作と場面**：[Action と Binding](features/input/actions.md) ／ [半押し](features/input/threshold.md) ／ [WASD で移動](features/input/movement.md) ／ [デバイス選択](features/input/devices.md) ／ [Context](features/input/contexts.md) ／ [ポーズ](features/input/menu.md)
- **操作の認識**：[押下](features/input/press.md) ／ [長押し](features/input/hold.md) ／ [連続押し](features/input/multi-tap.md) ／ [同時押し](features/input/chord.md) ／ [順序入力](features/input/sequence.md) ／ [入力バッファ](features/input/buffer.md)
- **入力の加工と仮想コントローラー**：[デッドゾーン](features/input/correction.md) ／ [平滑化](features/input/smoothing.md) ／ [仮想スティック](features/input/virtual-stick.md) ／ [ピンチと回転](features/input/gestures.md)
- **キー設定と診断**：[キー変更](features/input/rebind.md) ／ [競合](features/input/conflicts.md) ／ [設定の保存](features/input/settings.md) ／ [記録と再生](features/input/replay.md) ／ [入力診断](features/input/diagnostics.md)

## オーディオ Playground（Web Audio）

「実行」で準備し、音量を下げてからパネル内のボタンで再生します。スライダーの設定は C# にも反映されます。WebGPU は不要です。

- 音源：[コインの効果音](features/audio/lessons/first.md) ／ [Clip と Voice](features/audio/lessons/clips.md) ／ [PCM と時間](features/audio/lessons/pcm.md) ／ [左右の出力](features/audio/lessons/stereo.md) ／ [WAVE](features/audio/lessons/wave.md)
- 再生：[一時停止と停止](features/audio/lessons/transport.md) ／ [シーク](features/audio/lessons/seek.md) ／ [繰り返し](features/audio/lessons/loop.md) ／ [終端](features/audio/lessons/endpoint.md) ／ [状態の観測](features/audio/lessons/snapshot.md)
- ミックス：[音量](features/audio/lessons/gain.md) ／ [BGM と効果音](features/audio/lessons/mixer.md) ／ [重ね鳴らし](features/audio/lessons/overlap.md) ／ [ボイスプール](features/audio/lessons/pool.md) ／ [クロスフェード](features/audio/lessons/crossfade.md) ／ [ポーズ中の決定音](features/audio/lessons/game.md)

## UI：操作から表示まで

[最初のボタン](features/ui/getting-started.md) → [設定画面の完成版](features/ui/tutorial.md) ／ [三つの完成例から選ぶ](features/ui/showcase.md)

## UI を作って学ぶ（WebGPU）

- 初級・設定画面：[1. 部品](features/ui/tutorial/screen.md) → [2. 配置](features/ui/tutorial/layout.md) → [3. イベント](features/ui/tutorial/actions.md) → [4. 状態](features/ui/tutorial/state.md) → [5. 音量](features/ui/tutorial/inputs.md) → [6. 部品化](features/ui/tutorial/reuse.md) → [7. 保存と取り消し](features/ui/tutorial/draft.md) → [8. 確認](features/ui/tutorial/navigation.md) → [9. アプリで起動](features/ui/tutorial/launch.md)
- 中級・[商品管理](features/ui/tutorial/products.md)：文具を絞り込み、並べ替えて詳細を開く。
- 応用・[ゲームメニュー](features/ui/tutorial/game.md)：HUD とポーズ画面をつなぐ。
- 構造：[子とスロット](features/ui/concepts/declarative.md) ／ [条件とリスト](features/ui/concepts/structure.md) ／ [関数](features/ui/functions.md)
- 見た目：[テーマとStyleの継承](features/ui/styling.md) ／ [上書きの優先順位を比較](features/ui/styling/scopes.md) ／ [テーマを切り替える](features/ui/styling/switching.md) ／ [部品別リファレンス](features/ui/styling/reference.md)
- 配置：[余白を変える](features/ui/layout.md) ／ [入力範囲](features/ui/concepts/layout.md)
- 状態：[保存と二重送信の防止](features/ui/concepts/state.md) ／ [共有と導出](features/ui/concepts/sharing.md) ／ [保持とリセット](features/ui/concepts/lifecycle.md)

## UI 部品の外観と Playground

[49 部品の一覧](features/ui/components.md)から、プロパティを変えて C# を確認できます。

- 基本と表示：[Button](features/ui/components/button.md) ／ [Text](features/ui/components/text.md) ／ [Image](features/ui/components/image.md) ／ [Icon](features/ui/components/icon.md) ／ [Rectangle](features/ui/components/rectangle.md) ／ [Separator](features/ui/components/separator.md) ／ [BusyIndicator](features/ui/components/busy-indicator.md) ／ [ProgressBar](features/ui/components/progress-bar.md) ／ [LineChart](features/ui/components/line-chart.md)
- 入力と選択：[Switch](features/ui/components/switch.md) ／ [CheckBox](features/ui/components/check-box.md) ／ [RadioGroup](features/ui/components/radio-group.md) ／ [ToggleButton](features/ui/components/toggle-button.md) ／ [Slider](features/ui/components/slider.md) ／ [RangeSlider](features/ui/components/range-slider.md)
- レイアウト：[Stack](features/ui/components/stack.md) ／ [Flex](features/ui/components/flex.md) ／ [Grid](features/ui/components/grid.md) ／ [Wrap](features/ui/components/wrap.md) ／ [Panel](features/ui/components/panel.md) ／ [SizedBox](features/ui/components/sized-box.md) ／ [ScrollView](features/ui/components/scroll-view.md) ／ [ScrollBar](features/ui/components/scroll-bar.md)
- 一覧とデータ：[ItemsRepeater](features/ui/components/items-repeater.md) ／ [ListBox](features/ui/components/list-box.md) ／ [TreeView](features/ui/components/tree-view.md) ／ [DataGrid](features/ui/components/data-grid.md)
- 切り替えと通知：[TabView](features/ui/components/tab-view.md) ／ [Expander](features/ui/components/expander.md) ／ [Menu](features/ui/components/menu.md) ／ [Dialog](features/ui/components/dialog.md) ／ [Toast](features/ui/components/toast.md)

## UI の操作と組み合わせ（WebGPU）

- 状態と操作：[保存と二重送信の防止](features/ui/concepts/state.md) ／ [通知と選択](features/ui/controls.md) ／ [音量と値の確定](features/ui/numeric.md) ／ [進捗バー](features/ui/media.md)
- 一覧：[色を選ぶ](features/ui/collections.md) ／ [スクロール](features/ui/scroll.md) ／ [1万行の仮想化](features/ui/virtualization.md)
- データ表示：[階層を開く](features/ui/tree-view.md) ／ [列を揃える](features/ui/data-grid.md) ／ [チャートの欠測と範囲共有](features/ui/charts/line-chart.md) ／ [軸と凡例](features/ui/components/line-chart.md#example-axes-and-legend) ／ [観測点の値表示](features/ui/components/line-chart.md#example-inspect-point)
- 表示の切り替え：[タブ](features/ui/tabs.md) ／ [メニュー](features/ui/menus.md) ／ [通知](features/ui/dialogs.md)
- 描画と配置：[矩形と円](features/graphics/drawing2d/shapes.md) ／ [グリッドの列を変える](features/composition/README.md)

## 値の変化を試す（WebGPU不要）

- WebGPU 不要：[バッファを順に返す](features/execution/README.md#example-buffer-return) ／ [処理の順番を組む](features/pipelines/README.md)
このグループはページ内の `preview` がC#の値とボタンをつなぎます。コード中の `preview.Text` は値の表示、`preview.Button` は押したときの処理です。

- [Tab と Enter で移動と決定を試す](features/ui/concepts/input.md)
- [Escape と Start で同じメニューを操作する](features/ui/tutorial/game.md#example-game-commands)
- [画面を描かずにクリックをテストする](features/ui/headless.md) ／ [WebViewの送信タイミングを調べる（開発用）](features/ui/webview.md)
- [Signalsの5例](features/signals/README.md) ／ [購読だけを止める](features/signals/async.md)
- [接続・切断](features/state-machines/README.md)
- [キーの割り当て](features/input/README.md) ／ [色の正規化](features/mathematics/README.md) ／ [画像の用途を区別する](features/resources/README.md)
- [実行の準備](features/execution/README.md) ／ [パイプラインをつなぐ](features/pipelines/README.md) ／ [診断引数](features/diagnostics/README.md)

## ブラウザーで直接開く

Wasmに対応したブラウザーを使います。WebGPUにはHTTPSまたはlocalhost、音声の開始には画面内のボタン操作が必要です。

- [設定画面を実行](../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html?settings)：通知と二つの音量を変更し、確認して保存（[完成版のコード](features/ui/tutorial/launch.md)）
- [標準ホストを実行](../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html)：灰色のボタンで終了（[説明とコード](features/ui/application-browser.md)）
- [入力とフォーカスを実行](../samples/Lumyte.Documentation.Runner/wwwroot/ui/browser/index.html)：クリックとTabを比較（[説明とコード](features/ui/browser.md)）
- [ポップアップを実行](../samples/Lumyte.Documentation.Runner/wwwroot/ui/browser/index.html?popups)：青い部分を右クリック（[説明とコード](features/ui/popup.md)）
- [ページ移動を実行](../samples/Lumyte.Documentation.Runner/wwwroot/ui/navigation-browser/index.html)：ホームから詳細へ移動（[説明とコード](features/ui/navigation-browser.md)）
- [ページとDIを実行](../samples/Lumyte.Documentation.Runner/wwwroot/ui/pages-browser/index.html)：共有する値と画面の寿命（[説明とコード](features/ui/pages-browser.md)）
- [画面遷移を実行](../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html)：[順次切り替え](../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html?sequential)・[共有要素の移動](../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html?same-content)と0.5秒ずつ進めて比較（[説明とコード](features/ui/transitions-browser.md)）
- [地図のタイルを切り替える](../samples/Lumyte.Documentation.Runner/wwwroot/maps/browser/index.html)：ズームによって表示される範囲の違いを調べる（[課題とコード](features/maps/browser.md)）
- [GPUの機能を実行](../samples/Lumyte.Documentation.Runner/wwwroot/graphics/browser/index.html)：対応機能と制限値を確認（[説明とコード](features/graphics/browser.md)）
- [文字の配置を実行](../samples/Lumyte.Documentation.Runner/wwwroot/graphics/text-browser/index.html)：付属フォントを使って描画（[説明とコード](features/graphics/text-browser.md)）
- [Web Audio の自動検証](../samples/Lumyte.Documentation.Runner/wwwroot/audio/browser/index.html)：自然終了・ループ・所有権の検査（[検証内容](features/audio/browser.md#手元での実行と検証)）
- [音声と実行基盤を実行](../samples/Lumyte.Documentation.Runner/wwwroot/audio/execution-browser/index.html)：処理の完了を確認（[説明とコード](features/audio/execution-browser.md)）

## 手元の環境が必要な例

- OSのウィンドウと文字入力：[Windows](features/platform/windows.md) ／ [Desktop](features/ui/desktop.md) ／ [IME](features/ui/text-editing.md)
- ネイティブの描画・音声：[Vulkanとwgpu](features/graphics/native.md) ／ [Direct3D 12](features/graphics/direct3d12.md) ／ [OpenAL](features/audio/openal.md)
- 外部プロセスと連携：[CEF](features/ui/webview-cef.md) ／ [リモート診断](features/diagnostics/remote.md) ／ [ゲーム側](features/diagnostics/ui-game.md) ／ [操作側](features/diagnostics/ui-operator.md)
- アプリ全体の[ヘッドレス検証](features/ui/headless.md)やネイティブ依存・フォントが必要な検証は、各ガイド末尾の手順に従ってください。

## 手元での実行と検証

[Runnerの実行方法](../samples/README.md)に従い、文書パスと例名を `#` でつないだIDを指定します。
たとえば最初のボタンを手元で検証するには次のコマンドを使います。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/getting-started.md#light --verify
```

以下は既存のアプリとローカル検証の実行IDです。プレビューを含む全IDはRunnerの `--list` で確認できます。

### animation

- [アニメーションのしくみ](features/animation/README.md) — `features/animation/README.md#timeline`
- [再生が終わったら待機へ戻す](features/animation/state-machine.md) — `features/animation/state-machine.md#state-machine`

### audio

- [AudioとExecution](features/audio/execution.md) — `features/audio/execution.md#workflow`
- [Audio：Browser](features/audio/browser.md) — `features/audio/browser.md#workflow`
- [Audio：Execution：Browser](features/audio/execution-browser.md) — `features/audio/execution-browser.md#workflow`
- [Audio：OpenAL](features/audio/openal.md) — `features/audio/openal.md#workflow`

### composition

- [Composition](features/composition/README.md) — `features/composition/README.md#workflow`

### development

- [CEF native選定probe（開発用）](features/development/cef-probe.md) — `features/development/cef-probe.md#workflow`
- [CEFのengine-free IPC fixture（開発用）](features/development/cef-helper.md) — `features/development/cef-helper.md#workflow`

### diagnostics

- [Diagnostics](features/diagnostics/README.md) — `features/diagnostics/README.md#workflow`
- [UI診断：Operator](features/diagnostics/ui-operator.md) — `features/diagnostics/ui-operator.md#workflow`
- [UI診断：ゲームAgent](features/diagnostics/ui-game.md) — `features/diagnostics/ui-game.md#workflow`
- [リモート診断](features/diagnostics/remote.md) — `features/diagnostics/remote.md#workflow`

### execution

- [Execution](features/execution/README.md) — `features/execution/README.md#workflow`

### graphics

- [Direct3D 12とWARP](features/graphics/direct3d12.md) — `features/graphics/direct3d12.md#workflow`
- [Graphics：Browser](features/graphics/browser.md) — `features/graphics/browser.md#workflow`
- [Graphics：Text：Parley：Browser](features/graphics/text-browser.md) — `features/graphics/text-browser.md#workflow`
- [Graphics：Vulkanとwgpu](features/graphics/native.md) — `features/graphics/native.md#workflow`

### input

- [Input](features/input/README.md) — `features/input/README.md#workflow`

### maps

- [Maps](features/maps/README.md) — `features/maps/README.md#workflow`
- [Maps：Browser](features/maps/browser.md) — `features/maps/browser.md#workflow`

### mathematics

- [Mathematics](features/mathematics/README.md) — `features/mathematics/README.md#public-api`

### pipelines

- [Pipelines](features/pipelines/README.md) — `features/pipelines/README.md#workflow`

### platform

- [Windowsウィンドウ](features/platform/windows.md) — `features/platform/windows.md#workflow`

### resources

- [音量を保存して次の起動で読み込む](features/resources/settings.md) — `features/resources/settings.md#save`

- [Resources](features/resources/README.md) — `features/resources/README.md#public-api`

### signals

- [Signals：非同期処理と購読の寿命](features/signals/async.md) — `features/signals/async.md#async-lifetime`

### state-machines

- [State machines](features/state-machines/README.md) — `features/state-machines/README.md#connection`

### ui

- [UI：Application：Browser](features/ui/application-browser.md) — `features/ui/application-browser.md#workflow`
- [UI：Browser](features/ui/browser.md) — `features/ui/browser.md#workflow`
- [UI：DIとMapPage](features/ui/pages.md) — `features/ui/pages.md#workflow`
- [UI：Desktopアプリケーション](features/ui/desktop.md) — `features/ui/desktop.md#workflow`
- [UI：Dialogと通知](features/ui/dialogs.md) — `features/ui/dialogs.md#workflow`
- [UI：Headlessアプリケーション](features/ui/headless.md) — `features/ui/headless.md#workflow`
- [UI：Navigation：Browser](features/ui/navigation-browser.md) — `features/ui/navigation-browser.md#workflow`
- [UI：Pages：Browser](features/ui/pages-browser.md) — `features/ui/pages-browser.md#workflow`
- [UI：Transitions：Browser](features/ui/transitions-browser.md) — `features/ui/transitions-browser.md#workflow`
- [UI：Windowsのテキスト入力](features/ui/text-editing.md) — `features/ui/text-editing.md#workflow`
- [UI：popupとfocus](features/ui/popup.md) — `features/ui/popup.md#workflow`
- [UI：presenceと画面遷移](features/ui/transitions.md) — `features/ui/transitions.md#workflow`
- [UI：スクロール](features/ui/scroll.md) — `features/ui/scroll.md#workflow`
- [UI：タブと折り畳み](features/ui/tabs.md) — `features/ui/tabs.md#workflow`
- [UI：ページ遷移](features/ui/navigation.md) — `features/ui/navigation.md#workflow`
- [UI：メニューとtooltip](features/ui/menus.md) — `features/ui/menus.md#workflow`
- [UI：レイアウト](features/ui/layout.md) — `features/ui/layout.md#workflow`
- [UI：入力と描画](features/ui/rendering.md) — `features/ui/rendering.md#workflow`
- [UI：固定長の仮想化一覧](features/ui/virtualization.md) — `features/ui/virtualization.md#workflow`
- [UI：実験的なCEF host](features/ui/webview-cef.md) — `features/ui/webview-cef.md#workflow`
- [UI：数値と範囲](features/ui/numeric.md) — `features/ui/numeric.md#workflow`
- [UI：画像と進捗](features/ui/media.md) — `features/ui/media.md#workflow`
- [UI：表と列の操作](features/ui/data-grid.md) — `features/ui/data-grid.md#workflow`
- [UI：選択と切り替え](features/ui/controls.md) — `features/ui/controls.md#workflow`
- [UI：関数コンポーネント](features/ui/functions.md) — `features/ui/functions.md#workflow`
- [UI：階層一覧](features/ui/tree-view.md) — `features/ui/tree-view.md#workflow`
- [UI：項目と単一選択](features/ui/collections.md) — `features/ui/collections.md#workflow`
- [WebViewの内部契約（開発用）](features/ui/webview.md) — `features/ui/webview.md#workflow`

## チャートの部品見本

- [ScatterChart](features/ui/components/scatter-chart.md)：観測したX/Yの組を独立した点として表示します。
- [ChartScale](features/ui/components/chart-scale.md)：複数のPlotへ共通のX/Y座標と描画領域を渡します。
- [LinePlot](features/ui/components/line-plot.md)：ChartScale内に、観測点を入力順に結ぶ線を描きます。
- [ScatterPlot](features/ui/components/scatter-plot.md)：ChartScale内に、観測した位置の点マーカーを描きます。
- [ChartLegend](features/ui/components/chart-legend.md)：系列の色・名前と、線や点の記号を表示します。

- [チャートのzoom／pan入力再生](features/ui/charts/line-chart.md#example-viewport-navigation)：通常のwheel・drag入力と明示的な範囲復帰を4段階で試します。
- [大量の折れ線データ](features/ui/charts/virtual-data.md#example-virtual-line)：10万点から可視範囲を抽出し、共通の仮想ページキャッシュと間引きを使って描画します。
- [多数のチャートの仮想スクロール](features/ui/charts/virtual-data.md#example-virtual-chart-list)：1,000行の仮想ListBox内で、行とチャートデータの二段階の仮想化を組み合わせます。

## 監視ダッシュボード

- [Lumyte Observatory](features/ui/charts/observatory.md#example-shop-observatory)：架空のショップの時系列・現在値・仮想イベントログを組み合わせます。

## 操作列と常設メッセージ

- [Toolbar／StatusBar](features/ui/recipes/toolbar-status.md#example-toolbar-status)：操作と件数の更新を試す。
- [Alert／MessageBanner](features/ui/recipes/persistent-messages.md#example-persistent-message)：通知を明示的に閉じ、再表示する。

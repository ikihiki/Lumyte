# Lumyte.UI.ControlPrimitives

標準と利用者作成の部品が共有する Element 基盤。構築 factory や UI ツリーへ置く Headless Widget は提供しない。

`ButtonElementBase<TWidget>` は最新の callback、普通のポインター・キー入力、capture、Automation と表示状態を共有する。実装側は `Click`、`ContentSlot`、レイアウト、描画を定義する。実行状態は Element ごとに独立する。

`SelectionElementBase<TWidget>` と `SliderInteractionElementBase<TWidget>` は選択・数値操作の共通実装を提供する。標準の色とマーク描画は Controls 側に置く。

装飾の子を入力対象として追加しない。独自部品が公開する宣言には適切な Role と Focusable を設定する。入力、ツリー更新と描画は既存 Surface の同期規則に従う。

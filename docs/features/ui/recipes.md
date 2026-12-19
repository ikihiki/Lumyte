# UI：レシピ集

完成させたい画面から選びます。リンク先の例は独立して試せます。

[小さな画面を一から作る](tutorial.md) ／ [完成例から選ぶ](showcase.md) ／ [部品だけを試す](components.md)

## 設定とフォーム

- [変更時だけ保存ボタンを有効にする](tutorial/draft.md#example-settings-draft)。編集中と保存済みを比較し、取り消しも試す。
- [同じカウンターを独立・共有させる](concepts/sharing.md#example-linked-counters)。
- [通知のオン・オフ](controls.md#example-notifications)をすぐに反映する。適用前に確認したいときは[チェックボックス](components/check-box.md)を使う。
- [音量を調整する](numeric.md#example-volume)。プレビュー中は表示だけを変え、操作を終えたときに保存する。
- [画質を一つ選ぶ](controls.md#example-try-radio-group)。選択キーから通信量の案内を作る。
- [設定内容を確認する](tutorial/navigation.md)。確認画面から戻っても入力を残す。

## データと移動

- [絞り込みと並べ替え](tutorial/products.md#example-products-detail)を組み合わせても選択を保つ。
- [ポーズ画面から設定へ](tutorial/game.md#example-game-settings)移り、ゲームの得点を変えずに表示を切り替える。
- [タイトルに戻る前に確認する](tutorial/game.md#example-game-title)。取り消したときは進行を残す。
- [商品一覧](data-grid.md#example-try-data-grid)を作る。行のキーを保存し、選択した商品の印を更新する。
- [資料フォルダー](components/tree-view.md)を開く。子の有無と読み込み処理を分ける。
- [1万行の候補](virtualization.md)を扱う。行高をそろえ、画面外の生成を減らす。
- [ページ間で設定を引き継ぐ](pages-browser.md)。共有サービスに保持した値を別ページから読む。

## 操作列と常設メッセージ

- [ToolbarとStatusBar](recipes/toolbar-status.md#example-toolbar-status)で操作と状態をまとめる。
- [AlertとMessageBanner](recipes/persistent-messages.md#example-persistent-message)で結果を残し、明示的に閉じる。

## 操作の結果を伝える

- 重要な操作の直前には[削除の確認](dialogs.md#example-try-dialog)。終了後は元の位置から操作を再開する。
- 返事の要らない完了報告には[通知](dialogs.md#example-try-toast)。履歴が必要なら履歴欄にも残す。
- 時間がかかる処理には[進捗バー](media.md#example-try-progress-bar)。総数がまだ分からなければ[処理中表示](components/busy-indicator.md)にする。

[部品を見た目で探す](components.md) ／ [症状から調べる](troubleshooting.md)

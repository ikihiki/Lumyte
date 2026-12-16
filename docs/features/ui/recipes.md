# UI：レシピ集

完成させたい画面から選びます。リンク先の例は独立して試せます。

## 設定とフォーム

- [通知のオン・オフ](controls.md#example-notifications)をすぐに反映する。適用前に確認したいときは[チェックボックス](components/check-box.md)を使う。
- [音量を調整する](numeric.md#example-volume)。プレビュー中は表示だけを変え、操作を終えたときに保存する。
- [画質を一つ選ぶ](controls.md#example-try-radio-group)。選択キーから通信量の案内を作る。
- [設定内容を確認する](tutorial/navigation.md)。確認画面から戻っても入力を残す。

## データと移動

- [商品一覧](data-grid.md#example-try-data-grid)を作る。行のキーを保存し、選択した商品の印を更新する。
- [資料フォルダー](components/tree-view.md)を開く。子の有無と読み込み処理を分ける。
- [1万行の候補](virtualization.md)を扱う。行高をそろえ、画面外の生成を減らす。
- [ページ間で設定を引き継ぐ](pages-browser.md)。共有サービスに保持した値を別ページから読む。

## 操作の結果を伝える

- 重要な操作の直前には[削除の確認](dialogs.md#example-try-dialog)。終了後は元の位置から操作を再開する。
- 返事の要らない完了報告には[通知](dialogs.md#example-try-toast)。履歴が必要なら履歴欄にも残す。
- 時間がかかる処理には[進捗バー](media.md#example-try-progress-bar)。総数がまだ分からなければ[処理中表示](components/busy-indicator.md)にする。

[部品を見た目で探す](components.md) ／ [症状から調べる](troubleshooting.md)

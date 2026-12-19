# UI：部品カタログ

形と用途から部品を探せます。一覧は模式図です。

部品ページの見本を押すと、WebGPU 対応ブラウザーで C# が動きます。見出し右のコードアイコンでソースを開けます。
標準の63部品と地図（MapView）にはPlaygroundがあります。入力部品とフォーム・分割ペインの使い方は各ページの利用例も参照してください。
入力ホストが必要な部品の操作と実行環境は、各ページの検証手順で確認してください。
操作に応じて画面を変える方法は[状態とイベント](concepts/state.md)で扱います。親部品や専用ホストが必要な場合は、各ページのリンク先で試せます。キー操作は[入力対応ホスト](browser.md)で確認してください。

標準部品の「テーマ・スタイルのリファレンス」で、テーマ経由の設定、文字の継承、直接引数だけの範囲を確認できます。[部品別の対応一覧](styling/reference.md)と[テーマの詳しい使い方](styling.md)も参照してください。

[設定画面を作る](tutorial.md) ／ [使い分けのレシピ](recipes.md) ／ [API名で引く](api.md)

## 基本と表示

- [ボタン（Button）](components/button.md) — 保存や送信などの操作を実行します。
- [テキスト表示（Text）](components/text.md) — 編集しない文字を表示します。
- [画像（Image）](components/image.md) — 準備済みの画像を表示します。
- [地図（MapView）](map-view.md) — 地図をドラッグして移動し、ホイールやズーム欄で拡大・縮小します。
- [アイコン（Icon）](components/icon.md) — 小さな図形を決まった領域に収めて表示します。
- [矩形（Rectangle）](components/rectangle.md) — 色面を描きます。
- [区切り線（Separator）](components/separator.md) — 異なるグループを一本の線で分けます。
- [処理中インジケーター（BusyIndicator）](components/busy-indicator.md) — 残り時間や総数がまだ分からないことを示します。
- [進捗バー（ProgressBar）](components/progress-bar.md) — 完了量が分かる処理の進み具合を示します。

## チャート

- [折れ線チャート（LineChart）](components/line-chart.md) — 数値の組を線で結び、推移を比較します。
- [散布図（ScatterChart）](components/scatter-chart.md) — 観測したX/Yの組を独立した点として表示します。
- [チャート座標系（ChartScale）](components/chart-scale.md) — 複数のPlotへ共通のX/Y座標と描画領域を渡します。
- [折れ線プロット（LinePlot）](components/line-plot.md) — ChartScale内に、観測点を入力順に結ぶ線を描きます。
- [散布図プロット（ScatterPlot）](components/scatter-plot.md) — ChartScale内に、観測した位置の点マーカーを描きます。
- [チャート凡例（ChartLegend）](components/chart-legend.md) — 系列の色・名前と、線や点の記号を表示します。

## 入力と選択

- [スイッチ（Switch）](components/switch.md) — 通知など、切り替えると即座に反映される二択です。
- [チェックボックス（CheckBox）](components/check-box.md) — 独立した項目の確認や複数選択に使います。
- [ラジオボタン（RadioGroup）](components/radio-group.md) — 候補のうち一つだけを有効にします。
- [ラジオボタンの選択肢（RadioButton）](components/radio-button.md) — RadioGroup の中で一つの候補を表します。
- [トグルボタン（ToggleButton）](components/toggle-button.md) — お気に入りのように、押した後も選択が残るボタンです。
- [スライダー（Slider）](components/slider.md) — 音量のような値を範囲から選びます。
- [検索する（SearchBox）](components/search-box.md) — 入力欄、検索ボタン、クリアボタンを組み合わせた検索入力。
- [複数のタグを入力する（TagInput）](components/tag-input.md) — 追加用の入力欄と削除ボタン付きのタグ群を組み合わせる。
- [階層位置を示す（Breadcrumb）](components/breadcrumb.md) — 現在位置までの経路を順序付きで表示する。
- [ページを切り替える（Pagination）](components/pagination.md) — 前・次と有限個のページボタンを表示する。
- [手順と進捗を示す（Stepper）](components/stepper.md) — 順序付きの手順を表示し、現在位置の変更を通知する。
- [色・透明度（ColorPicker）](components/color-picker.md) — RGBA成分を編集し、市松模様で透明度を確認します。
- [範囲スライダー（RangeSlider）](components/range-slider.md) — 価格帯など、下端と上端を一つの範囲として操作します。
- [数値入力（NumericBox）](components/numeric-box.md) — 金額や倍率をキーボードから正確に指定します。
- [テキストボックス（TextBox）](components/text-box.md) — ユーザーが編集できる文字列を扱います。
- [複数行入力（TextArea）](components/text-area.md) — 改行を含む説明文やコメントを編集します。
- [パスワード入力（PasswordBox）](components/password-box.md) — 本文を伏せて入力します。
- [入力候補（Autocomplete）](components/autocomplete.md) — 入力に応じて候補を絞り、選択します。
- [日付入力（DatePicker）](components/date-picker.md) — 日付を入力して選択します。
- [時刻入力（TimePicker）](components/time-picker.md) — 時刻を入力して選択します。
- [IME候補（ImeCandidateView）](components/ime-candidate-view.md) — 変換中の候補一覧をアプリ側で表示します。

## レイアウト

- [縦並び・横並び（Stack）](components/stack.md) — 設定の項目を順番に並べます。
- [余白の分配（Flex）](components/flex.md) — 限られた幅を子に分けます。
- [グリッド配置（Grid）](components/grid.md) — 項目名と値を複数行で揃えます。
- [折り返し配置（Wrap）](components/wrap.md) — タグなどを幅に収まるだけ一行に並べます。
- [重ね合わせ（Panel）](components/panel.md) — 背景の上にラベルなどを重ねます。
- [サイズ指定（SizedBox）](components/sized-box.md) — 余白や固定寸法の領域を確保します。
- [スクロール領域（ScrollView）](components/scroll-view.md) — 決まった大きさの枠で長い内容を表示します。
- [スクロールバー（ScrollBar）](components/scroll-bar.md) — 表示領域の位置を別の部品から変更します。

- [分割ペイン（SplitView）](components/split-view.md) — ペインの境界を操作して領域を分配します。

## フォーム

- [入力項目（FormField）](components/form-field.md) — ラベル、入力欄、説明と検証結果をまとめます。
- [検証メッセージ（ValidationMessage）](components/validation-message.md) — 入力の検証結果を表示します。

## 一覧とデータ

- [項目の繰り返し（ItemsRepeater）](components/items-repeater.md) — 同じ形式を繰り返し、選択を必要としない一覧を作ります。
- [リストボックス（ListBox）](components/list-box.md) — 全候補を並べて比較し、一つを選択します。
- [コンボボックス（ComboBox）](components/combo-box.md) — 普段は選択結果だけを表示し、必要なときだけ候補を開きます。
- [ツリービュー（TreeView）](components/tree-view.md) — フォルダーとファイルなど、親子関係と開閉状態を示します。
- [データグリッド（DataGrid）](components/data-grid.md) — 商品名・価格・在庫を行と列で比較します。

## 切り替えと通知

- [タブ（TabView）](components/tab-view.md) — 同じ領域で複数の内容を切り替えます。
- [タブ項目（TabItem）](components/tab-item.md) — 一つの見出しと切り替え先の内容を組にします。
- [折り畳み（Expander）](components/expander.md) — 概要を残したまま補足を開閉します。
- [メニュー（Menu）](components/menu.md) — 保存と印刷のように複数の命令を並べます。
- [メニュー項目（MenuItem）](components/menu-item.md) — メニュー内の一つの命令、チェック項目、サブメニューへの入口です。
- [ツールチップ（Tooltip）](components/tooltip.md) — 入力を奪わず、操作の補足を一時表示します。
- [ポップアップ（Popup）](components/popup.md) — ある部品を起点として一時的な操作領域を開きます。
- [ダイアログ（Dialog）](components/dialog.md) — 削除など、続ける前に回答が必要な操作に使います。
- [ダイアログの中身（DialogContent）](components/dialog-content.md) — 見出し、本文、操作、閉じるボタンを分けて配置します。
- [通知（Toast）](components/toast.md) — 保存完了など、返事が要らない結果を知らせます。
- [通知の表示領域（ToastHost）](components/toast-host.md) — ToastController に追加した通知を画面に配置します。
- [ウェブビュー（WebView）](components/web-view.md) — Web コンテンツをアプリの中に組み込みます。

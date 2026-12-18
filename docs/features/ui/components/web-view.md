# UI：ウェブビュー（WebView）

アプリ内に Web ページを表示します。

## Playground

`width` と `height` で表示枠を調整できます。

枠は未接続の WebView の配置を示します。外部ページの描画には CEF が必要です。

## 基本の使い方

`WebView(session: session, automationName: "ヘルプ")` に所有側のセッションを渡します。[準備前の保留](../webview.md)は WebGPU なしで試せます。

[実装と検証手順](../webview-cef.md)。

## バリエーションを試す

[読み込み要求の例](../webview.md)で「準備完了」を二度押します。保留されていた要求が一度だけ送られ、送信数は 1 のままです。ブラウザーで試せるのは要求の受け渡しで、ページ本体の描画は [CEF 版](../webview-cef.md)で確認します。

## 状態とイベント

準備完了を待って要求を渡し、受信は `onWebMessageReceived` で扱います。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | Lumyte側の専用ThemeKeyなし。 |
| 継承と適用範囲 | Webページ内のCSS・文字・背景にはUIのThemeを自動適用しません。 |
| 個別指定・制限 | ページの配色はWeb側で定義します。アプリのテーマと同期する場合は、WebViewのメッセージ経路などで必要な値をページへ渡す設計にします。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `session` | null | Web 表示のセッション |
| `onWebMessageReceived` | null | 受信時の処理 |

## キーボードとアクセシビリティ

ページ内とアプリの間をキーボードで移動し、フォーカスが閉じ込められないか確認します。

## 注意点

実際の CEF 埋め込みには別プロセスとネイティブ環境が必要です。

## 関連項目

[Popup](popup.md) ／ [Text](text.md) ／ [使い方を組み合わせる](../webview-cef.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.WebView` の WebView 定義](../../../../src/UI/Lumyte.UI.WebView/Compose.WebView.cs)

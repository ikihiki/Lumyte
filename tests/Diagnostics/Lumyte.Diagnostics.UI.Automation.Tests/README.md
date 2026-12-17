# UI Automation Diagnosticsの検証

```sh
dotnet test tests/Diagnostics/Lumyte.Diagnostics.UI.Automation.Tests -c Release
```

閉じたJSON schema、権限・Actor/Sessionの分離、owner上の受付とAdvance、期限、Revision、Sequence再配送、Forget後の再実行禁止、artifact固定・範囲・保持・容量、Screenshot取消中の寿命を確認します。

LoopbackHandlerは別owner threadで通常のUI Dispatchを実行し、外側のDiagnostics JSONと型付きclientを使います。応答喪失時の同一要求再送、結果不明時の入力再利用禁止、hash不一致、catalog不一致も確認します。実transportの検証とは区別します。

[別プロセスHTTP／MagicOnionと実PNG](../../../docs/features/diagnostics/ui-game.md)／[実BrowserのHTTP Agent](../../../docs/features/ui/browser.md)

## 操作側動画の検証

CPU側の`VideoRecordingTests`はFFmpegなしで開始・通常停止・中断・最大時間・
観測失敗・時間補完を検証します。
実エンコード検証は任意依存を明示するため`LUMYTE_TEST_FFMPEG`未設定時にskipします。
`libvpx`対応の実行ファイルを指定してIntegrationプロジェクトを実行してください。

```sh
LUMYTE_TEST_FFMPEG=/absolute/path/to/ffmpeg dotnet test \
  tests/Diagnostics/Lumyte.Diagnostics.UI.Automation.Tests/Lumyte.Diagnostics.UI.Automation.Tests.Integration.csproj \
  -c Release --filter FullyQualifiedName~VideoEncodingTests
```

WebMの再デコードによるframe数・出力サイズ・初期色・終端色の確認、実際のwire envelopeを
通した録画と通常入力の併用、中断・起動失敗・不正PNG・hash不一致・保存先競合・
容量超過での一時出力回収を検証します。
画像fixtureとloopback通信を使うため、実GPU・実HTTPサーバー・実Browserでの検証とは区別します。

## 注釈と実行時情報

`ExecutionInfoTests`は通常入力の実座標（中心以外の指定点を含む）、実キー配送、
文字キーのRedacted化、Observe権限、Actor分離、Forget後の取得禁止を確認します。
`VideoAnnotationTests`は実フレームとのID・位置照合、DPI・レターボックス変換、
字幕への命令注入防止、未対応フレームでの枠の抑止、結果時刻の巻き戻り防止を確認します。
実FFmpeg検証は日本語字幕の画素、旧catalog拒否、Streamの1秒上限も確認します。

実TextBoxと入力接続を使う検証は`Lumyte.UI.TextEditing.Tests.Integration`の
`DiagnosticExecutionReportsRealTextAndKeyboardWithoutValuesAsync`です。
日本語・絵文字のFill、Backspace、Ctrl+A/Delete、Enter、Tabと実行情報の秘匿を確認します。
IMEによる変換や実OSの物理キーボード取得とは別の検証です。

`LUMYTE_TEST_VIDEO_OUTPUT`へ未作成のWebMパス、`LUMYTE_TEST_FFMPEG`へFFmpegを指定すると、
`RecordAnnotatedTextAndKeyboardAsync`で実Vulkan描画の注釈付き動画を出力します。
生成する`.execution.json`には値を含まない実行情報だけを保存します。

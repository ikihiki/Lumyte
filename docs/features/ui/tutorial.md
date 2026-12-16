# UI：設定画面を作る

通知と音量を設定して、変更内容を確認する画面を作ります。[完成例から試す](tutorial/launch.md)こともできます。
C# のラムダ式が読めれば始められます。プレビューには WebGPU が必要です。各回は単独で実行でき、前の回からの入力は引き継ぎません。

1. [最初の画面を作る](tutorial/screen.md) — 設定画面の見出しを作ります。
2. [文字とボタンを表示する](tutorial/actions.md) — 操作とその結果を区別します。
3. [配置と余白を整える](tutorial/layout.md) — 画面の外周、見出しと操作欄、二つのボタンの間に別々の余白を取ります。
4. [Signalで状態を管理する](tutorial/state.md) — 通知の有効・無効を一つの状態から表示します。
5. [入力部品を追加する](tutorial/inputs.md) — 通知と音量をそれぞれ専用の部品に置き換えます。
6. [部品を関数に分ける](tutorial/reuse.md) — 通知音と音楽で同じつまみを再利用します。
7. [確認画面に進む](tutorial/navigation.md) — 編集画面と確認画面を往復します。
8. [DesktopとBrowserで起動する](tutorial/launch.md) — 完成した画面をプレビューで操作し、ホストに移す場所を確認します。

## 実行できないとき

[WebGPU を使わない入力例](headless.md)でクリックの仕組みを試すか、[症状から調べる](troubleshooting.md)へ進みます。

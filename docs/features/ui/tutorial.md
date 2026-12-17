# UI：設定画面を作る

最初に完成版を触ってから、同じ設定画面を九つの段階で作ります。C# のラムダ式が読めれば始められます。

## 完成版で試す

通知をオンにし、下の音楽だけを変更します。「確認へ」で二つの音量を見比べ、「戻る」と「取り消す」の違いを試してください。

<!-- lumyte:example id=settings-tour kind=drawing2d -->
```csharp
var settings = new SettingsScreen();
return UiPreview.WithText(settings.Build);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(30, 51));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: settings-tour.");
example.MovePointer(new(240, 115));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: settings-tour.");
example.MovePointer(new(55, 149));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 3) throw new InvalidOperationException("Expected click 3: settings-tour.");
example.MovePointer(new(212, 119));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 4) throw new InvalidOperationException("Expected click 4: settings-tour.");
example.MovePointer(new(212, 149));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 5) throw new InvalidOperationException("Expected click 5: settings-tour.");
```

この画面は[最終回の SettingsScreen](tutorial/launch.md#画面と状態を共有する)です。設定はメモリー内にだけ残ります。
各回のコードは前回の続きですが、実行は独立しています。途中から試すときも入力や準備は不要です。

## 作る順番

1. [画面を部品に分ける](tutorial/screen.md) — まずは文字だけを置く。
2. [項目名と値を揃える](tutorial/layout.md) — 縦の画面に横の行を入れる。
3. [ボタンで通知を切り替える](tutorial/actions.md) — クリックを Signal に書き込む。
4. [一つの状態で二か所を変える](tutorial/state.md) — 同じ状態をスイッチと説明で読む。
5. [音量を調整する](tutorial/inputs.md) — 数値とつまみを同期する。
6. [二つの音量を部品化する](tutorial/reuse.md) — 部品を共有し、値は別に持つ。
7. [編集中と保存済みを分ける](tutorial/draft.md) — 変更の有無を計算し、取り消しを作る。
8. [確認してから保存する](tutorial/navigation.md) — 編集値を残して表示を切り替える。
9. [Desktop と Browser で起動する](tutorial/launch.md) — 画面はそのままホストを交換する。

## 実行できないとき

描画には WebGPU が必要です。使えない環境でも初期画像とコードを読めます。
[描画なしで入力を試す](headless.md) ／ [症状から調べる](troubleshooting.md) ／ [別の題材を探す](showcase.md)

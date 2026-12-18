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
// Review, return, discard, then edit again and confirm the save.
foreach (var point in new System.Numerics.Vector2[] { new(32, 51), new(240, 115), new(55, 150), new(212, 119), new(212, 150), new(270, 115), new(55, 150), new(58, 119) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 8) throw new InvalidOperationException("Not all controls responded.");
```

この画面は[最終回の SettingsScreen](tutorial/launch.md#画面と状態を共有する)です。設定はメモリー内にだけ残ります。
第 8 回ではこの完成版で確認と保存を試し、第 9 回では同じ画面を独立したアプリとして起動します。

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

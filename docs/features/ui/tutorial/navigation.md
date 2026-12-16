# UI：8. 確認してから保存する

設定画面を作る · 8 / 9

保存前に入力内容を見直せるようにします。編集中の値を条件分岐の外側に残すことがポイントです。

## 操作と結果

通知をオンにして「確認へ」→「戻る」。値が残っています。「取り消す」でオフへ戻します。次は音楽を変え、「確認へ」→「保存」を押します。

<!-- lumyte:example id=settings-navigation kind=drawing2d -->
```csharp
var settings = new SettingsScreen();
return UiPreview.WithText(settings.Build);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(32, 51), new(55, 150), new(212, 119), new(212, 150), new(270, 115), new(55, 150), new(58, 119) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 7) throw new InvalidOperationException("Not all controls responded.");
```

## コードの読み方

前回の保存ボタンは `review.Value = true` に変更します。確認側の「戻る」は表示だけ、「保存」は保存値と表示の両方を変えます。編集側の「取り消す」は編集値を最後の保存値に戻します。

ここでは同じ画面の中で子を入れ替えています。履歴や別のページ寿命が必要なら [RequestNavigate](../navigation.md) を使います。

## 編集と確認を切り替える

`Build` の中で画面を選びます。次の抜粋では、戻る処理が編集値を消さないことに注目してください。

```csharp
ActionButton("保存", () => { saved.Value = draft; review.Value = false; }),
ActionButton("戻る", () => review.Value = false)
```

[共通クラスの全コード](launch.md#画面と状態を共有する)で、`Signal` の宣言と二つの `Volume` がどこに残っているか確認できます。

## チャレンジ：確認のたびに音量が初期化されたら？

<!-- docs:hint -->

編集用の UI がツリーから外れる瞬間を考えます。

<!-- docs:answer -->

音量はスライダーの中ではなく、編集と確認を切り替える親の `SettingsScreen` に持たせます。次の回ではこのクラスをそのまま使います。

<!-- docs:end -->

## 学習を続ける

[前へ：編集中と保存済みを分ける](draft.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：Desktop と Browser で起動する](launch.md)

# UI：監視ダッシュボードのデモ

架空のオンラインショップを監視するサンプルです。実サービスや個人情報へ接続せず、全データをローカルで生成します。
現在値、時間軸を揃えた折れ線、仮想ListBoxのイベントログを組み合わせています。

## 実行

<!-- lumyte:example id=shop-observatory kind=drawing2d -->
```csharp
using Lumyte.Documentation.Examples.Observatory;

return ObservatoryDashboard.Create(streaming: true);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0 || example.Snapshot.Position.X != 0)
{
    throw new InvalidOperationException("The monitoring sample must record the initial streaming view.");
}
```

## シナリオと単位

時刻は実際の日時ではなく、開始からの分:秒です。15分のシナリオを使います。
3:00にセール開始、6:00にDB接続プールが飽和、9:00に4台から8台へ拡張、12:00に回復します。
0:00から自動再生し、生成器が到達時刻まで追加した観測だけを表示します。未来の折れ線とイベントは表示しません。
リクエストは毎秒件数、遅延はms、エラー率は全リクエストに占める5xxの割合です。
p50・p95・p99は合成した指標であり、実リクエスト群から計算した分位点ではありません。

## 構成と制限

`ShopScenario` はseedと秒から同じ観測を生成し、時計・取得順序・UIに依存しません。
`ReplayClock` は明示的な再生位置を保持します。
折れ線は索引付き系列を使い、イベントログは固定高行の仮想化を使います。
15分・1秒粒度のデモです。実データ接続、アラート配信、任意のパネル編集、性能保証はありません。

[生成機構と実装順](../../../observatory-plan.md) ／ [チャートの仮想化](virtual-data.md)

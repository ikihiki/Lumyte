# 東京駅周辺の実地図を表示する

[同梱データ](browser.md)と異なり、ここからは手元の PC で外部サービスに接続します。タイルの座標と表示したい要素を選ぶスタイルは別のものです。まず初期スタイルで水域と道路を探し、次に同じ地点で情報量を変えます。

## 1. 通信とフォントを用意する

[開発環境](../../development-environment.md)に加えて、デスクトップの描画環境、日本語を含むフォントのファイル、HTTPS 接続が必要です。[配信条件](https://openfreemap.org/tos/)を確認し、OpenFreeMap・OpenMapTiles・[OpenStreetMap contributors](https://www.openstreetmap.org/copyright) の帰属表示は残してください。ネットワークを使わない場合は[ローカル版](README.md)を選びます。

## 2. 表示する

リポジトリのルートで、フォントのパスを手元のものに置き換えます。外部への接続を選ぶ引数が `--openfreemap` です。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font "/path/to/font.ttf"
```

東京駅を中心に、ドラッグで移動、ホイールで拡大します。各ズームレベル 12〜14 で登録済みの 5 × 5 タイルだけが対象です。範囲外が背景になるのは通信障害とは限りません。最初の位置に戻して比べてください。

## 3. 同じ場所を見比べる

- 建物や地名も見るには末尾に `--map-detail Dense --stroke-method GpuPatches` を追加します。日本語だけが抜ける場合はフォントの収録文字を確かめます。
- スタイルの読み込みを試すには代わりに `--map-detail MapLibre --scene-viewport` を追加します。対応範囲は[スタイルの検討資料](../../design/maplibre-vector-coverage.md)を参照してください。
- タイルが届いたかと正しい画素が描けたかは別です。`headless` の結果だけで表示を判定せず、[実地図の検証記録](../../maps/openfreemap-verification.md)と[実行コード・計測手順](README.md#手元での実行と検証)を参照してください。

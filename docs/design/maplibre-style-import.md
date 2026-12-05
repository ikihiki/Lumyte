# MapLibre Style v8の読込み

`Lumyte.Maps.MapLibreStyle.Parse`はMapLibre Style Specification v8の
単一vector source・リテラル値による2D subsetを既存`MapStyle`へ変換します。
MapLibre Native/GL JSを組み込む実装ではなく、完全互換ではありません。

```csharp
MapStyle style = MapLibreStyle.Parse(
    File.ReadAllText("style.json"),
    schemaId: tileSet.SchemaId,
    version: "style-content-revision-1",
    sourceId: "openmaptiles");
// 既存MapSessionのstyle引数へ渡す。
```

- `version: 8`、必須`sourceId`の`type: vector`を検査します。
  `schemaId`と内容revisionはアプリ側で固定してください。
- `source-layer`をMVT layer名へそのまま接続し、可視layerはすべて同じsourceを要求します。
  `sources`内のURL/TileJSON/tiles、glyphs、spriteを取得しません。
  HTTP取得は既存`Lumyte.Maps.Http`等で別途設定してください。
- `background`（先頭・単一・全zoom）、`fill`、`line`、`circle`に対応します。
  背景なしは透明、色なしは黒、opacityなしは1です。
- `*-color`は`#RGB`/`#RGBA`/`#RRGGBB`/`#RRGGBBAA`、
  `black`/`white`/`red`/`transparent`に対応します。
  `*-opacity`を色のalphaへ乗算します。
- `line-width`、`line-cap`、`line-join`、`line-miter-limit`、
  正の偶数長（2～32要素）の`line-dasharray`、`circle-radius`に対応します。
  dashは線幅単位から論理pixelへ変換します。
  lineは線形状とpolygon輪郭、fillはpolygon、circleはpointを描きます。
- `minzoom`はinclusive、`maxzoom`はexclusiveです。実カメラ範囲は0～22です。
- legacy filterの`==`/`!=`/`in`/`!in`/`has`/`!has`と
  `all`/`any`/`none`、特殊keyの`$type`に対応します。
  数値はMVTの数値型にまたがって比較し、文字列・booleanへ暗黙変換しません。
  `$id`は未対応です。JSONの寿命に依存しないpredicateへ変換します。
- `layout.visibility: none`のlayerは無描画として読み飛ばします。
  残りのlayer順を保持します。id重複は拒否します。
- 入力は4 MiB文字、JSON深度32、layer数4096までです。
  描画・tile取得の予算と停止契約は既存sessionに従います。

## 未対応

式（`get`/`match`/`step`/`interpolate`等）、旧式zoom stops、symbol/text/icon、
raster、terrain、hillshade、fill-extrusion、複数source、pattern、gradient、
transition、feature-state、CSSのrgb/hsl色指定などは未対応です。
未知の可視layer・paint・layout・root propertyを黙って無視せず拒否します。
`name`/`metadata`と初期camera情報は保存・適用しません。
オンラインの既製スタイル（OpenFreeMap Liberty等）がそのまま表示できるとは主張しません。

## 検証

```sh
dotnet run --project build -c Release -- --target Test --project tests/Maps/Lumyte.Maps.Session.Tests
```

importの値・順序・拒否条件に加え、既存sessionでfilterを適用した記録数を検査します。
GPU、Browser、NativeAOTでの実表示確認とは別です。

仕様: <https://maplibre.org/maplibre-style-spec/>

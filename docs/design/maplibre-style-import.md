# MapLibre Style v8の読込み

`Lumyte.Maps.MapLibreStyle.Parse`はMapLibre Style Specification v8の
単一vector source・リテラル値および対応済み式による2D subsetを既存`MapStyle`へ変換します。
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
  CSS色名、`transparent`、従来形式の`rgb()`/`rgba()`/`hsl()`/`hsla()`に対応します。
  `*-opacity`を色のalphaへ乗算します。
- `line-width`、`line-cap`、`line-join`、`line-miter-limit`、
  正の偶数長（2～32要素）の`line-dasharray`、`circle-radius`に対応します。
  dashは線幅単位から論理pixelへ変換します。
  lineは線形状とpolygon輪郭、fillはpolygon、circleはpointを描きます。
- `minzoom`はinclusive、`maxzoom`はexclusiveです。実カメラ範囲は0～22です。
- legacy filterの`==`/`!=`/`in`/`!in`/`has`/`!has`と
  `all`/`any`/`none`、大小比較と特殊keyの`$type`/`$id`に対応します。
  数値はMVTの数値型にまたがって比較し、文字列・booleanへ暗黙変換しません。
  JSONの寿命に依存しないpredicateへ変換します。
- `layout.visibility: none`のlayerは無描画として読み飛ばします。
  残りのlayer順を保持します。id重複は拒否します。
- 入力は4 MiB文字、JSON深度32、layer数4096までです。
  描画・tile取得の予算と停止契約は既存sessionに従います。

## 式とデータ駆動paint

`MapStyleExpression.Parse`はJSONとは独立した式をコンパイルします。
`get`/`has`/`id`/`geometry-type`/`zoom`、型変換・型assertion、
比較・算術・論理、`case`/`match`/`coalesce`、`step`、
linear/exponentialの`interpolate`、`let`/`var`、文字列結合・大文字小文字、
配列literal・要素取得・包含検査、`rgb`/`rgba`/`to-color`に対応します。
未知operator、不正arity、順序の壊れたstopはコンパイル時に拒否します。
式単体は64 KiB文字・深度32・1024 node、文字列出力は16384文字までです。
公式expression fixture全体の互換性は未検証です。

fill/line/circleの色・opacity、line幅・dash・cap/join/miter limit、
circle半径をfeatureと連続zoomで解決します。
旧式の非複合exponential/interval/categorical stopsも式へ変換します。
modern expression filterにも対応します。
同じ解決器を描画前の予算検査と実記録で使い、評価失敗はcanvas変更前に通知します。
現在はMapLibreのproperty既定値への自動fallbackではなく、明示的な例外です。
従来手書きAPIの厳密型属性条件は変更しません。
MVT layer名は特定のOSMスキーマの固定一覧ではなく、任意の非空名を保持します。

全項目の進捗は[2Dベクタースタイル対応台帳](maplibre-vector-coverage.md)で管理します。

## 未対応

未実装の式operator・複合旧式stops、symbol/text/icon、
raster、terrain、hillshade、fill-extrusion、複数source、pattern、gradient、
transition、feature-stateなどは未対応です。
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

### Prepared vector icons（限定）

MapLibreStyle.Parse(json, schemaId, version, sourceId, icons) の icons には、
アプリケーションが事前に作成した IReadOnlyDictionary<string, TextLayout2D> を渡せます。
値はfont/GPUに依存しないvector outline snapshotです。元dictionaryを変更しても返されたstyleは変化しません。

この入口は symbol のliteralまたは対応済み文字列式のicon-imageをcatalog名で解決し、
symbol-placement: point、icon-anchor（9方向）、icon-offset、
icon-padding、icon-allow-overlapを扱います。既定では中央anchor・衝突回避ありです。
icon-size（literal、非負、既定1）とicon-rotate（literal、clockwise degrees、既定0）を扱います。

これはsprite URL／PNG atlasの自動読込みではありません。
image型operator、icon token置換、式によるsize／rotation、icon paint、icon line placementは未対応でエラーになります。
文字列式では属性やzoomでprepared iconを選択できます。未登録名は省略し、非文字列結果はpreflightで拒否します。
ネットワーク取得や文字整形をRecord内へ追加しないためのprepared-resource入口です。

### Prepared point text（限定）

6引数のParseに、layer idをkeyにしたMapLibreTextCatalogのdictionaryを渡せます。
catalogには事前に整形済みのexact text-to-TextLayout2D、ordered font names、text sizeを指定します。
styleのtext-fontとtext-sizeはcatalog metadataに一致する必要があります。
既定font stackはOpen Sans Regular／Arial Unicode MS Regular、sizeは16です。

text-fieldのliteralまたは対応済み文字列式、point placement、text-anchor、
em単位text-offset、text-padding、text-allow-overlap、literal text-color／text-opacityを扱います。
未登録文字列は省略されます。font/glyphの自動取得や整形、文字折返しの再計算、
formatted text、iconとの同時配置、halo blur、line placementはまだ実装していません。
catalogは既に完成した配置を使うため、公式styleの全shaping設定との一致を保証するものではありません。


Prepared point textではliteral text-field内の{name} tokenを展開でき、missing属性は空文字列になります。
text-transformのnone／uppercase／lowercaseは整形済みcatalogの選択前に適用します。
catalogには変換後の文字列を用意してください。文字case変換の公式Unicode／locale差分試験は未完です。
literal text-halo-color／text-halo-widthにも対応し、text-opacityはfillとhaloの両方へ適用します。
haloはベクター輪郭strokeで近似し、MapLibreのSDFやblurとの画素一致は保証しません。


### Prepared line text（限定）

text symbol-placementのline／line-centerにも対応します。LineStringから、single-lineのprepared outlinesを線に沿って配置します。
lineはsymbol-spacing（literal、既定250 logical pixels）で反復、line-centerは中央に1候補です。
text-keep-upright（既定true）とtext-max-angle（既定45度、0..180）を扱います。
lineの場合はcenter anchorとoffset 0に限定し、他はエラーにします。
prepared drawingがglyph単位に分離されていることを前提とする近似です。
polygon境界への配置、公式のanchor選択やtile間のlabel連結、GPU画素一致は未検証です。


prepared point iconのoffsetはsizeで拡大してからicon-rotateで回転します。
anchor／glyph／paintに同じ変換を適用し、collisionとvisibility boundsも追従します。
size0は非表示です。cameraは回転なしで、rotation alignmentの完全互換とGPU比較は未検証です。

# 2D地図表現の対応範囲

OpenStreetMap Cartoと同じ画像やCartoCSSの互換性ではなく、Lumyteの共通2D描画へ地図表現を接続する。
既存のCanvas、PaintGraph、文字snapshot、ResourceManagerとVulkan等のbackendを使い、別rendererは追加しない。
独立した配色の`MapCartographicStyle.Create`を提供する。OSM Cartoからstylesheetやassetを読み込む機能ではない。

## 表現とデータ契約

- 道路階層・ズーム別表示: `MapStyleRule`の型付き属性条件、除外条件、半開zoom範囲を使う。線幅等の変更はzoom範囲別のpassで指定する。
- 交差点・縁取り: 同じ地物に複数のstyle passを使い、casingを全tileへ描いた後にinteriorを描く。
- 橋・トンネル: 原始OSMの`bridge`・`tunnel`等を属性へ残し、表層と別のpassに分ける。presetはtunnel→surface→bridgeの順。
- 高架や地下の任意の`layer`: 明示的な属性条件とpass順で設定する。presetは任意の数値layerを自動sortするものではない。
- 破線・点線: `MapDashStyle`の偶数個のon/off長と位相を論理pixelで指定する。輪郭内の頂点でphaseを引き継ぎ、別pathでは初期化する。
- 鉄道・水路・行政境界: 独立source layerと複数stroke／dash passを使う。
- 水面・土地利用・植生・公園・建物・空港面: polygonと穴を既存のNonZero塗りへ渡す。
- 面の輪郭: `geometryType: MapGeometryType.Polygon`を明示したstroke passを使う。旧来のstroke passはLineString専用のまま。
- gradient・画像pattern: `MapStyleLayer.Paint`へ既存`PaintGraph2D`を渡す。座標は論理pixelで、外部画像資源はホストが保持する。
- POI: 円、または`MapStyleLayer.Symbols`の任意の準備済みvector snapshotを使う。
- ラベル・道路番号・shield: `name`・`ref`等の文字列属性を`TextLayout2D`へ対応付ける。背景・記号・文字を一つのsnapshotにまとめれば、同じ衝突領域で扱える。
- 文字の縁取り: 全outlineのhaloを描いた後、全outlineを塗る。色と幅を指定できる。
- 点の文字: 各pointと論理pixel offsetで配置する。
- 線の文字: arc-length中心へ水平配置、またはglyph outlineごとに接線へ回転して配置する。
- 一方通行等の方向記号: `attributeName: "oneway"`等のcatalogへ矢印outlineを登録し、AlongLineと`keepUpright: false`でsource lineの向きを維持する。
- 長い道路の繰返し文字: `repeatDistance`を指定する。lineごとにphaseを初期化する。
- 曲線沿い文字: 一行のsnapshotだけを受理する。長さ不足、upright指定で裏返るglyph、隣接glyphの角度差45度超は候補を描かない。
- 面の文字: 外周中央高さのscanlineと全ringの交点から最長の内側区間を選び、穴の外側へanchorを置く。
- 衝突回避・優先度: `avoidCollisions`で余白・halo込みの画面上AABBを検査する。先に採用したpass／featureが優先する。

MVTへ渡す属性を落とすと、道路階層や構造物は描き分けられない。OSM XML/PBFの取り込み、geometry分類、タグの正規化は入力adapterの責務。
現行decoderの明示layerは`roads`、`railways`、`waterways`、`boundaries`（LineString）、`buildings`、`water`、`landuse`、`landcover`、`parks`、`aeroways`（Polygon）、`poi`（Point／MultiPoint）。
元のapplication schema identityは維持し、decode variantを更新する。未知のlayerやgeometry不一致を暗黙に受理しない。

## 使用例

```csharp
var road = new MapStyleLayer(
    "roads",
    new(1, 0.9f, 0.65f, 1),
    new StrokeStyle2D { Width = 5 },
    rule: new MapStyleRule(
        [new("highway", "primary")],
        minZoom: 12,
        excludedAttributes: [new("tunnel", "yes")]));
var rail = new MapStyleLayer(
    "railways",
    new(0.4f, 0.4f, 0.4f, 1),
    new StrokeStyle2D { Width = 2 },
    dash: new MapDashStyle([6, 4]));
var labels = new MapLabelStyle(
    preparedRoadNames,
    placement: MapLabelPlacement.AlongLine,
    avoidCollisions: true,
    haloWidth: 2,
    repeatDistance: 180);
MapStyle style = MapCartographicStyle.Create(schemaId, "v1", roadLabels: labels);
```

比較条件を固定する場合はstyle versionと同時に、入力tile hash、カメラ、viewport、DPI、font hashとfamily、catalogの文字列集合も固定する。

## 所有権と予算

文字の取得・shape・catalog構築は`Record`の外で行う。`Record`はフォントengineを呼ばず、既存の不変outline／paintを借用する。
新しいtileの文字列はホストが事前に準備する。動的font cache、sprite atlas loaderはこのAPIへ隠して追加しない。
CPU snapshot・style・font engine・画像patternの常駐領域はホストが別に管理する。

`MaxRecordingCpuBytes`の事前検査へ、dash断片、glyph命令とhalo、投影頂点、配置・衝突領域を含める。
破線は断片ごとの固定管理領域1,024byteに加え、元頂点ごとの可変path領域を計上する。これは64bit CLRの保守的な管理領域規約であり、process RSSやnative/GPU準備全体の上限ではない。
極小dash／repeat長による大量展開はcanvasを変更する前に拒否する。
`MaxLabelCandidates`は採用前候補の上限、`MaxLabels`は採用するラベル／記号の上限。候補上限超過は事前失敗、採用上限では後続候補を描かない。
繰返し文字では余裕を含めた候補数を事前予約する。所有外・短いline・衝突で棄却する候補も保守的に予約する。
衝突判定は単純AABB列であり、既定1,024採用の上限を持つ。大規模な空間indexや一定の処理時間は保証しない。

ラベル／記号はtileの所有外anchorを除外するが、文字全体をtile境界で切らずviewportでclipする。
準備済み文字／記号のbounds・offset・haloから保守的な余白を求め、fixed／finite／spatial共通で画面外ownerの重なりも記録する。
spatial需要にも同じ余白を適用し、追加tileを既存のMaxPendingTiles・常駐予算・fallback・LRUへ含める。巨大な余白で需要上限を超えた場合も部分走査せず既存のoverflow扱いにする。
所有判定は投影前のsource／owner tile座標で行う。整数pointはInt128の交差積比較、線／面のanchorもsource座標で計算し、cameraの浮動小数点丸めで半開境界が変わらないようにする。
同じfeatureのiconとtextを別passにすると互いを衝突対象にするため、組として扱う場合は一つのsnapshotにまとめる。

## 現時点で保証しないこと

- CartoCSS、Mapnik、PostGIS schema、OSM Carto全asset／全tag ruleとの互換性。
- 低zoomの海岸線・海陸面や一般化データの自動生成。面／画像を描画することと、正しい地理データを用意することは分ける。
- 字体・AA・画像の画素単位一致、完全な地図製品としての可読性、FPS。
- 最適なpolygon pole-of-inaccessibility、glyph全体のpolygon内収容、自己交差の修復。
- 複数anchorを探索して最大数を採用する配置solver、pan中の時間的な配置安定化、tileをまたぐfeature IDによる統合。
- COLR paint geometryや複数行の曲線沿いラベル。outline型snapshotだけを扱う。
- 数値layerの自動sort、線の平行offset、道路幅の連続zoom補間。明示pass・入力geometry・zoom範囲で設定する。

## 検証

`CartographicStyleTests`で属性・zoom・輪郭・破線予算・halo・衝突・候補数・線／面／曲線・記号・繰返しを検査する。
`MvtDecoderTests.CartographicLayers`で追加layerの型契約を検査する。
`MapVisualTests.CartographicDashHaloCollisionAndCurvedGlyphPixelsAsync`は、実Vulkan読戻しからdashのon/off、halo色とfill順、衝突除外、穴を避けるanchor、曲がったline・垂直line上のglyph内部と空隙、source方向を保つ矢印を独立した座標で確認する。
手作りの解析形状試験と、実OSM＋実フォントによる画像点検は別の証拠として扱う。

```sh
LUMYTE_MAPS_GPU_TESTS=1 VK_DRIVER_FILES=/usr/share/vulkan/icd.d/radeon_icd.json \
  dotnet run --project build -c Release -- --target Test --project tests/Maps/Lumyte.Maps.Session.Tests
```

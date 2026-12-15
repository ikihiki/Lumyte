# MapLibre 2Dベクタースタイル対応台帳

目標はLumyte自身の2D描画能力を拡張し、ベクタースタイルの全項目を扱うことです。
未対応項目を読み飛ばして網羅とみなさず、項目ごとの実装・試験・制限を管理します。
raster/terrain/hillshade/fill-extrusion等はこの2D目標の対象外です。

## 現行機能の優先順位と完了判定（2026-12-07 再監査）

現行公式の [Expressions](https://maplibre.org/maplibre-style-spec/expressions/)、[Layers](https://maplibre.org/maplibre-style-spec/layers/)、[Deprecations](https://maplibre.org/maplibre-style-spec/deprecations/) を再取得して確認。公式はproperty expressionsを推奨し、旧式functions／filtersは新規スタイルには非推奨としている。以下は機能単位の残件であり、履歴に残る画素比較未完を再実装項目に数えない。

### 必須：現行2D機能の不足（未完）

1. **動的文字準備・配置**：font stack／折返し／行間／字間のfeature・camera別準備と選択、縦書き、可変anchorごとのauto行揃え、線上icon-text-fit。現在は固定metadata一致と事前catalog中心。基本可読性・衝突・有界準備を検証するが、公式と同一の字形座標は要求しない。
2. **需要から資源更新までの統合**：表示・データ変更→必要glyph／sprite→取得／atlas生成→GPU採用と旧資源解放。個別のbounded APIは存在するが、自動更新の完了ではない。更新失敗・取消時に旧表示を維持し、終了時drainを保証する。
3. **実用ソース接続**：GeoJSON URL取得と有限・単一zoom指定に依存しない接続。既存のinline／明示tile機能を再実装せず、容量・取得・cache・shutdown契約を共有する。
4. **式・状態・装飾文字**：feature-state／global-stateと更新時の再評価、format等の装飾文字の準備・描画接続。MapStyleExpressionは未知operatorを拒否しており、単にoperator名を追加して接続完了とはしない。
5. **実行経路・時間変化**：通常／保持UIでのlayer opacity・blend接続、transition／画像crossfade。色差の精密一致は不要だが、機能そのものの欠落は残件。

各群の境界で関連全CPU suiteと実際に影響するGPU／Browser smokeを実行する。APIだけ・CPUだけで統合完了としない。上記は優先backlogであり、他の現行2D機能の網羅監査が完了したという宣言ではない。

### 任意：完成を妨げない差分

- exact pixels／glyph座標／曲線上の微小位置／AA／gamma／色域・公式goldenとの差分。
- 旧式filter・stops・identity・compositeの追加網羅、および通貨・locale・単位の列挙拡大。
- 既に使える角丸・blur・pattern・gradientの厳密な公式アルゴリズム一致。ただし欠落・破損・大きな継ぎ目・安全性違反は基本描画不良として修正する。

### 保留した旧式変更（検証未完）

00:16開始のcategorical legacy demandパッチは新しい必須群ではない。境界試験は1711成功／2失敗／GPU67スキップであり、検証済みにはしない。差分はnamed Git stash `Deferred optional legacy categorical demand: revised modern scope; two regression failures remain` に保存し、既存verified HEADへ戻した。失敗ログ `/tmp/lumyte-demand-categorical-fixed.log`。失敗は旧reject期待値との不一致だが、本スコープでは修正・追加網羅を優先しない。履歴のpending記載より本欄が優先。

## 描画基盤の統合確認

main `5b60f7f3`（静的SVG拡張、クリップunion、sRGBグラデーション補間）を取り込み済み。
既存MapLibre APIはそのまま利用可能で、追加の互換修正は不要でした。
Fallout TestでMaps Session 209件成功／GPU 7件スキップ、Maps 104件成功、Drawing2D 504件成功。
GPU画素一致・Browser表示検証や、SVG機能を利用した新しいMapLibreプロパティ対応は含みません。

## 仕様スナップショット

Source: <https://github.com/maplibre/maplibre-style-spec/blob/main/src/reference/v8.json>
SHA-256: `9e1224b669886868a4efb1239b2a615d4d1c55508a1b1a5ae011897af90b9889`

## Layerプロパティ

以下はスナップショットの全プロパティです。
「基本対応」は完全な仕様互換やGPU実表示確認を意味しません。
式対応はMapStyleExpressionの実装operatorに限定され、公式差分試験は未完です。

### fill

- `layout.fill-sort-key`: 制限付き（literal／数値式、source tile内で昇順・同値は入力順。GPU／公式bucket比較未検証）
- `layout.visibility`: 基本対応（literal／camera式 visible/none。属性依存は拒否、GPU比較未検証）
- `paint.fill-antialias`: 制限付き（literal／camera boolean式、default true。falseはnative FillPath maskをphysical pixel centerで判定し明示outlineを省略。paint filtering／clip samplingは保持、feature依存・legacy関数・公式edge比較未完）
- `paint.fill-opacity`: 基本対応（literal／対応済み式）
- `paint.fill-layer-opacity`: 制限付き（literal／camera数値式。IOpacityLayerCanvas2Dの実offscreenで全tile／featureを一度だけ合成、feature alphaの重なりを保持。RenderGraphCanvas2D対応、plain／retained UI canvasは非対応で描画前拒否。group数・logical総面積・CPU予約、Vulkan DPI1/1.5/2検証。global-state／transition／公式比較未完）
- `paint.fill-layer-blend`: 制限付き（pinned17 literal enum。標準DrawingRenderer2Dでisolated layer＋stable backdrop、premultiplied-linear COLRv1合成式を再利用。layer opacityとの順序保持。Sampled parent／IBlendLayerCanvas2D必須、plain／retained UI／legacy callback adapterは拒否。全modeのVulkan基本色oracle・DPI検証、sRGB色域／公式golden比較は未完）
- `paint.fill-color`: 基本対応（literal／対応済み式）
- `paint.fill-outline-color`: 基本対応（明示色literal／対応済み式、1 logical pixelの輪郭。既定境界AAとの仕様差分は未検証）
- `paint.fill-translate`: 基本対応（literal／zoom-only式、logical pixels。GPU画素比較は未検証）
- `paint.fill-translate-anchor`: 基本対応（literal map／viewport、回転なしcameraで同一軸）
- `paint.fill-pattern`: 制限付き（prepared raster catalogのliteral／feature・整数camera式／legacy identity・interval・categorical・composite、world位相反復・pixelRatio・独立fill-opacityとlegacy数値関数・translate追従。穴は既存nonzero windingでclip、明示image／coalesceはprepared名snapshotでfallback、欠損名はfill省略。outline併用は仕様上禁止、crossfade／SDF／公式位相比較未対応。Vulkanでsubregion・穴・透明度・移動・DPI1/2検証）
- `paint.fill-rounded-corner-distance`: 制限付き（literal／camera-only式、ground meters[0,40075017]。source vertexごとのMercator緯度・zoom換算、隣接辺の半長でtrimを制限するquadratic角丸、solid／pattern／outline共通path。buffer緯度clamp・最大65536頂点・事前CPU予約。tile切断辺の復元・厳密円弧・公式golden比較は未完）

### line

- `layout.line-cap`: 基本対応（literal／対応済み式）
- `layout.line-join`: 基本対応（literal／対応済み式）
- `layout.line-miter-limit`: 基本対応（literal／対応済み式）
- `layout.line-round-limit`: 制限付き（literal／feature・zoom式／legacy関数、有限非負ratio。浅いround joinをmiterへ変換、default1.05。native StrokeStyle2D.RoundLimitは既定0で既存描画を維持。bounds／gap envelope対応、Vulkan限定検証、公式比較未完）
- `layout.line-sort-key`: 制限付き（literal／数値式、source tile内で昇順・同値は入力順。GPU／公式bucket比較未検証）
- `layout.visibility`: 基本対応（literal／camera式 visible/none。属性依存は拒否、GPU比較未検証）
- `paint.line-opacity`: 基本対応（literal／対応済み式）
- `paint.line-layer-opacity`: 制限付き（literal／camera数値式。実offscreenで全tile／featureを一度だけ合成、線の重なりalpha保持。RenderGraph対応canvas限定、plain／retained UI非対応は描画前拒否。group数・logical総面積・CPU予約、Vulkan DPI1/1.5/2検証。global-state／transition／公式比較未完）
- `paint.line-layer-blend`: 制限付き（fillと同じ17 literal enum・isolated whole-pass合成。feature重なり後のgroup opacityとbackdrop blendを区別、標準RenderGraphパイプライン限定。全mode線画Vulkan oracle・DPI検証。plain／retained UI／legacy adapter・公式色差比較は未完）
- `paint.line-color`: 基本対応（literal／対応済み式）
- `paint.line-translate`: 基本対応（literal／zoom-only式、logical pixels。GPU画素比較は未検証）
- `paint.line-translate-anchor`: 基本対応（literal map／viewport、回転なしcameraで同一軸）
- `paint.line-width`: 基本対応（literal／対応済み式）
- `paint.line-gap-width`: 制限付き（literal／feature・zoom式、中央gap上限512、実線／破線／gradient／patternを二本のstrokeで描画。patternは共有centerline画像の中央をmask、Vulkan上下別色rowを検証。joint／cap／公式一致未完）
- `paint.line-offset`: 制限付き（literal／feature・zoom式、signed logical pixels、絶対値上限512。solid／dash／gradient／pattern共通、miter長を4倍で制限。patternの正負offsetはVulkan検証、公式joint／seam比較未完）
- `paint.line-blur`: 制限付き（literal／feature・camera式／対応済みlegacy関数、logical pixels[0,64]。nativeの16段階weighted width-mask近似をpaint前に合成、solid／dash／gap共通。単一stroke内の重なりalphaを保持、生成容量事前制限。Gaussian／公式gamma・butt端の接線方向blur・fragment間overlapの一致・transition未対応）
- `paint.line-dasharray`: 基本対応（literal／対応済み式）
- `paint.line-pattern`: 制限付き（prepared color catalog、文字列literal／feature・整数zoom式／legacy identity・interval・categorical・composite、widthは整数zoomで横周期・連続zoomで線幅、明示image／coalesce availability fallback、独立opacity・line-color無視、translate／blur・閉polygon ring。literal／feature・camera offset／gapは既存bounded miter、両bandで一つのcenterline画像を共有し中央をmask。source metricsがあれば開始phaseを保持、MVTはpath-local。全件preflight／Native座標・capacity上限。selected幅power-of-two2..512、SDF／crossfade／公式join・seam比較未対応、dash／gradient併用禁止）
- `paint.line-gradient`: 制限付き（validated inline GeoJSON lineMetrics:true／explicit prepared-source schema、pure line-progress色式を65 sampleで事前準備、original source fractionsをnativeへ転送。literal／feature・camera／legacy opacity、translate／blur／gap／offset、全件preflightと容量予約。generic MVTは拒否、dash／pattern併用は仕様上禁止。明示zoom0..16 tile clip・source fraction保持・buffer・有限登録／Session接続対応。URL／汎用source自動化・step厳密再現／公式比較は未完）

### circle

- `layout.circle-sort-key`: 制限付き（literal／数値式、source tile内で昇順・同値は入力順。GPU／公式bucket比較未検証）
- `layout.visibility`: 基本対応（literal／camera式 visible/none。属性依存は拒否、GPU比較未検証）
- `paint.circle-radius`: 基本対応（literal／対応済み式）
- `paint.circle-color`: 基本対応（literal／対応済み式）
- `paint.circle-blur`: 制限付き（solid circleのliteral／feature・camera式、normalized blur[0,64]、outer radius上限65536、fill/strokeを独立alphaで1pass合成。最大67-stop native radialによる内向きsmoothstep近似、色/opacity連動。Vulkanで2中心・blur0.5/1/2・DPI1/2検証、公式gamma/transition比較未完）
- `paint.circle-opacity`: 基本対応（literal／対応済み式）
- `paint.circle-translate`: 基本対応（literal／zoom-only式、logical pixels。GPU画素比較は未検証）
- `paint.circle-translate-anchor`: 基本対応（literal map／viewport、回転なしcameraで同一軸）
- `paint.circle-pitch-scale`: 制限付き（literal／camera式を厳密検証し保持。現在のpitch0・rotation-free 2D cameraではmap／viewportが同一平面、symbol autoも同一結果。傾斜／透視投影は未対応。Vulkan既存画素期待値でflat表示を検証）
- `paint.circle-pitch-alignment`: 制限付き（literal／camera式を厳密検証し保持。現在のpitch0・rotation-free 2D cameraではmap／viewportが同一平面、symbol autoも同一結果。傾斜／透視投影は未対応。Vulkan既存画素期待値でflat表示を検証）
- `paint.circle-stroke-width`: 基本対応（literal／対応済み式、外向きring、GPU一致未検証）
- `paint.circle-stroke-color`: 基本対応（literal／対応済み式、外向きring、GPU一致未検証）
- `paint.circle-stroke-opacity`: 基本対応（literal／対応済み式、外向きring、GPU一致未検証）

### background

- `layout.visibility`: 基本対応（literal／camera式 visible/none。属性依存は拒否、GPU比較未検証）
- `paint.background-color`: 基本対応（literal／camera式、任意のpainter順序・複数背景・zoom範囲。GPU比較未検証）
- `paint.background-pattern`: 制限付き（prepared raster catalogのliteral／整数camera式／legacy camera stops、world原点反復・pixelRatio・fractional zoom拡大・独立opacityとlegacy数値関数・順序／visibility・明示image／coalesce availability fallback。欠損名はpass省略、SDF／crossfade／公式位相比較未対応。Vulkanでsubregion反復・pan・alpha・DPI1/2実画素検証）
- `paint.background-opacity`: 基本対応（literal／camera式、任意のpainter順序・複数背景・zoom範囲。GPU比較未検証）

### symbol

- `layout.symbol-placement`: 制限付き（point icon/text、line／line-center textとrigid iconとline pair。LineStringのみ、反復または中心anchor。textはglyph追従／viewport、icon全体は剛体変換。pairは同一anchor＋独立optional判定、line fitting未対応）
- `layout.symbol-spacing`: 制限付き（prepared line text／rigid icon、literal／camera数値式、logical pixels最小1。候補容量予約と実配置で同じ解決値。line-centerの式・feature依存は拒否、公式配置履歴未検証）
- `layout.symbol-avoid-edges`: 制限付き（literal／camera boolean式、最終ink・halo・directional paddingがsource tile内に収まる配置のみ。空layerでもstrict事前検証、公式parent fallback／配置履歴比較未完）
- `layout.symbol-sort-key`: 制限付き（auto／sourceでliteral／feature・zoom数値式、同一pass内の全source tile／world copyを安定昇順。衝突時は低key優先、overlap時は高keyを後描画。typed数値／idを受理、viewport-y明示時はkey無効。同値は既存正規化順。公式bucket・履歴比較は未検証）
- `layout.symbol-z-order`: 制限付き（auto／viewport-y／sourceのliteral・camera enum、配置とpainterを分離し元anchor Yでpass全体を昇順描画。autoは明示key優先、viewport-yはkey無効。overlap／ignore-placementの現在値で切替。公式tie／履歴／bucket一致は未検証）
- `layout.icon-allow-overlap`: 制限付き（literal／camera式boolean、strict型検証。never／alwaysへ解決、明示icon-overlap優先。Vulkanズーム切替検証、公式配置履歴未検証）
- `layout.icon-overlap`: 制限付き（literal／camera式 never／always／cooperative。先行symbolのmodeを保持し協調衝突判定、明示値はallow-overlapより優先。paired／fit／可変anchor共通、Vulkan検証。公式配置履歴比較未完）
- `layout.icon-ignore-placement`: 制限付き（literal／camera式boolean、後続の衝突判定のみ抑制。自身の可視性と配置数・候補数上限は保持、Vulkan検証）
- `layout.icon-optional`: 制限付き（literal／camera boolean式、point／line pairのicon欠落／衝突時にtextを許可。point fit／可変anchorでも全pair候補を試してからfallback、camera式はpair必須。公式配置履歴比較未完）
- `layout.icon-rotation-alignment`: 制限付き（prepared point／rigid line iconのauto／map／viewport literal・camera式。lineは接線に沿う全体iconまたはviewport全体icon、pointはbearing／pitch0で同値。viewport-glyphはiconでは拒否、公式比較未完）
- `layout.icon-size`: 基本対応（prepared point／rigid line icon、literal／camera・feature式の非負scale。feature scale上限64）
- `layout.icon-text-fit`: 制限付き（literal／camera式 none／width／height／both、icon-anchorをfit中無視＋固定9方向／最大9可変text-anchor、text-offset／radial式・text scale／text rotation／sliceを含む独立icon rotation対応のpoint pair、prepared text boundsへfitting後icon/text-translateを独立適用（literal／camera式、fit寸法へは影響しない）。vector／color bitmap／明示profile付きhaloなしalpha-SDF、複数stretch区間へ比例配分しborder／内部固定領域を保持（候補ごとに最大1024分割）。content内枠をtext＋paddingへ合わせ外側装飾を保持。icon offsetはliteral／feature・zoom式をintrinsic icon-size倍で適用。icon halo／blurは拒否。SDFはraw linear view・明示range／contourが必要、準備済みcolorとの混在選択可。可変候補ごとにfit／衝突判定、全候補を試してからoptional fallback。Vulkan atlas描画検証、親Replay／retained回転・せん断でslice所有を維持（intrinsic slice icon-rotateのliteral／feature・camera式も対応）、公式比較未完）
- `layout.icon-text-fit-padding`: 制限付き（literal／camera式 top/right/bottom/left logical pixels、各[0,512]。zoom補間、fit対象軸のみ適用、出力寸法上限65536、変換／容量を描画前検証。feature依存は仕様に合わせ拒否。公式比較未完）
- `layout.icon-image`: 部分対応（literal／文字列式／明示image・coalesce availability fallback／legacy名関数をprepared vector／color raster／明示encoding付きalpha SDFから解決。SDFはraw linear view・range/contour指定・既存GPU完了lease必須、colorとの混在catalog選択可（異なるview／ownerを保持）。取得/PNG decodeは別API、upload自動化／transition・crossfade／公式layout bucket・pixel parity未完）
- `layout.icon-rotate`: 制限付き（prepared point／rigid line icon、literal／feature・camera式。line接線またはviewport軸に追加しoffsetも同時回転。vector／color／SDFのnative pixelsを検証、公式比較未完）
- `layout.icon-padding`: 制限付き（scalar／CSS順1〜4要素literal・feature／camera式、top/right/bottom/leftのscreen軸logical pixels各[0,512]。ink scale／rotationと独立、singleton／pair／fit／可変anchor共通。公式配置比較未完）
- `layout.icon-keep-upright`: 制限付き（rigid line map-aligned icon、literal／camera boolean、既定false。追加icon-rotate前に元線の方向を正規化。viewport／pointでは非適用、公式配置比較未完）
- `layout.icon-offset`: 基本対応（literal／feature・zoom pair式、icon-sizeで拡大後icon-rotateで回転するlocal offset。式は各軸512上限）
- `layout.icon-anchor`: 基本対応（literal 9 anchors、prepared icon bounds基準）
- `layout.icon-pitch-alignment`: 制限付き（literal／camera式を厳密検証し保持。現在のpitch0・rotation-free 2D cameraではmap／viewportが同一平面、symbol autoも同一結果。傾斜／透視投影は未対応。Vulkan既存画素期待値でflat表示を検証）
- `layout.text-pitch-alignment`: 制限付き（literal／camera式を厳密検証し保持。現在のpitch0・rotation-free 2D cameraではmap／viewportが同一平面、symbol autoも同一結果。傾斜／透視投影は未対応。Vulkan既存画素期待値でflat表示を検証）
- `layout.text-rotation-alignment`: 制限付き（prepared単一行textでauto／map／viewport／viewport-glyphのliteral・camera式。mapは線接線、viewportはanchor位置の全体label、viewport-glyphは線上glyph中心＋viewport軸。pointはbearing/pitch0でmapとviewport一致。公式曲線／縦書き／pitch比較未完）
- `layout.text-field`: 部分対応（literal／対応済み文字列式・共通token/transform compiler、明示feature／有限zoom demandから外部backend準備可能、application-shaped outlineまたは明示的に配置済みSDF glyph run catalogが必須。source/filter選択・live demand更新／font取得自動化は未完）
- `layout.text-font`: 部分対応（literal stackとprepared catalogの完全一致を検証。font取得・整形は外部）
- `layout.text-size`: 制限付き（prepared point／line・line-center outline／SDF runをliteral／camera・feature式でuniform拡縮。lineはglyph間隔・path適合もscale、0は非表示、feature scale上限64。再整形・公式glyph配置一致は未完）
- `layout.text-max-width`: 部分対応（literal em、prepared catalogの折返しmetadataと一致を検証。実整形はapplication backend。公式shaping／GPU比較未検証）
- `layout.text-line-height`: 部分対応（literal em、prepared catalogの行高metadataと一致を検証。実整形はapplication backend。公式shaping／GPU比較未検証）
- `layout.text-letter-spacing`: 部分対応（literal em、prepared catalogの字間metadataと一致を検証。backend対応必須。公式shaping／GPU比較未検証）
- `layout.text-justify`: 部分対応（literal left／center／right、prepared metadataと一致を検証。autoは固定point anchorからprepared具体alignmentへ解決。可変anchorのauto再整形は未対応。固定回転面のline／line-centerは接線方向でcenter、viewportのautoは固定anchorから解決。公式shaping／GPU比較未検証）
- `layout.text-radial-offset`: 制限付き（point、literal／feature・zoom式、em距離をanchor方向へ適用、text-offsetより優先。公式/GPU比較未検証）
- `layout.text-variable-anchor`: 制限付き（point、literal anchor列を最大9候補で順に試行。衝突・edge失敗時のみ次候補。fit pairも候補ごとにicon追従、Vulkan限定検証。公式配置履歴未検証）
- `layout.text-variable-anchor-offset`: 制限付き（point、literal anchor／em offset対を最大9候補。個別offsetは各軸512 local pixel上限、通常anchor列より優先）
- `layout.text-anchor`: 基本対応（point、literal 9 anchors、prepared bounds基準）
- `layout.text-max-angle`: 制限付き（literal／camera数値式、0..180度、prepared outline間のbend制限。feature依存は拒否、公式glyph配置比較未完）
- `layout.text-writing-mode`: 未対応
- `layout.text-rotate`: 制限付き（prepared point／line textのliteral・feature／camera式角度。lineはmap接線またはviewport軸に追加回転、glyph中心を保持。SDF pointとvector lineの0/90・DPIをVulkan検証。公式曲線／shaping／pitch比較未完）
- `layout.text-padding`: 制限付き（scalar literal／camera数値式、logical pixels[0,512]、point／lineの衝突・source edge判定。feature依存・配列は仕様に合わせ拒否、公式配置比較未完）
- `layout.text-keep-upright`: 制限付き（prepared line text、literal／camera boolean式、strict型検証。line方向とglyph単位方向判定へ適用、公式比較未完）
- `layout.text-transform`: 基本対応（literal／feature・camera式のnone／uppercase／lowercase。需要収集とimportで共通selector、未定義enum／非文字列は整形・描画前拒否。Invariant case、公式Unicode差分・GPU追加検証未完）
- `layout.text-offset`: 制限付き（point／line・line-centerのliteral／feature・zoom pair式、em→prepared local pixels各軸512上限。lineはXをpath距離へ、Yをglyph tangentのright-normalへ適用しtext-size追従。path容量超過は省略、公式配置比較未完）
- `layout.text-allow-overlap`: 制限付き（literal／camera式boolean、strict型検証。明示text-overlap優先、iconと共通の配置規則）
- `layout.text-overlap`: 制限付き（literal／camera式 never／always／cooperative。iconと同じ方向付き衝突規則、ignore-placement／候補・配置上限を保持。公式配置履歴比較未完）
- `layout.text-ignore-placement`: 制限付き（literal／camera式boolean、後続の衝突判定のみ抑制。配置数・候補数上限は保持、iconと共通の配置規則）
- `layout.text-optional`: 制限付き（literal／camera boolean式、point／line pairのtext欠落／衝突時にiconを許可。point fit／可変anchorでも全pair候補を試してからfallback、camera式はpair必須。公式配置履歴比較未完）
- `layout.symbol-height-offset`: 未対応
- `layout.symbol-height-anchor`: 未対応
- `layout.visibility`: 基本対応（literal／camera式 visible/none。属性依存は拒否、GPU比較未検証）
- `paint.icon-opacity`: 制限付き（vectorは明示icon-color併用、color raster／明示encoding SDFは独立opacity。literal／feature・zoom式。raster source alpha／SDF tint合成はVulkan画素検証、公式比較未完）
- `paint.icon-color`: 制限付き（prepared vectorまたは明示encoding SDFを単色maskとしてtint。混在catalogのcolor画像は元の色を保持。literal／feature・zoom式、SDF既定色black。SDFのrotation/DPI/opacityはVulkan画素検証。color bitmap tint／公式比較未対応）
- `paint.icon-halo-color`: 制限付き（prepared vectorの明示tint、または余白宣言付きSDF。混在catalogでは選択SDFのみに適用しcolor画像は単一pass。literal／feature・zoom式、icon-opacity適用。SDFのhalo→fill順序をVulkan検証、公式比較未完）
- `paint.icon-halo-width`: 制限付き（vector stroke近似、または余白宣言付きSDF contour拡張。literal／zoom・feature式、feature stroke幅上限512、point scale／pixelRatio補償。SDF宣言距離／余白超過は描画前拒否。Vulkan検証、公式比較未完）
- `paint.icon-halo-blur`: 制限付き（余白宣言付きSDFのみ（混在catalog選択可）、literal／feature・camera式の外向きlinear fade、logical pixels上限512。halo+fade全幅をsource paddingへ換算して描画前検証。native AA併用、Gaussian／vector icon／公式gamma比較未対応）
- `paint.icon-translate`: 部分対応（literal、rotation-free camera。式／公式GPU比較未検証）
- `paint.icon-translate-anchor`: 部分対応（literal、rotation-free camera。式／公式GPU比較未検証）
- `paint.text-opacity`: 制限付き（prepared point／line text、literal／feature・camera式、fill／haloへ独立適用。group opacity／公式比較未完）
- `paint.text-color`: 制限付き（prepared point／line text、literal／feature・camera式、strict色検証、公式比較未完）
- `paint.text-halo-color`: 制限付き（prepared point／line text、literal／feature・camera式、text-opacity適用。vector strokeとSDF内側alphaの差は未解消）
- `paint.text-halo-width`: 制限付き（point／line・line-centerのliteral／zoom・feature式、feature stroke幅上限512。scale補償でlogical幅維持、outline stroke近似または明示profile SDF contour拡張。glyph source padding超過は事前拒否、vector/SDFの輪郭内alpha差・公式比較未完）
- `paint.text-halo-blur`: 制限付き（明示encoding付きprepared SDF glyph runのみ、literal／feature・camera式、logical fade[0,512]。haloと合算したsource paddingを描画前検証。外向きlinear fadeでありGaussian／outline blur／公式gamma比較は未対応）
- `paint.text-translate`: 部分対応（literal、rotation-free camera。式／公式GPU比較未検証）
- `paint.text-translate-anchor`: 部分対応（literal、rotation-free camera。式／公式GPU比較未検証）

## 残作業の実装順

1. 式の公式fixture差分試験・エラー時の既定値・型検査・変数・文字列／配列操作・feature-state。
2. fillのoutline/pattern/translation、lineのoffset/gap/gradient/pattern/blur/sort、circleのstroke/blur/translation/sort。
3. symbolのtext-field/size/font/paint/anchor/offset/rotation/spacing/overlap、アイコン・sprite atlas、衝突／優先度。
4. 背景の順序・ズーム式、複数vector source・TileJSON取得・glyph/spriteの有界リソース連携。
5. Native/Browserの実表示・公式fixture／実スタイル比較、負荷／上限・停止・AOT/trim検証。

完了条件: 対象仕様の全項目に実装・回帰試験・実表示根拠があり、制限を明示した対応台帳に未対応が残らないこと。

## 式評価の資源境界

- 1回のEvaluateに8192ノード実行の独立budgetを設け、let/varの再展開による指数的な評価を途中で拒否します。
- feature由来を含む各ノードの文字列結果は16384文字まで。評価contextは呼出しごとに分離し、失敗後もbudgetを共有しません。
- 回帰試験: 深いlet/var再利用、連続したbudget超過、巨大feature文字列、通常のproperty取得。
- これは完全なメモリ会計・公式互換試験ではありません。既存のpreflight例外契約を維持し、既定値へのfallbackは未対応です。

## 旧式functionの配列値

- exponential／interval／categorical stopsの配列出力およびcategorical defaultをliteralとして保持します。line-dasharrayでズーム・属性別の旧式配列値を評価できます。
- 単一exponential stopは定数として扱います。数値stop入力は有限・昇順・重複なしを要求し、不正なpair形状や未実装のcomposite入力はimport時に拒否します。
- CPU試験は同等のmodern expressionと5ズームでdash描画コマンド数を比較します。公式エンジンとのピクセル一致やGPU表示試験ではありません。
- identity／composite functions、型不一致時の仕様どおりのdefault選択は未対応です。

## Polygon outline milestone

- MapStyleLayerにoutlineColor／OutlinePaintを追加し、同じpolygon pathをfill後に1 logical pixelでstrokeします。穴も輪郭対象です。
- importerのfill-outline-colorとfill-opacityを結合し、式／旧式functionの解決をpreflightと記録で共有します。
- 追加strokeのCPU予約は保守的に2倍計上し、予約不足時はcanvasへ出力する前に拒否します。
- CPU試験: API、import、alpha、zoom式、非fillへの指定拒否、予約不足時のatomicity。
- GPU試験にDPI=2の外周／穴境界／内部色チェックを追加しましたが、このcheckpointではGPU試験はskipです。MapLibreの既定AAフリンジ・fill-antialias切替・ピクセル一致は未対応／未検証です。

## Circle stroke milestone

- MapStyleLayerにcircleStrokeWidth／circleStrokeColor／prepared paintを追加。点の半径の外側へ幅を拡張するringをEvenOdd pathとして記録し、半透明fillの下へstrokeが重なる近似はしません。
- ringは4本のcubicによる円近似です。仕様の解析的円・AA／blurとのピクセル一致は未検証です。
- circle-stroke-width/color/opacityはliteral／対応済み式を受け入れ、stroke alphaはcircle-opacityから独立します。半径0はstroke幅が正の場合のみ許可し、従来の空point style拒否契約を維持します。
- CPU予約はstroke付きpointで保守的に倍増。予約不足はpreflightで拒否します。CPU試験はAPI・import・式・独立alpha・ring-only・不正width・予約不足のatomicityを確認します。
- GPU pixel試験へring／fill／外側のチェックを追加しましたが、このcheckpointではGPUはskipです。

## Filter composition milestone

- all／any／noneごとに子predicateをcompileし、legacy property条件とmodern expressionを混在可能にします。短絡評価と型付き比較を保持します。
- expression-onlyの比較、計算されたhasキー、boolean constantも扱います。非boolean結果は黙ってfalseにせずpreflightで例外にします（公式のdefault fallbackとは異なる既存契約）。
- filter JSONは65536文字、logical treeは1024ノード、各expression leafは既存のcompile/evaluation上限を適用します。style JSONのdepth上限も維持します。
- CPU回帰試験: nested mixed構成、none、短絡時の無効算術スキップ、constant、computed has、非booleanのatomic failure、tree上限。公式style-specとの差分検証は未完です。

## Legacy composite function checkpoint

- zoom/value形式のstopsをzoom groupごとのproperty functionに変換し、group間をzoom補間します。categorical／interval／exponentialの既存評価器と配列literal保護を再利用します。
- 単一zoom group、categorical配列値と既定値を5段階zoomで明示式と比較するCPU recording試験を追加。Session 127 passed / GPU 7 skipped。
- zoomは有限の0..24、group順序は昇順、property必須。既存の式サイズ・評価量制限を維持します。
- 公式reference differential fixture、全出力型のzoom補間互換、property型不一致時の仕様既定値fallback、identity function、GPU画素比較は未完です。描画propertyの網羅数を増やしたものではありません。

## Legacy identity function checkpoint

- 対応済みの数値・色・line-cap／line-joinにproperty identityを追加。数値文字列の暗黙変換をせず、欠落／型不一致は明示defaultまたはproperty既定値へfallbackします。色は既存to-color、enumは許可値matchで評価します。
- property欠落／非文字列／空文字列はimport時に拒否。既存のcompile／評価量上限とpreflight atomicityを維持します。
- CPU Session 135 passed / GPU 7 skipped。numeric attribute選択・欠落・型不一致・default・不正propertyを試験。色／enumの公式差分試験、範囲外値の仕様fallback、array identityは未完です。

## Geometry translation checkpoint

- MapStyleLayer.Translationを公開APIへ追加。fill／outline、line／dash、circle／strokeの投影座標をlogical pixelsで平行移動します。色等の式評価後にも値を保持します。
- viewport clipは固定し、tile ownership clipは同じoffsetで移動して隣接ownerの境界を維持します。visibility／tile-demand marginにもoffsetの最大絶対値を反映し、既存のtile／world-copy／CPU予約上限を適用します。
- importerはliteral 2要素のみ。map／viewport anchorは回転なしのMapCameraで同じ座標軸です。translate式、回転camera、translated tile seam／parent fallbackのGPU画素検証は未完です。
- Session 143 passed / GPU 7 skipped。signed import（3 layer型）、不正要素数／非有限offset／anchor拒否、実recordingのcircle center移動、host transform不変を確認しました。GPU表示一致は主張しません。

## Zoom-only translation expression checkpoint

- MapStyleExpression.IsFeatureConstantでliteral内部を除くfeature参照を検出し、translateではget／has／id／geometry-typeに依存する式をimport時に拒否します。未使用branch内の参照も拒否し、tile ownership clipがfeatureごとに異なる問題を避けます。
- MapStyleLayer.TranslationExpression／ResolveTranslationでzoomに応じた有限numeric pairを評価。logical geometry、ownership clip、visibility／tile demand marginが同じcamera offsetを使います。既存paint resolverもexpressionを保持します。
- 全layerのtranslationをpreflightで検証してからcanvasへ記録します。文字列の数値変換、非有限float変換、不正pairは例外にし、既存の式compile／評価量上限を維持します。
- CPU Session 154 passed / GPU 7 skipped。3 layer型の補間・clamp、未使用branchを含むfeature参照拒否、不正結果、4段階zoomでrecord済みcircle center移動を試験。
- legacy camera stops形式translate、translate-anchor式、公式differential／GPU seam・fallback画素一致は未完です。包括互換は主張しません。

## Prepared point icon importer checkpoint

- MapLibreStyle.Parseの5引数overloadへ最大4096件のnamed TextLayout2D catalogを渡せます。vector snapshotはparse時に解決し、元dictionaryは保持しません。Record内でnetwork／sprite decoding／font shapingを行いません。
- symbolレイヤーのliteral icon-image、point placement、9方向anchor、offset、padding、allow-overlapを既存Lumyte symbol recorderへ接続。filter／zoom rule／painter order／candidate・CPU予約・shutdown契約を再利用します。
- 画像名のtokenや式、text-field、icon-size／rotate／paint、line placement等は黙って省略せず拒否します。実sprite sheetの読込みとtext symbolは未実装です。
- CPU Session 173 passed / GPU 7 skipped。catalog変更後のsnapshot保持、衝突有無のrecording件数、全anchor位置、不正値／未対応設定の拒否を確認。公式差分・GPU表示検証は未完です。

## Prepared icon expression selector checkpoint

- MapLabelStyle.Iconsを追加。最大4096件のprepared catalogをコピーし、selector式をfeature／zoomごとに評価します。候補ごとのsnapshot chargeをpreflightへ返し、recording側も同じselectorを使います。
- icon-imageにget／match／case／step等の対応済み文字列式を受け入れます。未登録名・空文字列は描画しません。非文字列結果は描画前のpreflightで拒否します。literal不明名は引き続きimport時に拒否します。
- catalog内の全iconのanchor補正後boundsから保守的visibility marginを準備し、選択されたiconごとに正しいpoint originを使います。catalog変更後もsnapshotを保持し、Recordでnetwork／font／sprite生成は行いません。
- Session 180 passed / GPU 7 skipped。属性別選択、zoomによる異なるgeometry選択、未登録名、非文字列atomic failure、catalog上限を確認。image型operator、token置換、text、sprite取得、GPU／公式差分検証は未完です。

## Prepared point text-field checkpoint

- MapLibreTextCatalogは最大4096件のexact text／outline snapshot、ordered font stack、shaping sizeをコピーして保持します。MapLibreStyle.Parseの6引数版でlayer idごとに渡します。font／glyph取得やshapingはRecord外のapplication責任です。
- text-fieldのliteral／対応済み文字列式をprepared text catalogへ接続。text-font／text-sizeのmetadata一致を要求します。9 anchors、em offset、padding、overlap、literal text-color／opacityを処理します。色はimport時にshared solid paintへ変換します。
- 未登録文字列は描画せず、非文字列は既存selector preflightで拒否します。iconとの同時配置、formatted text、token置換、文字間隔／折返し／variable anchor／halo、line placementは未対応で拒否します。catalog自体の文字整形と公式レイアウト既定値の一致は未検証です。
- CPU Session 191 passed / GPU 7 skipped。literal／属性式の選択、衝突、catalog/font list変更後の保持、em offset、実recordingの色／opacity、font／size不一致と未対応設定の拒否を確認。公式differential／GPU比較は未完です。

## Prepared text tokens, transform and halo checkpoint

- literal text-fieldの{name}形式をimport時にbounded concat/get/to-string式へ変換します。missing値は空文字列、token外文字はそのまま保持します。変換後の式にも既存compile／evaluation制限を適用します。
- text-transform none／uppercase／lowercaseはcatalog lookup前に適用。catalogには変換後に整形済みの文字列を登録します。Invariant caseのため公式Unicode／locale互換は未検証です。
- literal text-halo-color／widthをprepared selector styleへ接続。halo alphaにもtext-opacityを適用し、既定色は透明黒。MapLibre外側距離をown outline stroke幅の2倍へ写像します。SDF／AA／blurとの画素一致は未検証です。
- halo付きsnapshotのpreflight chargeとvisibility／collision marginを増やします。Session 197 passed / GPU 7 skipped。token周囲文字・missing・括弧・case、実recordingのhalo件数／width、独立color alpha、tight CPU budgetでのatomic failureを試験しました。

## Prepared line text checkpoint

- text symbol-placementのline／line-centerをLumyteのAlongLine recorderへ接続。lineはliteral symbol-spacing（既定250 logical pixels）で反復、line-centerは1候補を中央へ置きます。
- text-keep-uprightとtext-max-angleを既存own outline placementへ接続。MapLabelStyleにもMaxAngleを公開し、既定45度の固定値を検証済み0..180度の設定に置換しました。
- line snapshotはsingle-lineのみ。現状はLineString入力・center anchor・offset 0限定で、polygon boundaryや非中央anchor／offsetを公式互換としません。glyph単位に分離したprepared outlinesを前提とする近似で、公式layout／GPU画素比較は未完です。
- repeat候補の既存CPU／MaxLabelCandidates preflight予約を再利用。Session 203 passed / GPU 7 skipped。正方向／逆方向／縦線、反復件数、bend拒否／許可、tight candidate budget時のatomic failureを確認しました。

## Prepared point icon transform checkpoint

- public MapLabelStyleのPointScale／PointRotationとMapStyleLayer.Symbolsのscale／rotationを追加。point glyph snapshotとlocal offsetを選択anchor基準で拡大・回転します。paintも同じcanvas transformで処理し、host stateを変更しません。
- icon-size（既定1、literal非負）とicon-rotate（既定0、literal signed clockwise degrees）をimport。literal iconとexpression-selected iconの両方へ接続します。size0は描画・selector選択を省略します。
- transformed cornersでcollision／viewport clippingを計算し、visibility marginはscaleに応じ保守的に拡大。halo付きpointのboundsにもscaleを反映し、collision paddingはlogical pixelsのままです。line placementへの非既定point transformは拒否します。
- Session 209 passed / GPU 7 skipped。recording matrixのanchor／offset変換、正負90度回転、size0、scaled collision box、非有限public input拒否を検証しました。dynamic size／rotation、camera回転alignment、official／GPU比較は未完です。

## 衝突予約の独立制御

icon/text-ignore-placementを公開MapLabelStyle.IgnorePlacementへ接続。
allow-overlapは先行予約を無視するか、ignore-placementは後続をブロックするかを独立制御する。
無視する配置もacceptedの件数には保持し、MaxLabelsや候補・CPU上限を迂回しない。
Session 215成功／GPU7スキップ。公式配置順序・画素比較は未検証、式値は未対応。

## Prepared point text rotation

有限literal text-rotateを既存PointRotationへ接続。anchor・offset・halo・collisionは共有point transform経路を使用。lineへの非ゼロ回転は明示拒否。Session 219成功、GPU7スキップ。正負90度・450度正規化とrecord件数、line拒否を試験。公式画素一致と式値は未検証。

## Prepared point text sizing

Point text-sizeの有限非負literalをcatalog sizeに対するuniform scaleへ接続。offsetはemとして追従し、halo幅はlogical pixelsを維持。size0は非表示。再整形・折返し変更は行わず、lineはcatalogと同じsizeのみ許可。Session222成功／GPU7スキップ。0・半分・2倍の記録件数、変換後offset、halo幅を確認。式・公式shaping／GPU比較は未対応。

## Collection expression checkpoint

slice（文字列／最大4096要素配列）を追加。省略end、負の相対index、小数切捨て、範囲外clampに対応。
lengthをUTF-16単位数からUnicode code point数へ修正し、atの小数index黙示切捨てを拒否。
文字列結果16384文字、immutable配列、既存evaluation budgetを維持。
上流src/expression/definitions/slice.ts・length.tsのevaluateを参照して境界例を試験したが、公式fixtureの自動差分実行ではない。単独surrogate文字のsliceは.NET Rune置換の差分が残る。
Session235成功／GPU7スキップ。描画プロパティ対応数の増加とは数えない。

## Symbol screen translation

public ScreenTranslationをlabel/icon APIへ追加し、icon/text-translate literal pairを接続。scale／rotation／配置後のscreen logical pixelsとして適用し、halo・collision・viewport clipも同じ最終座標を使用。追加配列なしで既存glyph placement配列を更新し、visibility marginを拡大。map/viewport anchorは回転なしcameraで同値。式は拒否。Session240成功／GPU7スキップ。literal/selected iconの回転後変位、text size＋haloの変位、collision／clip、candidate budget atomic failure、malformed pairを試験。line textの公式配置／実GPU差分は未検証。

## Symbol camera translation expressions

icon/text-translateに対応済みcamera expressionを接続。public ScreenTranslationExpression／ResolveScreenTranslationを追加し、feature依存は未使用branchも含め拒否。viewport／需要margin／record時で同じzoom解決を使用。
全label layerのtranslationをcanvas書込み前に検証し、候補なしでも不正pair・型・非有限結果を検出する。
Session247成功／GPU7スキップ。literal／expression-selected iconの補間とrecord座標、textのexpression pair、欠損・短い配列・数値文字列・float overflow、候補なしatomic failureを試験。
legacy function／anchor式／公式GPU差分は未対応。既存回転なしcameraのmapとviewport anchorは同値。

## UTF-16 slice preservation and scratch removal

文字列sliceのRune配列・StringBuilder・文字ごとの一時文字列を廃止し、bounded UTF-16文字列を走査して結果substringのみ生成する。正常なsurrogate pairは1 code point、単独surrogateは元のUTF-16 unitのまま保持する。lengthとsliceのindex規則を統一。最大16384文字と不正surrogate混在のfeature属性を試験。Session249成功／GPU7スキップ。公式fixture差分・全体の割当会計は未完で、描画プロパティ数の増加とは数えない。

## Camera point rotation

public PointRotationExpression／ResolvePointRotationを追加し、point icon/text-rotateのzoom-only式を共有transform recorderへ接続。有限numberのみ許可、mod360正規化。feature依存式とline placementは拒否し、候補ゼロでもcanvas書込み前に解決検証。既存anchor・offset・collision経路とconservative visibility marginを維持。
Session254成功／GPU7スキップ。literal／式選択iconの実record行列・補間・型不正・overflow・候補なしatomic failureを試験。属性依存rotation／legacy関数／line rotation／公式GPU差分は未対応。

## Camera icon scale

public PointScaleExpression／ResolvePointScaleを追加。icon-sizeのcamera-only式をliteral／式選択icon双方に接続。有限非負値を描画前に検証し、scale0は非表示。需要／可視marginはunit scale boundsから現在zoomのscaleで保守的に拡張し、anchor offset・glyph transform・collisionは同じscaleを使用。halo付きpublic styleとline placementのscale式は明示拒否。
Session260成功／GPU7スキップ。literal／selected iconのrecord行列・補間、型／負値／overflow、候補なしatomic failureを試験。text-size式・属性依存・公式GPU比較は未対応。

## Camera prepared point text sizing

text-sizeのzoom-only式をcatalog.Sizeで除算し、共有PointScaleExpressionへ接続。em offset・anchor・collision・需要marginが同じscaleに追従し、size0は描画なし。再整形はしない。halo付きcamera sizing、line placement、feature依存式は明示拒否（literal text sizeとhaloは従来通り）。
Session264成功／GPU7スキップ。0／8／32のrecord行列とem offset、zoom補間、halo／line／属性式拒否を試験。公式shaping・画素比較とhalo付きcamera sizingは未対応。

## Camera text sizing with logical halo

camera scale expressionとhaloの併用制限を解除。public ResolveHaloWidthはlocal stroke幅をscaleで補償し、logical画面幅を維持する（従来のliteral scaleの意味は変更しない）。collision boundsにはlogical haloを使用し、visibility marginは保守的なunit-scale boundsを拡張する。既存Chargeのhalo二重予約を維持。size0は非表示、補償幅のfloat overflowは候補なしでもcanvas書込み前に拒否。
Session268成功／GPU7スキップ。size0／8／32のstroke幅×record transformと件数、空候補でのoverflow atomic failureを確認。GPU画素一致、極小サイズの公式fallback、shapingは未検証。直前のcamera text size節のhalo制限はこのcheckpointで解消済み。

## Camera prepared text color and batched verification

public ColorExpression／ColorOpacity／ResolveColorをprepared label APIへ追加し、text-colorのcamera-only式をfill overrideとして接続。元snapshotは不変、halo色は独立、literal text-opacityと色alphaを乗算する。camera値は候補ゼロでもpre-canvas検証。色文字列／typed colorのみ許可し、属性依存は拒否。固形paint overrideのみで、formatted textやglyph別の色指定ではない。
Session272成功／GPU7スキップ、Maps104成功。record済みpaintのred→blue切替とalpha、候補なし不正色atomic failureを検証。まとめたcamera rotation／icon size／text size／halo／color batchの回帰試験。公式fixture差分・GPU／Browser表示・動的opacity／halo色・feature依存paint等は未対応／未検証。

## Camera halo color

public HaloColorExpression／ResolveHaloColorをprepared labelへ追加しtext-halo-colorのzoom-only式を接続。fill色／既存snapshotは変更せず、literal text-opacityと色alphaを乗算。halo幅0／候補ゼロでも不正camera色をcanvas書込み前に拒否し、feature依存式も拒否する。既存halo二重charge・サイズ補償・shutdown契約を維持。
Session276成功／GPU7スキップ。recorded stroke paintのred→blueとalpha、候補なしnull／数値／不正色のatomic failureを試験。動的opacity・feature依存halo・GPU画素比較は未対応／未検証。

## Camera text opacity

public OpacityExpression／ResolveColorOpacityを追加しtext-opacityのzoom-only式を接続。型はnumberに限定し[0,1]外を拒否する。literal／camera式のfill・halo色alphaへ乗算し、catalog snapshotは不変。prepared vector固形色のみを対象にし、camera opacity APIはfill override必須。候補なしでも不正値をpre-canvas検出し、feature依存opacityは拒否する。
Session281成功／GPU7スキップ。実record paintの半透明fillとhaloのalpha、zoom補間、null／文字列／負値／1超の候補なしatomic failureを試験。公式default fallback・GPU差分・feature依存opacityは未対応／未検証。

## Camera point-text halo width

public HaloWidthExpressionを追加しtext-halo-widthのzoom-only式をlogical stroke幅（2倍）へ接続。pointのみ対応し、local幅はtext-size scaleを補償する。visibility／需要marginに現在のhalo幅を加え、collisionとstrokeは同じ解決幅を使用。式が現在0でも最初からhalo二重CPU chargeを予約し、後のzoomで増加しても予算を迂回しない。null・文字列・負値・float overflowは候補なしでもpre-canvas拒否、feature依存とlineは拒否。
Session288成功／GPU7スキップ。size0／8／32との併用でrecorded stroke幅×transformと件数、不正camera結果のatomic failureを試験。公式fallback・GPU画素比較・line halo式は未対応／未検証。

## Feature-dependent prepared text fill

text-colorのfeature依存式を許可し、public ResolveColor(feature,zoom)を追加。recordの全label placement経路へ対象featureを渡し、prepared glyph paintを変えずsolid overrideを適用する。TryGetの共通preflightでも同じfeature色を評価するため、不正な属性結果はcanvasへ一切書く前に失敗する。camera-only式は従来通り候補ゼロでも検証、feature式はeligibleなsource featureに対して検証する。評価node/string予算と既存record chargeを維持。
Session289成功／GPU7スキップ。属性の有無によるred／blue分岐、literal opacity、実record fill、不正な欠損属性色のatomic failureを確認。halo色／opacity／transformのfeature依存・公式fallback・GPU差分は未対応／未検証。

## Feature-dependent halo color and text opacity

text-halo-colorとtext-opacityのfeature式を許可。public ResolveHaloColor(feature,zoom)／ResolveColorOpacity(feature,zoom)を追加しfill・halo・opacityを同一source featureで解決する。TryGetの共通preflightで全paintを検証し、camera-only値は候補なしでも検証を維持。feature opacityに依存するconstant色の全体preflightではdummy featureを使わず、実featureのpreflightへ回す。catalog／glyph geometry／halo予約は不変。
Session290成功／GPU7スキップ。属性の有無によるhalo red／blueとopacity0.5／0.25、実record fill/stroke alpha、不正な欠損属性opacityのcanvas atomic failureを確認。paint batchのMaps回帰も別途実行。feature transform／halo幅、公式default／GPU差分は未対応／未検証。

## Additional numeric expression family

Mathematical constants e/pi/ln2 and log10/asin/acos/atan now evaluate through the bounded expression engine. Inverse trigonometric results use radians. Nonfinite domain results fail explicitly under the existing preflight-error contract; invalid arities reject at import and lazy branches remain lazy. Session298 passed / GPU7 skipped. These are hand-authored CPU tests, not upstream differential or GPU parity verification; property coverage counts are unchanged.

## Feature-dependent point-symbol rotation

PointRotationExpression now accepts feature attributes, with public ResolvePointRotation(feature,zoom). Both text/icon importers use the common prepared point-symbol transform; rotation-independent conservative visibility margins remain unchanged. TryGet preflights rotation for every eligible source feature before canvas writes; camera-only rotations retain empty-candidate validation. Line placement still rejects rotation expressions. Session300 passed / GPU7 skipped: literal and expression-selected icon transforms, attribute branching and invalid missing-angle atomicity. Official layout/default/GPU parity remains unverified.

## Interpolated array lookup

Bounded expressions now support numeric `at-interpolated`: integer endpoints and fractional linear interpolation, feature-derived indices, explicit out-of-range/empty/type failures and lazy inactive branches. Lookup creates no scratch arrays. Session311 passed / GPU7 skipped; hand-authored CPU regression tests only. Whole-array static typing, property-default fallback and official differential fixtures remain unfinished; property coverage counts do not increase.

## Sequence search group (local)

Added `index-of` for scalar needles in strings/arrays and optional start offsets.
Manually checked upstream `src/expression/definitions/index_of.ts`: string search
uses UTF-16 starting offsets but returns code-point indices; arrays use relative
negative offsets and strict equality. Fractional starts truncate. Scalar-to-string
conversion is supported (general JavaScript number formatting parity remains open).
Membership (`in`/`!in`) now rejects invalid haystacks/string needle types rather
than silently returning false. Regression cases cover offsets, surrogate pairs,
typed equality, feature input, lazy branches and invalid inputs/arity.
This is hand-authored reference-informed CPU coverage, not upstream differential
fixture execution or additional rendered-property coverage.

## Prepared vector icon paint group

Explicit icon-color opts prepared vector outlines into uniform mask tint; the
unpainted icon path retains its original catalog paints. Tint, opacity and halo
color reuse feature-aware label preflight and recording; halo width uses the
camera-only point halo path with doubled recording reservations and logical-width
scale compensation. Literal and computed icon selectors share immutable copied
catalog resources. No IO/shaping is introduced into Record.
Opacity/halo settings without explicit icon-color are rejected, not silently
applied to multicolor snapshots. Raster/SDF sprites, blur, feature halo width and
official GPU pixel equivalence remain open. These are partial property entries,
not comprehensive icon support.

## Feature-sized prepared symbols (current, supersedes camera-only restrictions)

Point icon/text scale and halo stroke width can depend on feature attributes.
Feature-dependent scales are bounded to 64 and logical halo stroke widths to 512
(MapLibre halo radius 256); these are explicit resource/visibility limits, not
silent clamps. Camera-only values retain finite-number validation. Planning uses
the conservative maxima without loading feature attributes; actual transforms,
collision bounds, halo compensation and preflight use the real feature.
Feature values that are missing, invalid or above bounds fail before canvas writes.
Halos reserve double recording charges even when currently zero. Zero scale hides
the symbol. Line sizing, reshaping, official pixel equivalence and GPU display
verification remain open. Large conservative margins may encounter existing tile
demand limits; this does not bypass resource or stop contracts.

## Geometry ordering group

Public MapStyleRule.SortKeyExpression/ResolveSortKey connects fill, line and
circle sort keys to stable ascending feature order inside each source tile.
The source content remains immutable; resolved dynamic paints retain the same
rule. Ineligible features do not evaluate sort expressions. Missing/nonnumeric
keys fail in preflight before canvas writes. Sorting reserves 1024+64N scratch
bytes per source layer/copy in the recording budget, before allocating the tuple
array at recording time; a sorted layer is limited to 65536 source features.
Ties use original source index. No sorting runs when no key is configured.
Cross-tile bucket equivalence, symbol-sort-key/overlap-priority rules, GPU pixel
comparisons and official fixture differentials remain open.

## Ordered background viewport group

MapStyleLayer.BackgroundPass/IsBackground/ResolveBackgroundColor adds tile-independent
viewport paint passes. Multiple backgrounds, backgrounds after geometry and
minzoom/maxzoom are preserved. Color/opacity camera expressions compose alpha.
The first full-range literal background keeps the compatible MapStyle.Background
fast path; later or dynamic backgrounds remain ordered passes.
Session preflight resolves active backgrounds before canvas writes and reserves
1024 bytes per pass; recording fills the clipped viewport even if no source layer
matches. Feature-dependent expressions and background filters are rejected.
Patterns, official GPU blending/pixel equivalence and visibility expressions
remain open. Earlier checkpoint notes describing a single-only background are
historical and superseded by this group.

## Lateral line geometry group

MapStyleLayer.LineOffset/LineOffsetExpression/ResolveLineOffset adds bounded
signed perpendicular displacement to solid and dashed line paths. A shared
source-direction normal/miter calculation handles endpoints, interior corners,
polygon closure and degenerate immediate segments without per-vertex scratch
arrays. Miter magnitude is limited to four times the requested displacement;
this is a bounded approximation, not official MapLibre join equivalence.
Dynamic paint clones preserve offset settings. Visibility uses conservative
four-times offset bounds (512 maximum for feature expressions), and dash
preflight adds eight-times offset per source segment to its length reservation.
Missing/wrong-type/overlimit results fail before canvas writes.
Positive offset follows the right side of screen-projected source direction.
Line gap, blur, pattern/gradient, exact sharp/reversed/duplicate-vertex joins,
tile-seam behavior and GPU/reference pixel comparisons remain unfinished.

## Gapped line geometry group

LineGapWidth/LineGapWidthExpression/ResolveLineGapWidth adds two outline lanes
around a transparent center gap, without painting over the existing background.
Each lane retains the specified line-width; center displacements are
line-offset +/- (gap+width)/2. Solid and dashed paths share lateral geometry.
Zero gap preserves the original single-stroke path. Dynamic paints preserve gap
settings. Gap values are bounded to [0,512]; the combined offset, lane center and
stroke join/cap envelope must stay within 1024 logical pixels, with a conservative
4096 visibility margin. Preflight doubles geometry/dash charge and accounts for
the displaced segment length before recording either lane.
Sharp corners, independent dash phase around curves, joined end caps, overlapping
lane alpha, tile seams and official/GPU pixel equivalence remain unverified.

## Camera visibility group

MapStyleRule.VisibilityExpression/IsVisible adds shared camera-only visible/none
evaluation for fill, line, circle, background, prepared text and icons.
Zoom range gates visibility first; invisible passes skip paint preflight,
tile/world-copy placement, label margins, sorting, labels and drawing.
Active invalid visibility outputs fail before canvas writes even when the source
layer is absent. Hidden invalid paint is checked when the layer becomes visible.
Feature dependencies are rejected even in unused branches, and a single immutable
dummy feature avoids per-query allocations. Backgrounds with expressions remain
ordered passes, not the always-on first-background fast path.
Feature visibility, official default/fallback/typechecking differential tests and
GPU/Browser parity remain open.

## Symbol priority and source-edge group

Prepared text/icon feature ordering reuses bounded stable sort-key machinery.
Collision placement considers lower keys first; with overlap allowed, higher keys
paint later. Ties preserve source feature order within each source tile; all
sorting scratch/candidate reservations and invalid-key preflight remain shared.
symbol-avoid-edges checks the final transformed ink, halo and collision padding
against projected source-tile boundaries before accepting a collision box.
Rejected edge candidates do not block later symbols. No per-glyph extra array or
resource acquisition is added. Cross-tile/global symbol priorities, viewport-y
symbol-z-order, combined icon/text placements, parent-fallback seam equivalence
and GPU/reference comparisons remain open.

## Pinned official expression differential group

Added an offline corpus generated by the official
@maplibre/maplibre-gl-style-spec 27.1.0 evaluator. The repository stores authored
inputs, a deterministic generator, reference version/integrity and expected
values/errors embedded in the Session test assembly. Node/network are needed
only for explicit regeneration, not normal tests or rendering.
The corpus covers scalar/array conversion, Unicode sequence search/slice, math,
feature data, branching, interpolation and variable binding.
Official comparisons exposed and corrected lowercase boolean/JSON array string
conversion, blank/base-prefixed numeric conversion (including singleton/empty
arrays), supplementary Unicode serialization and negative midpoint rounding
(away from zero). Existing expression execution/string/array bounds remain.
This is a small authored differential corpus, not execution of all upstream
fixtures. Property fallback/typechecking, complex number formatting, colors,
format/image expressions and GPU/Browser display parity remain unfinished.

Reference audit: at-interpolated is NOT recognized by the pinned MapLibre 27.1.0 evaluator. It remains a local extension with local regression tests, excluded from official compatibility claims/corpus. Earlier operator checkpoint wording does not establish MapLibre support.

Official differential correction: string membership coerces scalar needles, and null/false haystacks produce false. The earlier hand-authored strict string-pair membership restriction was incorrect and is superseded by official-reference expectations.

## Prepared point local/radial offset group

WithPointOffsetExpression returns an independent immutable style configuration
sharing existing prepared snapshots. Pair offsets for icons/text evaluate against
feature and camera before scale/rotation; text converts em using catalog size.
text-radial-offset uses scalar em distance in the prepared anchor direction and
takes precedence over text-offset; center anchors produce zero displacement.
Expression values are bounded to 512 local logical pixels per axis (radial
magnitude512). Visibility planning adds conservative local displacement bounds,
scaled by the existing scale bound, without acquiring resources or extra glyph
arrays. Eligible-feature preflight resolves the same values used by collision,
edge containment and recording; camera-only expressions validate without features.
Line-placement offsets, variable anchors and exact official radial geometry/
shaping/GPU pixel comparisons remain unfinished. Large conservative margins may
hit existing world-copy/tile/CPU limits rather than bypassing them.

## Variable point-anchor retry group

WithVariableAnchors copies up to nine normalized anchors with optional bounded
local offsets while sharing immutable prepared catalog resources. The text
importer maps literal text-variable-anchor and text-variable-anchor-offset
(anchor/em-offset pairs); the paired property takes precedence over a plain list.
The recorder tries candidates in order, recomputing local/radial offset for that
anchor before scale/rotation. It stops after the first accepted candidate;
collision/edge rejection leaves no canvas commands or accepted collision box.
Candidate and recording CPU reservations multiply by retry count before recording,
and visibility margins include alternate anchor and offset bounds. Existing
MaxLabels, source ownership and resource/stop contracts remain.
Expressions in anchor lists, previous-frame anchor reuse, cross-tile placement
history, automatic justification/reflow, combined icon/text and GPU/reference
equivalence remain unfinished.

## Bounded text preparation and typography contract group

MapLibreTextCatalog.Prepare invokes an application-owned text backend outside
Record, passing immutable font stack, size, layout options and cancellation token.
It deduplicates keys, limits enumeration8192/unique4096/text16384/total1Mi characters,
and validates copied vector snapshots against an estimated outline-byte budget.
Cancellation is checked before/after every backend call and before publishing the
catalog; the returned catalog retains no delegate or font engine resource.
MapLibreTextLayoutOptions records wrapping width/line height/letter spacing in em
and literal left/center/right justification. Import verifies style values match
the prepared snapshots instead of silently accepting stale layout geometry.
This is a preparation integration/validation contract, NOT a built-in font loader
or proof of actual paragraph shaping. Backends must implement requested options
or reject them. Lumyte's optional Parley engine can provide wrapping/line-height/
alignment in a preparation callback (pixel wrapping width=maxWidth*size; zero
means unbounded); no generic Parley letter-spacing mapping is supplied here.
Tests use a deterministic outline backend, not native typography/GPU comparisons.
Font acquisition, concrete backend adapters, auto justification, dynamic reflow,
upstream glyph PBF and resource caches remain unfinished.

## Concrete optional Parley preparation adapter group

Lumyte.Maps.Text.Parley now connects the bounded preparation API to Lumyte's own
registered-font Parley/Skrifa outline engine. It maps explicit MapLibre font aliases
and ordered fallback families, em width to logical-pixel wrapping, line height and
paragraph alignment. Core Maps has no new native dependency; the optional project
and its real-font test project are registered in the solution.
Native tests use repository-licensed Latin/Japanese fonts, verify wrapping and
fallback glyph-family selection, dispose the engine, then record retained outlines
and import the resulting catalog. Alias/spacing/cancellation/output-budget errors
are tested. Nonzero letter spacing and unsupported color-paint snapshots reject.
This supplies a concrete native backend, not font acquisition, glyph PBF decoding,
automatic dynamic reflow or proof of official MapLibre typography. Start/End
alignment with auto bidi is not verified as exact physical left/right alignment.
GPU/Browser/AOT lifetime and native packaging across platforms remain unverified.

## Native letter-spacing group (supersedes zero-spacing restriction)

ParleyTextOptions2D.LetterSpacing now exposes bounded signed logical-pixel spacing.
The native Parley style property is set before shaping/line breaking, not simulated
by moving glyph outlines after layout. MapLibreParleyText converts the catalog's
nonnegative em spacing to size*spacing pixels, retaining the exact metadata.
An additive lp_layout_create_with_spacing export leaves LpOptions and ABI2 intact.
Zero-spacing clients keep using the original export; missing nonzero-spacing
capability on an older native library produces a clear unsupported-feature error.
Native bounds and managed validation both reject nonfinite/abs>1024 spacing.
Real-font regressions exercise expanded/condensed advances, wrapped paragraphs,
zero-spacing existing behavior, and MapLibre em conversion. Exact MapLibre
ligature/cluster spacing, Browser/AOT exports and cross-platform native packages
remain unverified; native archives must be rebuilt to use the new capability.

## Required paired point symbols group

MapStyleLayer.PairedSymbols/CompanionLabel connects prepared icon and text styles
as one atomic point candidate. The importer splits icon/text properties into the
existing validated component pipelines; unknown or unsupported owned properties
still reject. Both members must resolve and fit; they do not collide with each
other. External collisions, viewport/edge containment and independent transforms,
paint/halo/opacity/ignore-placement are checked before accepting either member.
Each pair consumes two MaxLabels/candidate slots and reserves both outline charges
before recording; both camera-only styles are preflighted even without source data.
Members record icon then text per point. Missing members omit the entire pair.
Fixed point anchors only: optional-member flags, variable-anchor paired retries,
line placement, icon-text-fit, global icon/text bucket ordering and official/GPU
pixel equivalence remain unfinished. Earlier notes rejecting all combined symbols
are superseded only for this required fixed-point subset.

## Optional paired member group

PairedSymbols now accepts iconOptional/textOptional and imports literal
icon-optional/text-optional flags. Missing or blocked icon/text can be omitted
only when that member is optional; required members preserve atomic pair rejection.
Both missing members produce no draw. Each available member uses its own paint,
transform, collisions, edge containment and ignore-placement flag; rejected members
leave no ghost collision boxes. Eligibility now validates both selectors while
allowing a missing primary icon when optional. Preflight conservatively reserves
two candidate slots and sums available member charges, including text-only cases.
Invalid member paint still fails in preflight rather than being silently treated
as an optional missing resource. Fixed point anchors only; paired variable-anchor
retry, line placement, icon-text-fit and official/GPU equivalence remain unfinished.

## Paired text-anchor retry group

Paired point symbols now keep the icon anchor fixed while trying up to nine text
anchors/anchor-offset pairs. Each attempt uses the text's radial/local offset,
size, rotation, halo, collision and edge checks. Required members remain atomic.
When text is optional, all text candidates are tried before accepting icon-only
fallback; rejected candidates do not draw or leave collision boxes, and the icon
is emitted at most once per point. Optional missing/blocked icons can still allow
text-only anchor retries.
Preflight multiplies both-member candidate and output reservations by the larger
anchor retry count. Icon variable anchors remain explicitly unsupported, while
previous-frame anchor reuse, automatic anchor-specific justification, text-fit,
line placement and global/GPU/reference parity remain unfinished.

## Bounded TileJSON registration group

MapLibreTileJson parses already acquired TileJSON version2/3 outside Record.
It copies up to8 templates, attribution and source zooms, expands relative/absolute
z/x/y URLs, wraps XYZ X, supports XYZ/TMS endpoint rows and deterministically
selects a template. Manifest content fingerprint joins application version and
existing HTTP policy/route/decoder identities in a finite HttpMvtRegistration.
Input is bounded to256Ki characters/depth16, attribution4096, URI2048, engine
zooms0..22, and explicit endpoint enumeration is bounded/cancellable by the
existing policy entry capacity. Origin/directory, no-query/no-credential and
encoded-path constraints are validated at parse and expansion; normalized duplicate
tiles reject. Existing HTTP cache/deadline/decoder/resource contracts remain.
This does not fetch TileJSON or auto-bind style source URLs, enumerate an unbounded
pyramid, interpret coverage bounds/vector_layers, support quadkeys/secret queries,
or implement multi-source sessions. Those remain unfinished, as do network
manifest acquisition/cache/shutdown and Browser/GPU/reference validation.

## Bounded native TileJSON acquisition group

HttpTileJsonLoader acquires one scoped manifest outside Record and returns copied
MapLibreTileJson metadata. Native handlers disable redirects, decompression,
cookies, proxy/credentials and response draining. Non-2xx/redirect/compressed/
oversized/invalid-UTF8 bodies reject; a cap+1 read detects undeclared overflow.
The body cap is at most256KiB and both wire/expanded policy caps; admission is
nonqueuing up to policy.MaxInFlight, with a conservative16x body scratch allowance
per admitted operation checked against the owner's resident budget. This is not
a bound on networking/TLS runtime internals or caller-retained result metadata.
Caller cancellation, total deadline and loader stop link through headers/reads/
parse publication; DisposeAsync stops admission and awaits all admitted work
before disposing owned clients. Borrowed clients require the same explicit,
unverified strict-handler acknowledgement as existing HTTP MVT sources and remain
caller-owned. Browser fetch is explicitly unsupported by this strict native API.
Tests include real loopback acquisition, unknown-length overflow, bad responses,
nonqueuing admission, deadline/caller-stop capacity reuse and drained idempotent
shutdown. There is no cache/revalidation/retry/redirect following or automatic
style-source binding yet; glyph/sprite resources and multi-source sessions remain.

## Geographic TileJSON coverage (CPU verified)

Copied geographic bounds and CoversTile provide zoom-aware positive-area XYZ tile
intersection, wrapped X and antimeridian coverage. Invalid bounds reject at parse.
This is an explicit query API, not automatic session demand filtering; registrations
and URL expansion remain unchanged. Official Fallout Maps.Tests: 130 passed, 0 skipped; log
/tmp/lumyte-coverage-bounds-pass.log. No GPU or Browser verification claimed.

Coverage-aware registration now explicitly filters candidate endpoints by geographic
bounds and zoom before registration. Examined inputs (including rejected tiles)
are capped by policy.MaxEntries, so excluded infinite sequences cannot bypass the
enumeration bound; cancellation, normalized duplicate detection, route identity
and decoder/transport budgets remain enforced. Existing CreateRegistration retains
its explicit unfiltered behavior. This does not automatically change session demand.
Official Fallout Maps.Tests: 131 passed, 0 skipped; /tmp/lumyte-covered-registration.log.

## TileJSON vector source-layer schemas (CPU verified)

Optional vector_layers metadata is copied outside Record: up to256 ordinally unique
layer IDs, 256 fields per layer, bounded IDs/descriptions and advisory zoom ranges.
This initial schema reader accepts String/Number/Boolean field types, rejecting
unknown types explicitly. Immutable collections survive document/loader disposal.
Schemas are advisory: they neither filter decoder content nor imply completeness
when absent. Tests cover copied metadata, case-sensitive identities, defaults,
invalid/duplicate schemas and retained metadata capacities.
Official Fallout Maps.Tests140 passed, 0 skipped; /tmp/lumyte-vector-schema-pass.log.
Automatic style-source binding, multi-source session routing and GPU/Browser
verification remain unfinished.

## Selected style source preparation (CPU verified)

MapLibreVectorSource selects one ordinal source ID from an already acquired v8 style,
copies inline vector templates into bounded TileJSON metadata or resolves a scoped
relative TileJSON URL. ResolveAsync uses the caller-owned HttpTileJsonLoader for URL
sources, retaining its admission/deadline/stop/transport constraints; inline sources
perform no network work. Parsing limits4Mi characters/depth32, source count256 and
source IDs256; duplicate identities/properties reject. URL source overrides and
unsupported source settings (including promoteId) reject explicitly, not silently.
Tests cover inline coverage/TMS/attribution, relative scoped URLs, URL-to-loader
acquisition, cancellation, ambiguous declarations and capacities.
Official Fallout Maps.Tests151 passed, 0 skipped; /tmp/lumyte-style-source-group-final.log.
This does not acquire the style document, automatically install session registrations,
or implement multi-source rendering; resources still prepare outside Record.

## Finite HTTP session bridge (CPU integration verified)

MapLibreHttpTileSet prepares coverage-filtered TileJSON endpoints and a MapTileSet
with exact registration content/route/policy identity, decoder schema/profile and
attribution. Copied stable normalized TileIds feed existing fixed-set MapSession;
unregistered keys reject before network work. Caller owns source/manager/session;
no hidden lifetime, extra admission or unbounded viewport registration is introduced.
Integration tests load real fixture MVT through scripted HTTP, shared registration
decoder and MapSession, then stop/drain the session and confirm reservation release.
Capacity/cancellation/empty coverage/version/attribution/collection lifetime tests
also pass. Official Fallout Maps.Tests154 passed, 0 skipped:
/tmp/lumyte-http-session-bridge-final.log. This is finite single-source integration,
not multi-source rendering, automatic viewport registration, GPU or Browser proof.

## Finite multi-source acquisition/decoder routing (CPU/native HTTP verified)

HttpMvtSourceGroup owns1..16 independent native sources under explicit aggregate
transport resident/admission budgets (sum of per-source maxima) and4096 total keys.
One MvtResourceStage routes exact registered addresses and validates snapshot owner
identity, preserving old single/local/memory registration behavior. Duplicate keys
reject before transport creation; construction failure disposes unpublished owners.
Group disposal cancels/drains every child and is idempotent; manager/session and
process-wide budgets remain separate. Native loopback tests verify two sources with
identical XYZ/layer names decode through one manager without revision/cache aliasing.
Budget/duplicate/enumeration limits and post-stop rejection are tested.
Official Fallout Maps156 passed and Session417 passed/GPU7 skipped:
logs /tmp/lumyte-multi-source-verified.log and
/tmp/lumyte-multi-source-session-regression.log. This is acquisition routing only;
multi-source style painter/session composition and GPU/Browser remain unfinished.

## Prepared multi-source painter composition (CPU command verified)

MapLibreSourceComposition copies1..16 source IDs and qualifies source-layer names
with length-prefixed source identities, preventing overlapping names from aliasing.
ParseStyle rewrites already acquired vector passes into one composite namespace,
preserving original interleaving, filters, dynamic paint, prepared catalog IDs and
background handling through the existing importer. ComposeTile combines already
decoded immutable layers outside Record, shares immutable feature arrays, charges
all source residency/build peaks plus wrapper/scratch overhead, caps4096 layers,
and fingerprints ordered source/revision identities. Dictionary order does not
change revisions; content revisions do. Unknown/missing sources and resource excess
reject before returning composite content. Cancellation is checked through preparation.
Input tiles MUST describe the same XYZ (caller precondition; MapTileContent has no
tile coordinate), and missing coverage must be explicit empty content.
CPU session test records overlay→base→overlay passes with the same roads layer name
and verifies exactly red→blue→green strokes; full Session420 passed/GPU7 skipped,
log /tmp/lumyte-source-composition-verified.log.
This is prepared same-XYZ composition, not automatic HTTP dependency acquisition,
mixed source zoom resampling, incremental source publication or GPU/Browser proof.

## Resource-owned composite dependency stage (native HTTP/CPU verified)

MapCompositeTileSet prepares up to256 finite same-XYZ composite keys over1..16
source tile sets. Every covering source must register each requested identity; metadata-known
geographic/zoom exclusions become empty inputs, with union source zoom range.
Unexpected missing required inputs still fail atomically. Composite profiles
must cover summed source decoded/peak/feature/vertex maxima plus8Mi wrapper and64Ki
scratch allowances before any acquisition. Keys fingerprint source IDs/content
versions/schemas/profiles and the application version; source dictionaries are not
retained. Composition.CreateStage(leafDecoder) routes leaf decoding and requires all
source keys through ResourceBuildContext resident dependencies, preserving manager
provenance/invalidations/lifetimes. Leaf release runs as resident tracked cleanup,
not as an untracked task or a mistaken composite-output release.
Native loopback integration proves two source HTTP downloads→tracked decoder
dependencies→one composite resource→one existing MapSession adoption, cache reuse,
drained session/manager release and missing-source failure without partial output.
Official Fallout Maps159 passed/0 skipped:
/tmp/lumyte-composite-dependencies-verified.log.
This is finite all-required same-zoom integration, not viewport re-registration,
source-specific overzoom/resampling, partial-source streaming, GPU or Browser proof.

## Composite metadata-known coverage (CPU/native HTTP verified)

MapTileSet.CoversTile exposes metadata coverage without promising availability.
HTTP tile sets include immutable TileJSON geographic bounds and zooms. Composite
demand spans the union of source zoom ranges; a known exclusion supplies stable empty
content without a source dependency or HTTP request. Covered-but-unregistered tiles
still reject preparation; unexpected HTTP404 still fails the required composite.
Per-tile keys additionally fingerprint exact child addresses and exclusion masks,
and source metadata identity includes zoom ranges. Aggregate worst-case source
reservations remain conservative even for excluded inputs.
Tests cover geographic partitions, all-excluded candidates, in-coverage missing
registration, and real HTTP/session adoption across disjoint source zoom ranges
with exactly one request instead of two. Official Fallout Maps161 passed/0 skipped:
/tmp/lumyte-composite-coverage-verified.log. No mixed-zoom resampling or overzoom
approximation is performed; GPU/Browser remain unverified.

## Bounded ancestor geometry projection (CPU verified)

MapTileOverzoom.Project transforms already decoded ancestor geometry into same or
descendant XYZ coordinates, up to8 source zoom levels. Wrapped identities normalize;
unrelated ancestry and signed coordinate overflow reject before geometry allocation.
Integer affine projection preserves layer extents, feature IDs, immutable attributes,
polygon holes and unclipped buffer vertices. It clones geometry outside Record and
charges original retained/build bytes plus conservative cloned wrappers/arrays/scratch
against an explicit profile; feature/vertex limits and per-vertex cancellation apply.
Revision identity includes original revision and exact normalized source/target XYZ.
CPU tests cover quadrant coordinates, buffers/holes, immutability, wrapped revision,
invalid ancestry/scale/overflow and resident/peak/vertex/cancellation failures.
Official Fallout Session422 passed/GPU7 skipped: /tmp/lumyte-overzoom-geometry-final.log.
This preparation primitive is not yet selected automatically by the composite resource
stage and does not establish seam/pixel parity, simplification or below-minzoom merging.

## Opt-in automatic source overzoom (native HTTP/CPU verified)

MapCompositeTileSet.Create(maxOverzoom:1..8) selects a source's maximum-zoom ancestor
when a requested composite target is deeper, then projects its immutable geometry
into target coordinates before composition. Default0 preserves exclusion behavior.
Ancestor geographic coverage is tested conservatively; no below-minzoom merging.
Required parent keys must already be explicitly registered. Resident resource
dependencies share parent downloads/decodes between sibling composites; projected
outputs have distinct target revisions and retain normal owner clipping.
Before IO, aggregate profile reservation adds per-source projection allowance:
1024 +4096*128 +MaxFeatures*256 +MaxVertices*136 bytes, plus4096 peak scratch.
Runtime projection applies a source-specific profile and its checked geometry/
cancellation limits. The overzoom policy is part of composite key identity.
Native tests combine maximum-zoom0 and maximum-zoom1 sources into two target children,
verify exact projected vs native coordinates, exactly3 HTTP requests (one shared
parent +two native children), session adoption, cache reuse and drained stop.
Maps162 passed; Session422 passed/GPU7 skipped:
logs /tmp/lumyte-composite-overzoom-final.log and /tmp/lumyte-composite-overzoom-session.log.
No seam/pixel parity, simplification, arbitrary CRS resampling or dynamic viewport
registration claim is made; these finite bounds can require large explicit profiles.

## Sprite atlas metadata preparation (CPU verified; not raster rendering)

MapLibreSpriteManifest parses already acquired JSON against independently validated
atlas dimensions, copying up to4096 ordinal immutable descriptors: texel regions,
pixel ratio/logical size, SDF declaration, content rectangles and ordered disjoint
stretch intervals (<=256 per axis). JSON4Mi/depth16, names256, dimensions16384,
explicit RGBA capacity and conservative retained descriptor budget are validated
before returning usable metadata. Region arithmetic uses wide integers; pixel
ratio underflow/nonfinite logical sizes, duplicates/unknown fields and invalid
content/stretch ranges reject. Cancellation checked during descriptor preparation.
Session432 passed/GPU7 skipped: /tmp/lumyte-sprite-metadata-verified.log.
This does NOT decode/acquire/upload PNG, render raster icons/patterns, or interpret
MapLibre single-channel SDF as own MSDF. Existing vector-only font/icon snapshots
remain independent of borrowed GPU images; future atlas owners must explicitly
retain pixels/views through recording and GPU completion, with drained shutdown.
No new style property is marked supported by metadata parsing alone.

## Owned CPU sprite pixels (CPU verified; no decoder/GPU claim)

MapLibreSpritePixels.Prepare copies already decoded straight RGBA8 atlas bytes,
validates exact dimension-derived length and explicit capacity (pixels +retained
manifest +64Ki allowance), hashes exact metadata/dimensions/pixels and retains no
writable input or decoder callback. Input must not mutate concurrently during
preparation. CopyAtlasTo/CopySpriteTo expose copies only, preserving raw channels
(including SDF flags) and row orientation. Copies are bounded/cancellable; disposal
serializes behind current reads, drops owner references and rejects later reads.
Reported capacity is owned referenced bytes, not guaranteed immediate GC reclamation.
Tests verify caller mutation isolation, exact rectangular row extraction/alpha,
metadata/pixel revision changes, destination/budget/name/cancellation errors and
idempotent disposal. Session434 passed/GPU7 skipped:
/tmp/lumyte-sprite-pixels-verified.log.
Decoder preflight: existing repo provides UiPng encoding, not decoding. StbImageSharp
README recommends StbImageNext; StbImageNext exposes managed PNG→RGBA APIs and MIT/
public-domain licensing (<https://github.com/StbSharp/StbImageNext>, inspected tree
6af884d5a323d2b27ccd77cc3260c2860d186faa). No decoder package was added in this
group: internal allocation/cancellation controls still need evaluation. Existing
PreparedImage/ImagePattern conventions borrow GPU views through final GPU completion;
this CPU owner introduces no hidden borrowed view into vector TextLayout2D snapshots.

## Optional managed sprite PNG decoding (CPU verified)

New Lumyte.Maps.Images.Stb adapter pins StbImageNext1.2.2 (Unlicense OR MIT;
package source commit57c25bd9e65a3be2cbbfd78ba0988252ad80dbba inspected separately
from newer upstream main). Uses rolling IDAT inflate/row blocks and checks
signature/IHDR dimensions, <=1024 chunk framing/CRC, consecutive IDAT, final IEND,
and encoded<=16Mi before decoding. Static noninterlaced8-bit standard grayscale/
RGB/indexed/alpha modes supported;16-bit/interlaced/APNG/nonstandard critical chunks
explicitly reject. Explicit per-call encoded+8RGBA+metadata+4Mi allowance covers
managed conversions and independent output copying, not process-wide runtime memory.
Cancellation flows through validator and decoder stream reads; bounded synchronous
row-filter work is not hard-preempted. Returned MapLibreSpritePixels is independent.
Official Fallout Maps168 passed/0 skipped (/tmp/lumyte-sprite-png-pass.log),
including independent indexed+tRNS fixture, transparentRGBA and RGB/gray layouts,
dimensions/chunk CRC/truncation/capacity/cancellation errors. No PNG codec was
hand-written; existing own pixel/metadata/stop contracts remain intact.
HTTP atlas acquisition, GPU ownership/upload, raster icon/pattern rendering,
full PNG variants/color management and Browser/AOT validation remain unfinished.

## Bounded atlas HTTP acquisition (native loopback/CPU verified)

HttpSpriteAtlasLoader acquires explicit scoped JSON+PNG URLs, strictUTF8 metadata,
header-bounded dimensions and optional managed PNG decoding outside Record.
One total deadline/caller-stop/owner-stop token spans both requests and preparation.
Nonqueued concurrent complete preparations require aggregate conservative per-operation
working capacities to fit policy.MaxResidentBytes; returned caller-owned atlas
storage and runtime TLS/GC remain separate. Native transport disables redirects/
decompression/cookies/proxy/credentials/draining, caps headers and counts bodies to
cap+1; unsupported declared media/compression/statuses reject, with no retries/cache.
Public HttpMvtPolicy.Validate exposes the SAME immutable scoped URL validation
(no relaxation), reused by the separate optional decoder/acquisition project.
Dispose stops/cancels/drains complete preparations before owned client release;
borrowed clients and published pixel owners remain independently owned.
Official Fallout Maps177 passed/0 skipped: /tmp/lumyte-atlas-acquisition-pass.log,
including native two-resource loopback decode, borrowed/pixel lifetimes, saturation/
drained cancellation, total deadline and slot reuse, unknown-length overflow,
declared capacity/compression/media/redirect/scope errors.
Style sprite URL discovery, GPU upload/ownership and raster map rendering remain open.

## Style-declared sprite URLs/namespaces/density (native HTTP/CPU verified)

MapLibreSpriteSource copies legacy string or <=16 unique ordinal named sprite
declarations from an already acquired v8 style (4Mi/depth32, IDs256, URIs2048).
Deterministic1x/2x suffix expansion and relative URI resolution preserve scope checks
on both base and expanded targets; no query/credentials/fragment or implicit density
fallback. Default and named image namespace qualification follows default/name vs
id:name. Duplicate style sprite properties/source IDs/owned fields and unknown
declaration fields reject; copied declaration collections are read-only.
HttpSpriteAtlasLoader.LoadSourceAsync connects one declaration to existing bounded
JSON+PNG acquisition without changing the old URI API or creating a new cache.
Maps184 passed/0 skipped (/tmp/lumyte-style-sprites-verified.log), including actual
named2x style declaration→native HTTP→metadata/PNG→independent pixels, namespace/
relative/density behavior, source count/duplicate/cancel and unsafe URL rejection.
This does not merge all atlas owners, upload GPU resources or render raster symbols.

## Explicit raster point icon recording (CPU command + existing Vulkan regression verified)

MapPreparedSprite explicitly borrows Image2D/view/sampler/allocation through final
consuming GPU completion, validates atlas region/logical size before Record, and
rejects single-channel SDF until a separate renderer exists. MapLabelStyle.RasterIcons
copies<=4096 selectors/resources and uses resource-independent rectangle geometry
only for existing bounded anchor/size/rotation/translation/collision placement.
Borrowed image references live in the explicit raster style, NOT inside TextLayout2D
snapshots. Recording emits DrawImage with exact atlas source and pixel-ratio logical
destination. Session disposal never disposes application-owned GPU resources.
CPU tests cover selected image identity, copied dictionary, region/logical size,
rotation/scale, overlap/collision, preparation rejection and borrowed owner lifetime.
No tint/opacity/halo, automatic upload or style importer raster resources yet.
Full official Fallout Session444 passed/0 skipped:
/tmp/lumyte-raster-icons-gpu-regression.log. This includes437 CPU tests and7 EXISTING
actual Vulkan readback regressions using Mesa lavapipe:
LUMYTE_MAPS_GPU_TESTS=1; VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json.
These existing GPU cases prove baseline map regressions, NOT new raster-icon pixel
correctness or hardware/Browser equivalence. Add dedicated atlas image readback cases
when connecting upload/resource owners and importer catalogs.

## Raster icon style import and dedicated Vulkan pixels (verified)

MapLibreStyle.ParseWithRasterIcons explicitly accepts a copied prepared raster
catalog, preserving old vector Parse overloads. Literal/string-expression icon-image,
existing point transforms/anchors/offsets/collision/edge rules and paired text
preparation route through raster labels. Unsupported raster tint/opacity/halo
paints reject rather than treating bitmap pixels as a vector mask; SDF remains
rejected at preparation. No upload or network work is introduced in Record.
Dedicated software-Vulkan readback uploads a real4x2 SRGB atlas, selects a2x2
subregion (excluding adjacent red texels), imports expression-selected point icons,
and verifies green opaque /blue half-alpha on black, outside bounds,0/90-degree
rotation and1x/2x host DPI. Upload staging and all texture/view/sampler owners live
until corresponding upload/render submissions finish.
Full official Fallout Session445 passed/0 skipped (437 CPU +8 actual Vulkan cases),
/tmp/lumyte-raster-import-gpu-group.log, Mesa lavapipe. This now includes NEW raster
pixel proof, not just prior baseline tests. It is not official MapLibre pixel parity
or hardware/Browser/AOT proof. Production upload/fence owner helper, bitmap opacity/
SDF/tint policy, multi-atlas ownership/merge and automatic complete style preparation
remain unfinished.

## Raster icon opacity expressions (CPU + Vulkan pixels verified)

Prepared raster icons accept literal/feature/camera icon-opacity independently of
icon-color. Existing bounded expression/range validation runs before canvas writes.
Opacity1 retains DrawImage;0 emits no image commands while retaining normal label
placement/collision semantics; fractional opacity fills prepared rectangle geometry
with source-relative image pattern +native PaintGraph2D.Opacity. Atlas sampling
uses entry pixel ratio, source-relative decal extension and straight/premultiplied
alpha metadata. No bitmap RGB tint/mask approximation or GPU ownership transfer.
Fractional-opacity preparation explicitly requires matching min/mag filters and
anisotropy1 (nearest or linear), rather than silently changing other sampler modes.
CPU tests check camera interpolation and bad range/type/missing-attribute failure
atomicity. Dedicated Vulkan atlas tests now cover opacity0/0.5/1 across0/90 rotation
and DPI1/2; feature-driven0.5 composes source blue alpha128 into output SRGB137,
while opaque green at0.5 yields188. Existing input/view owners remain alive until
submission completion.
Official Fallout Session449 passed/0 skipped (441 CPU +8 actual Vulkan tests):
/tmp/lumyte-raster-opacity-verified.log, Mesa lavapipe. Production fence-aware atlas
ownership/upload, SDF/tint/halo, arbitrary sampler/minification parity, pattern/style
completion and official/hardware/Browser comparisons remain unfinished.

## Explicit submission-confirmed atlas ownership (CPU + Vulkan verified)

MapSpriteAtlasOwner.AdoptUploaded takes exclusive ownership of an already uploaded,
completed texture/view/sampler only after all descriptors validate. Failure transfers
nothing. BeginUse reserves<=configured1..4096 nonqueued uses before recording/
preparation; stopped owners reject new uses. Each MapSpriteAtlasUse exposes borrowed
sprites and accepts at most one live consuming submission. Retire (before submission
handle disposal) releases only unsubmitted or confirmed Completed uses; pending,
failed or disposed/unconfirmed submissions keep resources pinned.
DisposeAsync stops admission and drains explicit uses before view→sampler→texture
release. Per-resource successful cleanup progress survives retry after an exception.
The application MUST cover every cached-style/draw-list use with a live lease,
attach every consuming submission and keep its handle until retirement; this is not
automatic tracking of arbitrary external GPU access. Cancelled waits do not confirm
completion: drain without cancellation before retirement. Failed/device-loss
submissions require external lifetime resolution; no unsafe force-release exists.
Tests verify bounded admission, pending-use stop wait/no early release, failed
adoption retaining ownership, disposal retry not repeating successful cleanup.
Dedicated raster Vulkan test now uses adopted resources and explicit real submission
attachment/retirement across all opacity/rotation/DPI cases. Full Session451 passed,
0 skipped (443 CPU +8 actual Vulkan), /tmp/lumyte-atlas-fence-owner-final.log.
Upload remains application-managed and must complete BEFORE adoption; this helper
does not solve failed-upload/device-loss teardown or hardware/Browser/AOT equivalence.

## Namespaced multi-atlas catalog uses (CPU + Vulkan verified)

MapSpriteCatalogUse atomically reserves1..16 namespaces/owners, flattens<=4096
qualified images under a metadata budget and copies read-only references. Default
names remain unprefixed; other IDs use id:name. Duplicate qualified names reject
rather than overwrite, including default-prefix collisions. Reference-identical
owners across aliases consume one use only. Any preparation exception/cancellation/
stopped-member/admission/capacity error rolls back all unsubmitted acquired leases.
One consuming submission attaches to every distinct member; only confirmed completion
(or no submission) permits retirement. Resources stay pinned on unconfirmed work,
and partial retirement progress cannot expose a catalog for new recording.
Tests verify alias deduplication under owner use-cap1, copied inputs, pending stop/
no early release, collision/capacity/cancellation/stopped-member rollback. Dedicated
actual raster Vulkan fixture now imports theme:icon from a flattened default/theme
catalog and retires through the real consuming submission for all alpha/rotation/DPI
pixel checks. Official Fallout Session453 passed/0 skipped (445 CPU +8 Vulkan):
/tmp/lumyte-sprite-catalog-verified.log. This does not automate HTTP acquisition/
upload of every atlas or implement SDF/bitmap tint/halo/pattern compatibility.

## Local cubic interpolation/reference group

`interpolate` now accepts cubic-bezier modes with four finite literal controls in
[0,1], reusing the existing bounded Mathematics inverse-x timing solver (no new
package or copied JavaScript renderer). Numeric values, numeric arrays and colors
share the timing factor; clamp endpoints and lazy inactive stop outputs remain.
Single-stop interpolation constants and exponential base0 are now accepted.
Malformed mode controls and nonascending stops reject before recording.

Official27.1.0 authored differential corpus expanded58→176 cases. Bezier fixtures
alone explicitly permit5e-6 absolute output difference because the reference
solver terminates at x-error1e-6; existing fixtures retain1e-10. Analytical numeric
results and array/color behavior have separate native regression tests; actual
imported camera line-width recording is checked as well. Full Session469 passed,
0 skipped, including8 existing actual software-Vulkan tests; no new cubic-specific
GPU parity claim. Static output typing/property defaults, LAB/HCL/OKLab/OKLCH
interpolation, arbitrary-magnitude solver/reference error bounds and comprehensive
upstream fixtures remain unfinished. All changes local; no push/publication.

## Local LAB/HCL interpolation group

`interpolate-lab` and `interpolate-hcl` now share bounded linear/exponential/cubic
mode parsing and ordered stops. They convert color outputs (including endpoints
and single-stop constants) to straight SRgba, use D50 CIELAB and shortest-arc HCL
with neutral-hue rules, interpolate alpha independently and clip final output to
Drawing2D's bounded sRGB. Single-stop functions no longer evaluate unused inputs.

Compatibility math was adapted from pinned MapLibre style-spec27.1.0
color_spaces.ts/Color.interpolate rather than adding an unreviewed color engine.
Full upstream MapLibre/Mapbox/d3-color notices are retained in
src/Maps/Lumyte.Maps/MapLibre-LICENSE.txt and configured for output/package copying.
No JavaScript execution, IO, new GPU resource lifetime or unbounded work is added
to recording; existing expression node/evaluation budgets remain.

Official authored corpus176→323; color fixtures use explicit2e-5 absolute channel
tolerance (5e-5 with Bezier). Real imported feature-driven polygon midpoints match
reference RGB bytes at DPI1/2 in a new software-Vulkan readback test; holes/outside
remain black. Final full Session473 passed/0 skipped, including9 actual GPU tests.
This does not establish all CSS/static typing/property defaults, arbitrary nested
unclipped-gamut interpolation, OKLab/OKLCH, hardware/Browser/AOT or full MapLibre
visual equivalence. All progress local, no push/publication.

## Local OKLab/OKLCH interpolation group

`interpolate-oklab` and `interpolate-oklch` now use the shared bounded timing/stop
pipeline and retained MapLibre license/provenance. D65 conversion uses the pinned
reference's fixed matrices. OKLab interpolates alpha-weighted L/a/b; OKLCH weights
L/chroma, borrows missing powerless hues, and takes the shortest angular path
without alpha-weighting hue. Zero-alpha division uses a finite fallback and
powerless chroma threshold is0.000004. Output clips to Drawing2D bounded sRGB.

Official authored corpus323→517 cases, including asymmetric/zero alpha,
neutral/gamut/control/end-point variants. Existing color tolerances2e-5/5e-5 with
Bezier remain unchanged. Native tests exercise finite zero-alpha and opaque blue
retention from transparent-red→blue Cartesian interpolation. Actual imported
feature-driven fills now test all four color spaces at DPI1/2; OK midpoints match
reference bytes140/83/162 and186/0/194 while holes/outside remain black.

Full Session477 passed/0 skipped, including9 actual software-Vulkan tests (the
existing perceptual test extended; not9 new tests). Nested unclipped gamut
retention, comprehensive static typing/property defaults/CSS and hardware/
Browser/AOT/full visual equivalence remain unfinished. No new IO/upload/resource
ownership or unbounded preparation is introduced; all progress local/unpushed.

## Local single-channel SDF drawing foundation

Own Drawing2D now supports alpha-only signed-distance masks through
DistanceFieldMode2D.Alpha. A new explicit-contour overload keeps the original
DistanceField factory signature and default0.5 contour unchanged; encoded contour
must be finite and strictly within(0,1). The same source-texel range, borrowed
linear RGBA8/RGBA16 view, filtered source-relative transform and child paint
contracts apply. RGB is ignored for this mode, never treated as MSDF median.

Contour/channel data propagate through instruction and typed draw-page packing,
including descriptor dedup identity. Both shader implementations reconstruct
coverage using the declared contour, while existing MSDF/MTSDF keep defaults.
No field allocations, uploads, new sampler ownership or disposal behavior is
introduced into recording. All source views remain caller-owned through every
consuming GPU completion.

Group verification: complete Drawing2D506 tests passed; complete MapsSession478
passed with0 skipped, including10 actual software-Vulkan tests. New alpha-SDF
fixture uploads conflicting RGB/alpha channels, samples a subregion, compares
contours0.5/0.75, tint/opacity, rotations0/90 and DPI1/2. Native compiler tests check
channel/contour packing and unchanged mask/child coordinate separation. This is
normal-renderer readback, not proof of every fallback/backend/AA edge condition.

MapPreparedSprite/importer STILL reject SDF sprites. This checkpoint supplies the
required native 2D capability; it does not silently reinterpret existing sprite
images or guess missing encoder parameters. Explicit prepared SDF metadata,
fill/halo/blur integration, glyph acquisition, official field/rasterization
comparison, hardware/Browser/AOT and comprehensive style coverage remain open.
All progress local/unpushed.

## Local explicit SDF sprite integration

Prepared alpha SDF point icons now connect to the importer and existing scoped
atlas ownership. Encoding range/contour must be explicitly supplied; linear view
format and sdf metadata must agree. All-SDF styles accept feature/camera tint and
opacity, default black, and retain shared transforms/placement/preflight. Halo,
blur, mixed bitmap/SDF catalogs and SDF patterns still reject. Plain bitmap tint
is not silently enabled. See SPRITE-LIFETIMES.md for external GPU ownership.

Full MapsSession484 passed/0 skipped including10 actual software-Vulkan tests.
CPU regressions cover source/pixelRatio/contour/tint commands, bad encodings,
sRGB/mismatched metadata, failed-adoption ownership, pending-fence drained stop
and invalid feature tint/opacity zero-write failure. Existing alpha-SDF GPU test
now retains a real SDF atlas owner for direct masks and imported icons, checking
feature tint+opacity, atlas region, rotation0/90 and DPI1/2. No new GPU test count
is claimed: the existing test was extended. All local/unpushed; full style,
encoder/halo/glyph/reference/hardware/Browser/AOT coverage remains incomplete.

## Local padding-bounded SDF halo group

Explicit source padding now gates SDF icon halo expansion. Existing encoding
constructor keeps zero-padding behavior; the additive overload declares bounded
caller-verified clearance. Whole-record preflight converts logical width through
point scale and pixelRatio, checks padding/encoded range, and rejects invalid
width/color or undeclared expansion before canvas writes. Immutable style cloning
recomputes two-pass charges; existing placement/visibility bounds remain
conservative. Halo color/opacity masks draw before the unchanged fill contour.

Full MapsSession492 passed/0 skipped, including11 actual software-Vulkan tests.
CPU checks scale1/2 and pixelRatio2 contour math, colors/opacity/order, unchanged
prototype, capacity/type/missing-value atomic failures. New GPU padded rectangle
field checks halo-only red, fill green and outside black at rotation0/90,DPI1/2,
with actual submission-aware atlas pins. Source data/padding truth is the caller's
preparation contract, not GPU pixel validation. Exact corners/AA, translucent
group-opacity equivalence, encoder profiles, blur and full style/platform parity
remain unfinished. All changes local, no push/publication.

## Local native SDF feather and outward halo fade group

Native DistanceField gains an additive explicit-feather overload, keeping all
older signatures/defaults. Source transition half-width is bounded[0,256];
instructionD.W and existing typed-image reserved bits carry it to both shaders.
Native antialiasing remains the lower softness bound. No buffer layout growth or
new render resources. SDF icon halo blur uses outward linear fade, not Gaussian:
contour shifts by radius+fade/2, feather=fade/2, fill remains unchanged.

Map expressions accept finite logical blur[0,512], including feature/camera
values. Point-scale/pixelRatio conversion, full radius+fade padding checks and
strict type errors occur before any canvas writes. Placement/visibility bounds
include fade; two-pass reservations are retained even for blur-only halos.

Full Drawing2D506 tests and MapsSession499 tests passed,0 skipped; combined1005,
including11 actual software-Vulkan tests. CPU tests cover compiler feather bits,
old defaults, scale/ratio math, unchanged fill, clone isolation, wrong/missing/
negative/excessive blur and shared-padding failures. Existing GPU halo test now
checks blur0/2 and partial red channels222/205 at DPI1/2, rotations0/90, alongside
halo interior/fill/outside. No additional GPU test count is implied. Native path
is compiled in both shader implementations; readback proves normal renderer, not
every fallback/hardware/backend. Official gamma/corners/transitions, translucent
group-opacity, vector/text blur and comprehensive style/platform parity remain
unfinished. Changes local/unpushed.

## Local bounded circle blur group

WithCircleBlur composes ordinary solid point-circle paint with a normalized
inward smoothstep fade, preserving dynamic circle color/radius/opacity resolution.
One fades from center to edge; values above one attenuate the center too. Strict
feature/camera values must be finite numeric[0,64]. Positive blur currently rejects
circle stroke combinations, custom source paints and radius>65536 explicitly.
Zero retains the ordinary solid path. Circle placement temporarily translates
the canvas so each shared radial paint is centered correctly, then restores it.

This uses existing native radial gradients with65 adaptive stops (64 intervals),
not an offscreen Gaussian filter or new texture. Ideal piecewise-linear normalized
alpha error is at most3/(4*64^2), excluding float offset quantization and backend
rasterization. Negative gradient offsets preserve blur>1 behavior. Preflight
reserves8192 base conversion bytes per blurred feature, including empty geometry,
and conservative8192 units per point; no process-wide GC/driver allocation claim.
Invalid values, unsupported combinations and insufficient reservations fail
before any canvas commands.

Full MapsSession507 passed/0 skipped including12 actual software-Vulkan tests.
CPU tests check stops/opacity/dynamic color, independent centers, immutable source/
reset, blur2 offsets, strict failures and low-budget ordinary/empty-feature cases.
New GPU test compares two nonoverlapping centers, blur0.5/1/2, opacity0.75 and
DPI1/2 against independently sampled ideal smoothstep coverage, within1 byte at
interior/fade/outside samples. This is not official MapLibre pixel/gamma/transition
or stroke-blur parity. All changes local/unpushed; comprehensive coverage remains
unfinished.

## Local blurred circle fill/stroke composition group

Positive circle blur now supports outward circle strokes. A single radial paint
uses outer radius=fill radius+stroke width, adaptive smoothstep opacity stops and
stable duplicate stops at the fill/stroke boundary. Fill opacity and stroke
opacity stay independent without two overlapping draw calls. Zero fill radius
produces a stroke-colored faded disk; blur0 keeps the old solid/ring route.
The outer-radius safety cap remains65536. No texture/offscreen/IO is added.

At most67 gradient stops are needed. Unstroked/zero-fill cases use a borrowed
List span consumed immediately by the native snapshot factory, avoiding extra
sort/copy allocations; mixed fill/stroke uses stable ordering. Existing doubled
stroke reservations remain conservative, including empty-feature conversion.

Full MapsSession508 passed/0 skipped, including12 existing actual GPU tests.
CPU checks stable boundary colors/alphas, no separate ring commands, outer radius,
stroke-only geometry and immutable source. The GPU circle test now covers stroke
width0/8, blur0.5/1/2, two centers, independent fill alpha0.75/stroke alpha0.5,
DPI1/2 and diagonal boundary coverage versus independent sampled goldens within
1 byte. This extends an existing GPU test, not12 new tests. Official MapLibre
stroke/gamma/transition and hardware/Browser/AOT parity remain unverified; local
progress only, no push/publication.

## Local bounded affine icon/text fit group

Added literal icon-text-fit none/width/height/both and four-value logical padding.
Paired centered point symbols fit the icon around the prepared text layout box,
not newly shaped text. Fitted axes use text dimensions plus padding, unfitted axes
retain intrinsic scaled icon size. Output dimensions cap65536; zero/nonfinite/
oversized transforms fail whole-record preflight. Fitting has additional CPU
reservation and conservative demand margin; collision/edge uses fitted geometry.
Optional missing text keeps the original icon; optional missing icon keeps text.

The initial path rejects rotation/offset/translation, noncentral/variable anchors,
SDF/halo icons, content crop and nine-patch/stretch metadata explicitly. Existing
non-fit paths remain unchanged. Plain vector literal icons use catalog placement
when fitting so bounds/anchor metadata are not lost by a symbol optimization.

Full MapsSession519 passed/0 skipped, including12 actual software-Vulkan tests.
CPU checks all modes, asymmetric padding, unchanged text transform, malformed or
unsupported settings, oversized-output zero-write failure and optional fallback.
Existing real atlas GPU test extended with fitted bitmap+prepared text, checking
padding colors/source alpha/text overlay/outside black and collision at DPI1/2,
using real catalog submission retirement. No new GPU test count is implied.
Official fitting/anchor/size semantics, nine-patch/SDF and platform/full coverage
remain unfinished. All changes local/unpushed.

## Local camera-controlled icon fitting group

Added camera-only icon-text-fit and icon-text-fit-padding expressions, matching
pinned style-spec27.1.0 data-constant zoom parameter declarations (not a claim of
full static typing/global-state support). Step/conditional modes select only
none/width/height/both; four-number padding can use zoom interpolation. Feature
attribute/id/geometry-dependent expressions are rejected during preparation.
WithIconTextFitExpressions clones compatible prepared pairs, and literal reset
clears both expressions without altering the original snapshot. Whole-record
preflight checks strict result types, lengths and[0,512] padding even when the
resolved mode is none. Demand margin uses resolved padding. Rendering resolves
one literal label configuration per pass and propagates it into paired label
recording, matching the dimensions checked by preflight. No IO/upload/resource
ownership changes; existing fit geometry/reservation/collision bounds remain.

Regression exposed a missing resolved-style handoff in the separate label path;
fixed it before verification, rather than treating preflight-only support as
implemented rendering. Final full MapsSession531 passed/0 skipped, including12
actual software-Vulkan tests. Five continuous/discrete camera cases match literal
recorded transforms; malformed outputs prove zero-write rejection. Existing real
atlas fixture now exercises camera mode/padding expressions with unchanged DPI1/2
source-alpha/padding/text/collision pixels. All changes local/unpushed. Central
unrotated affine scope remains; official renderer parity, nine-patch/SDF fitting,
advanced symbols, line patterns/gradient/blur and comprehensive coverage unfinished.

## Local anchored text fitting group

Expanded affine fitting from centered text to all nine fixed text anchors and
existing literal/feature/camera local text offsets, including radial offsets.
Fitted axes derive their origin from the actual prepared text PointOffset and
resolved text scale, then apply asymmetric fit padding. Unfitted axes retain the
intrinsic icon size centered at the source anchor. Text geometry and shaping are
not changed. Icon anchor remains center; icon offsets, text/icon rotation, screen
translation, variable-anchor retries, SDF/nine-patch/cropped sprites still reject.
Existing text offset validation, conservative visibility and full fit preflight
apply before recording; fitting shares the same placement offset calculation as
the visible text. No new uploads, owners, caches or unbounded candidate expansion.

Full MapsSession542 passed/0 skipped, including12 actual software-Vulkan tests.
Eleven theory cases cover nine fixed anchors plus width/height-only fitting;
each checks literal em offsets, feature-selected offsets and radial offsets at
text scale2, comparing actual icon transforms with actual text placements.
Existing atlas pixel fixture extends center cases to top-left text plus an em
offset at DPI1/2, checks translated padding/text/outside samples, source alpha and
collision under confirmed resource retirement. This is own-renderer verification,
not official MapLibre layout parity. All changes local/unpushed. Remaining fitting
restrictions and the comprehensive coverage objective are still open.

## Local variable-anchor fitted pair group

Fitted paired icons now follow each text-variable-anchor/anchor-offset candidate
instead of rejecting the first blocked icon or fixing its box at candidate zero.
Each of at most nine candidates computes its own prepared text origin, affine
icon transform, member collision/edge tests and accepted-label capacity. A complete
pair is preferred anywhere in the candidate list before optional fallback. Only
after exhausting pairs, the first permitted text-only fallback is preferred, then
the first permitted icon-only fallback. Missing required icons still reject;
missing text retains existing intrinsic-icon fallback. Rejected attempts add no
accepted box or draw commands. Non-fit and fixed-fit paths remain unchanged.

Preflight validates every fitted candidate before recording; existing candidate
charges already multiply both members by the bounded retry count. No additional
unbounded storage/work, ownership or IO is introduced. Full MapsSession550 passed/
0 skipped, including12 actual software-Vulkan tests. CPU regressions cover both
variable syntaxes, optional flags without premature fallback, blocked members and
zero-write candidate-budget rejection. Actual atlas fixture now blocks the center
candidate, checks a later fitted candidate at DPI1/2, verifies no original icon
pixels, and preserves source alpha/padding/text/collision/retirement assertions.
Official placement-history/optional semantics parity, rotation, SDF/nine-patch,
line paints and comprehensive requested coverage remain unfinished. Local only.

## Local single-band nine-patch fitting group

Explicit ordinary-color sprite stretchX/stretchY metadata now drives piecewise
affine fitting (one interval per axis, at most nine source slices). Fixed borders
retain intrinsic icon-size scaling and pixelRatio conversion; stretch regions
absorb the remaining fitted size. An axis without intervals remains affine.
Target dimensions must strictly exceed total fixed borders; too-small targets,
nonpositive/nonfinite slice scale, multiple intervals, cropped content and SDF
profiles explicitly reject. Mode none retains ordinary intrinsic image drawing.

Placements share original rectangle geometry, atlas/view/sampler and image paint;
no pixel copy/new upload/resource owner. Each slice has a hard source ownership
clip, collision bounds use the clipped slice, and existing catalog submission
retirement remains required. Preflight validates slice capacities for every
candidate. Stretch CPU reservation uses tenfold member charge plus8192 per attempt
and8192 base per feature even without source paths, preventing empty-feature
preflight work from bypassing the budget. Estimates are conservative accounting,
not an allocator/GC maximum claim.

Final full MapsSession560 passed/0 skipped, including13 actual software-Vulkan
tests. CPU cases cover both/width/height fitting, ratios1/2, icon scales1/2,
source identity, nine ownership clips, oversized fixed borders, unsupported
profiles and small CPU budgets with ordinary/empty geometry (zero writes).
New Vulkan fixture uploads a real16x16 color/alpha atlas with ratio2 and three
bands per axis, fits at DPI1/2 and icon sizes1/2 with opacity1/0.5. Checks corner,
edge, stretched center alpha, border-width transition and outside pixels using
nearest sampling; actual owner pins attach/retire against completed submission.
Arbitrary fractional seams/linear-filter behavior, content bounds, multiple bands,
SDF stretching and official renderer parity are not established. Local/unpushed;
comprehensive requested coverage remains unfinished.

## Local multi-band stretch and output ownership group

Sprite fit now handles the manifest's sorted/disjoint stretch interval lists, not
just one interval per axis. Remaining fitted space is shared in proportion to
stretch-source lengths; outer borders and internal fixed regions preserve icon
scale/pixelRatio. Adjacent intervals omit zero-length gaps. Each axis is bounded
by manifest256 intervals (at most513 slices), and the Cartesian product explicitly
caps1024 patches per candidate before placement allocation or canvas writes.
Too-small target or collapsed/nonfinite float slice scales still reject.

Each axis retains shared destination endpoints; output-space hard ownership clips
are captured before individual piece transforms. Adjacent slices use identical
translated endpoints rather than independently transformed source clips, and
collision bounds use the same output rectangles. The superseded source-clip field
was removed, replacing rather than duplicating per-placement clipping storage.
Source geometry/images/atlas pins remain unchanged. CPU preflight reserves65536
bytes per candidate/feature before constructing slices (including no source paths),
and member charges scale by actual patch count+1 with65536 additional per-attempt
allowance. Existing total recording/candidate/resource limits still apply.

Final full MapsSession562 passed/0 skipped, including13 actual software-Vulkan
tests. Added unequal multi-band proportional-scale/fixed-inner-band checks at
ratios1/2, source identity/output clip transform assertions, and4225-patch input
zero-write rejection at the1024 cap. Existing ordinary/empty-feature CPU rejection
and single-band/width/height tests remain. Real atlas fixture now includes two
bands per axis and DPI1/1.5/2, sizes1/2, opacities1/0.5 (24 combinations), checking
alpha across internal ownership boundaries without gaps/double paint at sampled
pixel centers. Nearest sampling only; broad fractional/linear-filter/official
renderer content/SDF/layout equivalence remain unfinished. All local/unpushed;
comprehensive requested implementation remains unfinished.

## Local sprite content-box fitting group

Fitting now honors the sprite content rectangle rather than treating the entire
image as its text box. On fitted axes, affine images scale the designated content
extent to padded text; declared-stretch images solve the stretch factor from the
content's fixed/stretch overlap, preserving fixed regions and expanding the full
outer image accordingly. Content prefix mapping positions the full frame around
the text. Unfitted axes retain intrinsic whole-image size centered on the point.
The source is not cropped: all outer decoration remains renderable and included
in collision/edge bounds. If content has no stretch overlap, its fixed size must
match the requested size exactly; impossible fits explicitly reject. Whole-image
positive/finite/65536 output and patch/candidate/CPU caps still apply before writes.

Prepared sprites cache an expansion bound, and raster styles cache its maximum
plus a content-presence flag outside Record. Visibility/demand margin adds a
conservative whole-frame extension, capped by the existing65536 output extent,
without inspecting GPU pixels or iterating catalogs per frame. No new textures,
uploads, owners, shaping calls or resource retirement changes. Endpoint density
conversion matches the actual slice coordinates, including ratio3 CPU cases.

Final full MapsSession569 passed/0 skipped, including13 actual software-Vulkan
tests. CPU cases verify content corners map to padded text for affine/stretch
profiles and ratios1/2/3, source identity, enlarged visibility, no-overlap constraints
and whole-frame overflow zero-write rejection. Real atlas fixture adds a content
inset with outer borders, alongside existing full-content and multi-band profiles:
DPI1/1.5/2 × icon-size1/2 × opacity1/0.5 (36 combinations), checking expanded outer
corners/edges, source-alpha center, fixed border widths and outside pixels through
confirmed atlas retirement. Nearest sampling; broad filtering/official content/
SDF/layout/platform parity and comprehensive requested coverage remain unfinished.
All changes local/unpushed.

## Local native adaptive round-join group

Added additive StrokeStyle2D.RoundLimit with native default0 (preserves prior
round joins). For a round join, the local tangent miter ratio sqrt(2/(1+dot))
selects a miter when at most the positive threshold; other joins/caps and zero
remain unchanged. Converted joins use their own threshold, independent of ordinary
MiterLimit. Existing flattening tolerance/subdivision/triangle budgets remain;
conversion adds two triangles instead of a disc, with no new IO/owners/GPU assets.
Native stroke scissor bounds and map gapped-line envelope now include RoundLimit
when Join is round. Public canvas/map validation rejects negative/nonfinite limits.

Importer accepts line-round-limit literal/feature/camera expressions, legacy
stops and identity functions, with MapLibre default1.05. Strict evaluated numeric
scalars include typed float/double/signed/unsigned attributes, not string/bool/null
coercion. Regression found raw Int64 identity values initially rejected by a
double-only check; corrected before verification. Native default remains0 to avoid
changing non-map clients. No broad static property validation claim is made.

Full Drawing2D511 passed/0 skipped and MapsSession578 passed/0 skipped, including
14 actual software-Vulkan tests (1089 successful tests across the two suites).
Native tests check round versus sharp outer-corner geometry independent of the
ordinary miter limit, unchanged default, invalid-before-write and conservative
scissor bounds. Map tests record literal/camera/feature/legacy values and reject
malformed results before background writes. New real Vulkan fixture tests limits
0/1.05/2 with ordinary miter-limit1 and opacity0.5 at DPI1/1.5/2: only the eligible
join fills the sharp-corner pixel, segments/outside remain correct. Official
threshold/extreme-angle/gamma/platform parity remains unfinished. Local/unpushed.

The pinned style reference declares line-gradient only for GeoJSON with lineMetrics;
MVT tile-local progress must not be silently substituted for whole-source metrics.
Line patterns/gradient/blur, glyph/resource recovery and comprehensive coverage
remain open.

## Local cooperative symbol-overlap group

Added MapSymbolOverlap Never/Always/Cooperative and immutable MapLabelStyle
WithOverlap literal/camera-expression clones. Legacy avoidCollisions=true maps to
Never, false to Always, preserving existing public getter semantics for those
modes; the static getter indicates whether collision tests are needed, not the
resolved camera mode. Cooperative rejects only overlapping earlier Never symbols;
Never rejects all nonignored earlier modes, Always rejects none. Accepted boxes
retain their resolved mode for this Record only. IgnorePlacement still removes a
box from blocking regardless of its mode. No persistent placement history added.

Importer accepts icon-overlap/text-overlap with explicit mode overriding legacy
allow-overlap; camera-only expressions reject feature dependencies at preparation
and validate string results before writes. Policy clones preserve prepared label
snapshots and paired/fitted style fields. Single labels, fixed pairs, optional
fallbacks and fitted variable-anchor retries share the same directed collision
predicate. Bounds/candidates/accepted-label caps and CPU reservations remain; no
IO/upload/graphics owners/disposal or resource pin changes. Existing private label
setters are assigned only on cloned style snapshots for importer policy application.

Final full MapsSession592 passed/0 skipped, including15 actual software-Vulkan
tests. CPU exercises all nine directed pairs for both text and icons, explicit
precedence, camera-driven fitted retry versus cooperative acceptance, prototype
immutability/reset, invalid mode/dependency, ignore-placement and zero-write budget
rejection/accepted-label cap. New real vector-icon GPU fixture exercises all nine
prior/incoming combinations at DPI1/1.5/2 (27 readbacks), with incoming camera
expressions and half-opacity blue over red; checks expected hidden-red versus
visible-purple pixels and outside black. Official bucket ordering/placement-history,
allow-overlap boolean expressions, broad resources/rendering/platform parity and
comprehensive requested coverage remain unfinished. All changes local/unpushed.

## Local camera boolean symbol-policy group

Legacy icon/text-allow-overlap and icon/text-ignore-placement now accept camera-only
boolean expressions as well as literals. WithAllowOverlap and WithIgnorePlacement
clone prepared styles; static setters clear their expressions, and explicit
WithOverlap clears legacy allow selection. Imported explicit overlap takes priority
over an inactive legacy allow expression. Boolean flags reject feature dependence
at preparation and string/number/null outputs during whole-record preflight; no
truthiness conversion. Public literal getters remain static configuration; use
ResolveOverlap/ResolveIgnorePlacement for a camera state.

Incoming allow-overlap resolves Never/Always. Ignore-placement affects only the
accepted box's ability to block later symbols, not visibility of the incoming
symbol. AcceptedSymbolBounds stores the resolved boolean for this Record, reusing
all single/paired/fitted-variable paths and existing bounded lists. Candidate,
MaxLabels, CPU and resource/stop/submission-retirement contracts remain unchanged;
no retained placement history, IO, uploads or new graphics owners.

Final full MapsSession604 passed/0 skipped, including16 actual software-Vulkan
tests. CPU covers both flags on icon/text imports at zoom0/1, immutable/reset APIs,
feature-dependency rejection, strict invalid-result zero-write checks and explicit
mode precedence. New GPU fixture covers both independent flag transitions at
DPI1/1.5/2 (12 readbacks), checking hidden-red versus half-blue-over-red purple and
outside black. Its tile-set zoom range was corrected from max0 to max1, with an
explicit camera assertion, before verified status (the first failed GPU check was
fixture zoom clamping, not a product fix). Native drawing suites are unchanged by
this group. Official placement-history/order/static typing/global-state/platform
parity and comprehensive requested coverage remain unfinished. All local/unpushed.

## Local explicit-profile SDF fitting group

Halo-free prepared alpha-SDF icons now use the existing icon-text-fit paths instead
of an unconditional type rejection: affine width/height/both, content boxes and
declared piecewise stretch geometry retain native distance-field reconstruction.
Tint/opacity use the field's child paint; encoded alpha is not ordinary image
opacity and zero RGB must not become a black bitmap. Existing raw linear view,
explicit range/contour, all-SDF catalog and immutable prepared metadata requirements
remain; no encoder range is guessed from sprite JSON. Icon halos/blur, rotation
and icon offsets remain rejected for fitting, so no anisotropic halo expansion or
undeclared source padding is silently admitted.

No native shader, textures, uploads, views, samplers, owners or disposal paths were
added. Fit candidate/patch/CPU/output limits, ownership clips, conservative content
visibility and existing atlas use/submission/stop contracts are reused. Underlying
geometry is still shared. Public raster-import docs now distinguish ordinary color
images from explicit-profile alpha fields rather than claiming all inputs non-SDF.

Full MapsSession609 passed/0 skipped, including17 actual software-Vulkan tests.
CPU checks all affine fit modes and content/stretch fitting: native Alpha mode,
range8/contour0.75/feather0, green tint, expected1/9 masks per source point, borrowed
resource lifetime and continued halo-fit rejection. New actual Vulkan fixture
uploads an analytic rectangle field with RGB0, adopts with verified encoding and
padding, then renders affine versus content/stretch profiles at DPI1/1.5/2 and
opacity1/0.5 (12 readbacks). Checks independent source-field reconstruction/tint,
expanded content-frame pixels versus affine exterior, inside/outside and confirmed
atlas-use retirement. Deep interior/exterior checks do not establish full AA/gamma,
SDF stretch-field generation, halo fitting or official renderer/platform parity.
All local/unpushed; comprehensive implementation remains unfinished.

## Local mixed prepared color/field catalog group

RasterIcons/WithSdfColor now admit prepared catalogs containing both ordinary color
sprites and explicitly profiled alpha SDFs. Select by the same literal/feature/
camera name expression: SDFs use their distance mask and tint, color images retain
their sampled RGB and independent opacity (they are not painted with the SDF tint).
A catalog with no SDF still rejects WithSdfColor. Mixed halo/blur support is
extended by the verified group below; bitmap entries remain single-pass. No implicit source-format reinterpretation.

Background/fill pattern factories may copy mixed icon catalogs with at least one
color entry. Selecting a color pattern works even if unused fields are present;
selecting an encoded field as a color pattern explicitly fails whole-record
preflight before any writes. SDF-only pattern catalogs still reject preparation.
Copied names/metadata retain existing limits and borrowed lifetime requirements.

No new ownership API, GPU upload or disposal path: color and SDF can retain their
own correctly typed views/atlas owners under existing bounded MapSpriteCatalogUse.
This is not single-physical-atlas mixed-format adoption. All involved owner pins
attach to and retire from the one actual consuming submission as before.

Full MapsSession615 passed/0 skipped, including18 actual software-Vulkan tests.
CPU checks image versus field commands, unchanged views and green SDF child paint,
color-only tint/mixed-halo rejection, mixed pattern selection and field zero-write
failure. New real GPU fixture combines an sRGB color owner with a raw-linear SDF
owner, selects both by feature names with tint and opacity, and draws a color
background pattern from the same full catalog. DPI1/1.5/2 readbacks (six cases)
confirm untinted red137 versus field green188, source-alpha composition/outside
and completed two-owner catalog retirement. Single physical mixed-atlas creation,
mixed halos, broad filtering/official/resource acquisition/platform parity and
comprehensive requested coverage remain unfinished. All local/unpushed.

## Local selected-field mixed halo/blur group

Prepared mixed bitmap/SDF catalogs now accept explicit SDF halo and halo-blur
styles when at least one encoded field exists. Selected fields retain existing
padding validation and native mask/halo reconstruction. Selected color images
skip the halo pass entirely and retain their original source RGB/alpha/opacity;
collision/edge bounds do not inflate bitmap entries by unused field effects.
Strict expression preflight remains in force, including unused halo values on
bitmap features. No changes to upload, owner acquisition, submission retirement,
stop/drain or memory/candidate limits. Bitmap-only SDF effects still reject.

Full official Fallout MapsSession617 passed/0 skipped, including18 actual
software-Vulkan tests (/tmp/lumyte-mixed-halo-group.log;53s tests/103s group).
CPU checks mixed field two-pass versus bitmap single-pass recording and adjacent
bitmap collision acceptance with halo/blur configured. Extended real mixed-owner
GPU fixture covers baseline, color pattern, halo and blurred halo at DPI1/1.5/2
(12 readbacks): untinted half-alpha bitmap, field center/halo-only/outside pixels,
and confirmed two-owner submission retirement. This does not establish group
opacity parity (halo and fill retain independent alpha), Gaussian blur, halo-fit,
single physical mixed-atlas preparation, hardware/Browser/AOT or official renderer
parity. Comprehensive requested coverage remains unfinished; all local/unpushed.

## Local camera line layout policy group

Prepared line labels expose immutable WithRepeatDistance, WithKeepUpright and
WithMaxAngle expression snapshots and matching Resolve methods. Each expression
must be camera-only; unsupported point placement and feature dependence reject
preparation. Strict spacing>=1, bend0..180 and boolean result validation occurs
before canvas writes, including empty source tiles. Repeat spacing drives both
whole-record candidate/CPU reservation and actual repetition; dense camera states
cannot bypass existing MaxLabelCandidates/MaxLabels or recording memory limits.
Line-center retains zero repeat distance; spacing expressions require repeated
line placement. Upright policy drives source-line reversal and per-outline checks;
bend policy changes per-outline rejection without modifying prepared resources.
No font shaping, resource IO/uploads, persistent placement history, owner lifetime,
submission retirement or stop/drain contracts change. Existing literal defaults
and public constructor behavior remain intact. Official renderer line anchors,
source seams, glyph placement and hardware/Browser/AOT parity remain unverified.

Verified with full official Fallout MapsSession634 passed/0 skipped, including19
actual software-Vulkan tests (/tmp/lumyte-line-policy-final.log;62s tests/98s
group). CPU coverage includes zoom-selected repetition and bend rejection,
recorded reversed glyph transforms, immutable cloning, feature/placement/range/type
rejection (empty-content zero-write checks), invalid camera inputs and dense
spacing exceeding the candidate budget. New Vulkan fixture compares complete
camera-expression versus equivalent literal readbacks for spacing/upright/bend
profiles at zoom0/1 and DPI1/1.5/2 (36 readbacks), with visible/hidden green-outline
assertions and actual camera-state checks. This is internal expression/literal
render equivalence, not official MapLibre golden comparison. Analyzer failures
were fixed before the successful full run. All changes remain local/unpushed.

## Local scaled prepared line text / dynamic halo group

Imported line and line-center text-size now uniformly scales prepared outline
geometry and advances instead of requiring a size identical to the catalog.
Curved placement samples each glyph center at its scaled along-path distance,
checks the scaled full layout against source-path capacity, then composes local
scale before tangent rotation. Size0 omits the label. Static/camera/feature scale
uses existing finite validation, feature maximum64 and conservative visibility
margin. No re-shaping or glyph acquisition occurs in Record; font/wrapping/line
metadata must still match the prepared snapshot. Offsets/anchors/line rotation
remain restricted as documented rather than silently approximated.

Curved-line halo widths now accept the existing feature/camera stroke expression
path, compensating uniform scale to retain logical width; opacity and halo/fill
colors use the same prepared native paint paths. Declared expression halos reserve
doubled geometry charges even at width0. Whole-record validation, candidate/CPU
limits, collision and edge margins, borrowed resources, stop/drain and submission
retirement contracts remain unchanged. Direct non-curved LineCenter and polygon
scale expressions remain rejected by the native API; imported line-center uses
AlongLine with one centered anchor. Vector stroke halos cover outlines, not SDF
expanded filled masks; translucent interior composition is not identical between
these representations. No official glyph layout/gamma/halo parity claim.

Verified full official Fallout MapsSession655 passed/0 skipped, including20 actual
software-Vulkan tests (/tmp/lumyte-scaled-line-complete.log;70s tests/106s group).
CPU tests cover repeated/centered scale0/0.5/1/2 and too-large-for-path layouts,
static versus expression transforms through forward/reversed/bent geometry,
scaled native offsets matching visibility reservations, logical halo width,
opacity/color, invalid feature/camera results before writes (even size0), feature
scale/halo bounds and doubled recording CPU reservation. Existing incompatible
size rejection tests now exercise the newly supported line path; unrelated
polygon scaling and line rotation remain explicitly rejected.

New actual Vulkan fixture uses completed native drawing submissions at three DPI
scales and zoom0/1, feature/camera size selection, literal versus expression size
and halo (24 readbacks). It verifies glyph fill, independently composed stroke
halo/interior alpha, constant logical halo thickness, exterior and complete
expression/literal pixel equality. An initial fixture used viewport height256
against the shared128-high render target; corrected the fixture (not product)
before the successful full run. Analyzer declaration errors were also fixed.
No official shaping/gamma/render equivalence, hardware/Browser/AOT or comprehensive
coverage claim. All changes are verified locally and remain unpushed.

## Local tangent/normal prepared line displacement group

MapLabelStyle.WithLineOffset literal/pair-expression snapshots provide bounded
along-path X and right-normal Y in prepared local pixels. Imported line and
line-center text-offset converts em by the prepared catalog size; display size
then scales both displacement axes. Point offsets and the native constructor's
legacy screen-axis Offset remain separate and unchanged. Curved placement shifts
its sample distance before full-layout path capacity checks; the per-glyph normal
uses the resulting tangent, respecting upright direction normalization. Labels
which no longer fit either path end are omitted, not extrapolated or clipped.

Pairs require exactly two finite numbers, converted magnitude<=512/axis, and
finite scaled native coordinates. Camera-only invalid values fail even with no
matching features; feature-dependent values validate before writes even at size0.
Visibility demand reserves the sum of both absolute displacements (maximum1024
local pixels), not their Euclidean norm: on a curved path the travel chord and
normal may align. Existing source-anchor ownership remains at the original
candidate, with actual displaced ink/halo/padding driving edge and collision
checks. Candidate counts and geometry charges remain conservative and unchanged;
no extra snapshots/history, IO, uploads, owners, submission/stop/drain changes.
Cloning resets literal/expression state without accumulating visibility margins.
Non-center anchors, variable/radial line offsets and official renderer/seam/
platform parity remain unfinished. No comprehensive coverage claim.

Full official Fallout MapsSession673 passed/0 skipped, including21 actual software-
Vulkan tests (/tmp/lumyte-line-offset-complete.log;77s tests/112s group). CPU checks
literal/feature pairs on forward/reversed/upright/vertical lines, scaled first
glyph centers, end-of-path rejection, invalid shape/type/unit bounds (including
size0), camera validation without matching features, clone/reset behavior, L1
visibility bound and scaled overflow. Edge fixture places displaced ink visibly
across a source boundary with/without symbol-avoid-edges; the initial fixture was
fully outside the viewport and correctly culled independently of edge policy,
so its viewport/displacement were corrected before successful verification.

New actual Vulkan fixture covers forward, reversed and vertical geometry at
DPI1/1.5/2, camera0/1 and feature/camera offset selection (18 readbacks). Complete
literal/expression buffers agree; shifted glyph fill, normal-direction halo and
exterior pixels are sampled. Existing native screen-offset/scaled-line tests
remain green. A declaration analyzer issue was also fixed before the final full
run. No official path-anchor/seam/glyph-placement or hardware/Browser/AOT parity
claim. Verified changes are local/unpushed; comprehensive coverage remains open.

## Local composite prepared image/text resource integration group

MapLibreSourceComposition.ParseStyleWithRasterIcons bridges the existing composed
source namespace and prepared bitmap/explicit SDF catalogs. Reuses one bounded
source/layer rewrite with legacy ParseStyle, then the same raster importer for
patterns, feature selectors, mixed color/field profiles, paired prepared text and
fitting. Image namespaces remain global, text catalogs keep original style layer
ids, same source-layer names remain distinct and painter order stays interleaved.
Catalog dictionaries are copied by existing preparation, never retained as mutable
configuration. The new API checks cancellation before/through bounded rewrite and
before returning; it transfers no GPU/resource ownership on failure/cancellation.

No new source registration, IO, decoder, upload, atlas owner, resource pin or
stop/drain mechanism. Existing finite composite dependency/residency accounting,
per-style resource/candidate limits and one confirmed consuming-submission catalog
retirement remain authoritative. This connects existing prepared resources to
multiple sources; it does not implement automatic style/sprite/glyph acquisition,
a single physical mixed atlas, renderer goldens or comprehensive coverage.

Verified complete official Fallout suites: MapsSession677 passed/0 skipped,
including22 actual software-Vulkan tests (/tmp/lumyte-composite-resources-verified.log;
78s tests/114s group), plus Maps tile/HTTP184 passed/0 skipped
(/tmp/lumyte-composite-resources-mvt.log;533ms tests/36s group). CPU checks shared
raster view identity, original-id paired text, dictionary mutation after parsing,
interleaved background pattern/solid passes, same-named source layers, resource
catalog bounds, source validation, oversized documents and cancelled preparation.
Legacy vector-style/source/HTTP composition regressions remain green.

New actual Vulkan test combines independently owned sRGB bitmap and raw-linear
SDF atlases in two source namespaces with identical source-layer names. Both
painter orders at DPI1/1.5/2 (six readbacks) verify different red/green overlap,
untinted source-alpha bitmap exterior, original-id fitted text/icon composition
and outside pixels. One catalog use pins both owners through the actual consuming
submission and confirmed retirement. A method-body analyzer issue was corrected
before full verification. This is prepared multi-source rendering, not network
resource automation, mixed physical-atlas adoption, official goldens or platform
parity. All changes remain local/unpushed; comprehensive objective is unfinished.

## Local bounded style URL acquisition / resource selection group

Added HttpMapLibreStyleLoader and immutable MapLibreStyleDocument so acquired
style text can feed the existing source/sprite/composition preparation APIs.
Scoped original URI, copied vector IDs and original JSON remain usable after
response/loader disposal. Selecting relative inline/remote vector metadata or
sprite URLs performs no request and retains the original policy. Structural
version/depth/count/key/id validation is explicit; it does not silently declare
unsupported layer/source/render properties implemented. No implicit glyph/font
fetch, atlas upload or full map materialization.

Extracted one internal counted document reader from the already-tested TileJSON
loader, preserving its262144-byte cap, strict native handler, unverified borrowed-
client contract, nonqueuing admission and cancelled/drained shutdown. Styles
use default512KiB / maximum4MiB UTF8 wire bodies and the same16x active parse/
buffer reservation against policy residency. No redirects/retries/decompression
or hidden cache. Returned snapshots are caller-owned memory; independent owners'
budgets are not a shared global pool. No process-wide runtime/TLS memory claim.
Deadline/caller/stop signals stay linked through parsing, with cooperative checks
between bounded metadata entries. Stop waits for body release rather than force-
releasing an admitted stream that ignores cancellation. No rendering/resource
ownership or existing confirmed GPU retirement/stop contract changes.

Full official Fallout Maps tile/HTTP suite207 passed/0 skipped
(/tmp/lumyte-style-document-complete.log;529ms tests/36s group), including all
existing TileJSON/source/HTTP regressions. New checks cover UTF8/BOM snapshots,
relative vector/sprite selection without hidden requests, original URI and client
lifetime after loader stop, explicit subsequent TileJSON resolution and composed
style preparation, declared/counted cap/compression/invalid UTF8/redirect/JSON
failure plus admission recovery, nonqueuing concurrent rejection, total deadline,
caller stop, idempotent drain and a body that ignores cancellation until released.
Duplicate/depth/source/layer count boundaries, scope escape, explicit trusted-
handler/default-header and residency constructor guards are tested. Real native
loopback HTTP style acquisition verifies the scoped request and copied metadata.
XML/member-order analyzer errors and a test expecting exact JsonException rather
than its depth-reader subtype were corrected before successful verification.
No graphics changes or new GPU/Browser/AOT evidence in this group. All verified
changes remain local/unpushed; comprehensive requested coverage is unfinished.

## Local finite vector-source metadata batch / residency group

MapLibreStyleDocument.ResolveVectorSourcesAsync and immutable
MapLibreResolvedVectorSources prepare one to16 explicit sources in copied selected
order. Prevalidate ids, inline metadata and all remote manifest URIs against both
style and loader scopes before HTTP. Resolve sequentially through the caller-owned
bounded loader; duplicate normalized remote URIs share one immutable manifest per
operation, not a global cache. Errors/cancellation return no partial result and do
not dispose the loader. Revalidate every resolved template against the original
style policy so a broader loader cannot widen resource scope through TileJSON.

MapLibreTileJson now caches a conservative retained metadata/policy/URI/schema
byte charge. Batches bound returned id/wrapper/unique-manifest charges explicitly,
counting aliases once. Transport/parser/selection scratch remains separately
budgeted; rejected acquired metadata is not published or cached. No exact GC/RSS/
TLS/process-wide memory guarantee and no rollback of completed GETs. No sprite/
glyph acquisition, tile demand/registration, native rendering, GPU owner transfer
or stop/drain/submission retirement changes.

Full official Fallout Maps tile/HTTP219 passed/0 skipped
(/tmp/lumyte-resolved-sources-group.log;532ms tests/48s group), including prior
native HTTP/TileJSON/style regressions. New tests cover inline/no-request plus
remote URL reuse, copied order/read-only snapshots after loader disposal, exact
unique-object charge/alias allowance, distinct-URI budget rejection and subsequent
loader reuse, schema charge growth, all-id/scope/loader-scope/count/budget zero-
request prevalidation, caller/owner stop midway without a third request, and a
broader loader attempting to escape the original style directory. No new GPU/
Browser/AOT or official renderer evidence. All local/unpushed; comprehensive
requested implementation remains unfinished.

## Local resolved metadata -> finite source graph / own-session bootstrap group

MapLibreVectorSourceBinding supplies explicit distinct dataset ids/revisions,
decoder profiles and fallback credit. MapLibreResolvedVectorSources.Prepare
copies exact ordinal bindings and one to256 examined root ids (including repeats),
normalizes/deduplicates/sorts demand and prepares immutable matching tile-set/HTTP/
decoder registrations. Known zoom/coverage exclusion remains explicit; root zoom
must fit the selected union. No clients, IO or owners are created by preparation.

Explicit overzoom0..8 is recorded with the preparation; enabled projection derives
nearest finite source ancestors and deduplicates shared sibling dependencies.
CreateCompositeTileSet uses the same allowance and existing required aggregate
wrapper/projection/decode/geometry budgets. CreateSourceGroup is a separate explicit
caller-owned native owner with existing per-source summed residency/admission
limits and no immediate requests. At most16 sources x256 root routes/4096 total
endpoints; source-specific entry caps still apply. Session/manager/group ordering,
tracked resident dependencies, all-required failure and source HTTP shutdown are
unchanged. Prepared dictionaries/root arrays do not retain mutable caller config.

This connects style URL/selected metadata preparation to the existing own map
session, not font/glyph/sprite acquisition/upload, dynamic viewport materialization,
general resampling, Browser or comprehensive renderer compatibility.

Full official Fallout Maps tile/HTTP224 passed/0 skipped
(/tmp/lumyte-prepared-sources-verified.log;530ms tests/37s group), including prior
transport/style/metadata/decode regressions. New preparation tests cover mutable
input snapshot isolation, wrapped/duplicate root demand, exact source/stage keys,
read-only views, aggregate owner/decode budget rejection, explicit shared ancestor
routes, disabled overzoom, invalid/missing/duplicate dataset bindings, root count/
zoom/Y validation and cancellation. A declaration analyzer issue was fixed before
successful full verification.

Real native loopback integration acquires the style URL, selects inline source
metadata without extra requests, prepares registrations and a composed style,
creates the explicit HTTP owner/manager, fetches and decodes both MVT sources,
bootstraps MapSession and records own drawing commands without additional HTTP.
Required source404 fails the composite rather than publishing partial data.
Session stop reaches zero session residency before manager/source-owner cleanup.
These are actual HTTP/decode/CPU-record checks, not new GPU pixel, official renderer,
Browser/AOT or full automatic-resource/materialization evidence. All verified
changes remain local/unpushed; comprehensive objective is unfinished.

## Local native polygon path sampling / fill-antialias group

Added immutable DrawingState2D.PathAntialias default true and recorder
SetPathAntialias(bool). Save/Restore/reset, immediate replay and retained scene
transform/clip rebasing preserve captured coverage. Only FillPath root shape
sampling changes: false tests winding at the physical target pixel center; paint
filtering and geometric clip sampling remain integrated independently. Native
path mode bit0 keeps nonzero/even-odd and bit1 selects hard shape coverage in both
fixed-record and generic shaders. No typed GPU record layout/size change, new
image/offscreen allocations, resource owner or submission lifetime change.

MapStyleLayer.WithFillAntialias literal/camera snapshots and strict resolver connect
fill-antialias to solid/dynamic-color and prepared image polygon fills. Feature
dependence rejects preparation; invalid camera outputs fail whole-record preflight
even without matching features. Defaults stay true; clones preserve the setting
through dynamic paint resolution. Disabled antialias suppresses the explicit
outline as required by the pinned fill-outline-color prerequisite, while existing
outline CPU charges remain conservative. Existing pattern-outline restriction,
source ownership clips, geometry/candidate budgets and stop/drain remain unchanged.
Caller canvas state is restored. No official edge-fringe/gamma/transition parity or
comprehensive coverage claim.

Verified with full official Fallout Drawing2D517 passed/0 skipped
(/tmp/lumyte-fill-antialias-native-verified.log;2s tests/39s group) and full
MapsSession686 passed/0 skipped including23 actual software-Vulkan tests
(/tmp/lumyte-fill-antialias-maps-verified.log;88s tests/124s group).
New native tests cover recorder lifetime/default/reset/save/restore, replay and
retained rebasing, both winding rules and encoded mode bits. Map tests cover
literal/camera flags through feature paint resolution, outline prerequisites,
strict invalid camera outputs and empty-layer zero-write preflight. New GPU
fixture performs24 readbacks across solid/prepared-image fills, zoom0/1,
DPI1/1.5/2 and immediate/retained nonidentity transforms, checking soft vs hard
diagonals, holes, interior/source alpha and complete buffer equality. Submission
pins retire after actual consuming completion. Mesa lavapipe evidence does not
establish hardware, Browser/AOT, legacy generic-shader pixel or official renderer
fringe/gamma parity. No implemented-unverified changes remain in this group;
all progress remains local/unpushed and the comprehensive objective is unfinished.

## Local directional/dynamic symbol collision padding group

MapLabelStyle.WithCollisionPadding snapshots support explicit Vector4 insets or
scalar/one-to-four component expressions. ResolveCollisionPadding returns CSS
top/right/bottom/left screen-axis logical pixels, independent of glyph scale,
rotation, local offsets, fitting dimensions or raster/SDF effects. Each configured
component is finite and bounded to[0,512]; the original constructor scalar and
CollisionPadding metadata remain backward-compatible. A literal snapshot resets
the expression. Icon import accepts scalar/short-array literals and feature/camera
expressions; text import requires a scalar camera-only number per pinned27.1.0
spec. Legacy function objects and interpolated padding-array type parity are not
claimed. Generic MapStyleExpression support remains the evaluator's bounded subset.

Singleton/curved/point recording and paired/fitted/variable-anchor component tests
use resolved directional boxes. Accepted boxes store the padded result; incoming
ink visibility subtracts the same directional values, avoiding accidental ink
clipping from asymmetric padding. Camera values validate before canvas writes
even with no matching features; feature values validate before layout lookup or
hidden-size omission. Conservative visibility adds resolved max inset or512 for
feature-dependent values, without scanning catalogs or accumulating clone margins.
Existing collision policies, source ownership/avoid-edge checks, candidate/label/
CPU budgets, optional-member ordering, resource pins and stop/drain remain intact.
No new GPU allocations, texture upload, resource acquisition or placement history.

Full official Fallout MapsSession711 passed/0 skipped including24 actual
software-Vulkan tests (/tmp/lumyte-collision-padding-complete.log;99s tests/135s
group). New CPU tests cover scalar/CSS normalization, immutable reset, invalid
camera outputs on absent layers, feature validation with missing layouts/zero
size, singleton/paired right-vs-left collisions and source-edge touching vs crossing.
Import tests reject text feature dependencies/array values and overlong icon arrays.
New actual Vulkan fixture48 readbacks covers feature-selected right/left icon
insets, camera-interpolated scalar text and paired symbols, zoom0/1 and DPI1/1.5/2;
visible/hidden pixels and complete dynamic/literal buffer equivalence verify that
padding changes placement rather than moving ink. A declaration analyzer error
and an edge fixture incorrectly expecting boundary-touching ink to reject were
corrected before full successful verification; product edge semantics unchanged.
No implemented-unverified changes remain in this group. Software Mesa lavapipe
is not hardware, Browser/AOT or official symbol history/golden parity. All changes
remain local/unpushed; comprehensive requested coverage is still unfinished.

## Local camera source-edge and paired optional-member policy group

MapStyleRule.WithAvoidSymbolEdges literal/expression snapshots preserve existing
filters, source geometry restrictions and sort keys. ResolveAvoidSymbolEdges
evaluates strict finite-camera booleans; no feature dependence or truthiness.
MapStyleLayer.WithOptionalMembers literal/expression snapshots retain paired
resources and fitting. ResolveIconOptional/ResolveTextOptional are used by both
feature eligibility and all ordinary/variable/fitted fallback decisions, avoiding
static/default flags accidentally discarding a permitted missing member. All
complete pair candidates still precede optional single-member fallback. Literal
resets clear expressions; null expression arguments retain existing literal flags.

The importer accepts all three camera boolean properties according to pinned
27.1.0 data-constant zoom declarations. Optional-member expressions require both
icon and text; existing singleton literal flags remain ineffective. Every visible
pass validates all camera flags before any canvas writes even if no feature or
layout matches. The same resolved edge policy checks actual ink/halo/directional
padding against original source tile bounds; camera flags do not change anchor
ownership, world copies, candidate capacity, visibility resources or source routes.
No placement history, extra retries, font/sprite IO, GPU owner or stop/drain changes.

First full official Fallout group verification passed: MapsSession730 passed/0
skipped, including25 actual software-Vulkan tests
(/tmp/lumyte-camera-pair-policies-group.log;114s tests/165s group). CPU tests cover
missing icon/text camera gating, strict null/number/string outputs for all three
flags on absent layers, immutable reset/dependency/target/finite-zoom guards,
variable fitted fallback precedence and candidate-budget zero-write rejection.
New Vulkan fixture performs60 readbacks: missing icon/text, blocked icon/text and
padded source-edge crossing, zoom0/1 x DPI1/1.5/2 x literal/expression styles.
Expected fallback/blocked pixels and complete buffer equality check actual own
renderer output near an original source boundary. No implemented-unverified work
remains in this group. Mesa lavapipe is not hardware, Browser/AOT, cross-tile
placement history or official renderer golden equivalence. Progress is local and
unpushed; comprehensive requested coverage remains unfinished.

## Local bounded glyph PBF bitmap / metrics preparation group

MapLibreGlyphDecoder uses existing protobuf-net.Core via MvtWireReader and
DecodeBudget rather than introducing a custom wire implementation. Explicit
expected font-stack identity and256-aligned Unicode range prevent unrelated
responses from becoming valid snapshots. Exactly one stack, matching range text,
unique required glyph fields/ids, correct wire types and strict UTF8 are enforced;
unknown legal wire fields skip within bounded input. Up to256 Unicode scalars
including supplementary planes are copied, with no synthesized missing glyphs.
Surrogate blocks/ids, oversized metrics, duplicate stacks/metadata/glyphs and
malformed/truncated/group wire encodings reject without partial publication.

Immutable CPU glyphs retain raw alpha bytes, source-unit width/height/advance and
signed bearings. The protocol's three-texel border is checked against bitmap
length; dimensions are bounded256 each, bearing magnitude/advance4096, and blank
glyphs require zero width/height/bitmap. No SDF contour/range/encoding profile is
inferred from bitmap appearance. Input hard cap4MiB composes with explicit profile
input/cumulative decode/reservation limits. MaxFeatures bounds glyph count,
MaxVertices bounds bitmap texels, MaxAttributeBytes bounds metadata/shared scratch.
Fixed256-entry scratch and final arrays/strings/records are charged conservatively;
PeakBuildBytes includes the full original input, not just the nested stack view.
Cancellation is checked before/after bounded scans and between fields/glyphs.
Callers must not mutate input during decode; final snapshots retain no input view.

This prepares CPU data only: no glyph URI acquisition/cache/font shaping, atlas
upload, native text binding, GPU pins or owner/stop/drain changes. Generic HTTP
scope still rejects percent-encoded paths; future font-stack URL integration must
provide narrow validated glyph-segment handling rather than loosening that policy.
Wire-field/border reference: MapLibre GL JS src/style/parse_glyph_pbf.ts
(<https://github.com/maplibre/maplibre-gl-js/blob/main/src/style/parse_glyph_pbf.ts>).
No glyph rendering compatibility is claimed from successful PBF parsing.

Full official Fallout Maps tile/HTTP243 passed/0 skipped
(/tmp/lumyte-glyph-range-complete.log;535ms tests/36s group), including19 glyph
regressions plus existing MVT/HTTP/style/source/resource lifecycle tests. Fixtures
cover bitmap copy isolation, signed metrics, empty glyphs/ranges, supplementary
Unicode through U+10FFFF, reordered/unknown fields, identity/type/duplicate/size/
truncation/UTF8 rejection, individual metric overflow, exact reservation success
and one-byte-short failure, profile input/decode/attribute/count/texel caps, hard
input cap and cancellation. A trailing-newline analyzer issue was corrected before
verification; final boundary hardening was followed by the complete suite again.
No implemented-unverified work remains in this group. No new GPU/Browser/AOT or
live glyph-service evidence is claimed. Changes remain local/unpushed and the
comprehensive objective remains unfinished.

## Local scoped glyph demand / native acquisition group

MapLibreStyleDocument.SelectGlyphs and immutable MapLibreGlyphSource select the
original-scope standard trailing /{fontstack}/{range}.pbf template. The fixed
prefix must be unencoded and contain no unknown placeholders/backslash. One to16
unique ordered font names are validated (<=256 UTF16 units each, no stack/path/
query/fragment/percent/control injection or malformed Unicode); only this single
font-stack segment is encoded. Original source and loader scopes are both checked
through immutable request proof. Generic HttpMvtPolicy encoded-path rejection is
unchanged; the public glyph loader accepts no arbitrary URI or validator callback.

Finite Plan consumes at most256 strings/65536 total UTF16 units, validates scalars,
deduplicates/sorts256-codepoint ranges, bounds request count by explicit<=256 and
policy entry capacity, and bounds returned conservative source/font/URI metadata.
Supplementary scalars do not create surrogate-half requests. Font/text input
containers are not retained. Preparation creates no HTTP requests, bitmap cache or GPU
owners. Returned metadata and CPU snapshots remain caller-owned with separate
aggregate budgets; limits are not process-wide .NET/TLS memory accounting.

HttpMapLibreGlyphLoader composes counted binary acquisition with the prior PBF
parser under the same nonqueued admission/linked caller-stop/total-deadline/owner-
stop lifetime. Constructor requires body cap within profile input and reserves
body+1 plus explicit decode reservation for every admitted operation; existing
shared reader buffer guards remain. Native redirects/decompression/cookies/proxy/
retry/cache stay disabled; borrowed-client trust/header and ownership rules remain.
The shared reader now has one binary core and the old strict UTF8/BOM JSON adapter,
so style/TileJSON behavior must continue passing the full regression suite. Stop
waits for actual body/response/parser cleanup, even uncooperative borrowed streams.

This is CPU acquisition only, not atlas packing/upload, inferred distance encoding,
font shaping, MapSession glyph rendering, automatic global cache or glyph-service
compatibility for every URL/server. Query/alternate template forms reject. No new
native drawing/submission pins, GPU owner transfer or Browser/AOT evidence here.

Full official Fallout Maps tile/HTTP276 passed/0 skipped
(/tmp/lumyte-glyph-acquisition-success.log;538ms tests/35s group), with33 new glyph
selection/transport regressions and all prior MVT/PBF/style/TileJSON/source tests.
Source fixtures prove Unicode/space/comma segment encoding, scalar range ordering,
container independence, immutable views, exact metadata budgets, font/path/scope/
template/count/Unicode guards and cancellation. Actual native loopback HTTP sends
the encoded font path and decodes copied bitmap bytes after response/owner cleanup.
Borrowed-client tests cover compression, declared and truly uncounted body caps,
wrong font/range PBF identity, redirect rejection then admission recovery, narrower
loader scope/no request, handler trust/header/aggregate reservation/input guards,
caller vs total deadline recovery, and nonqueued stop draining an uncooperative
body before response cleanup without disposing the borrowed client. Formatting/
declaration analyzers and a short-deadline test's incompatible default Retry-After
policy were corrected before full verification; transport safeguards were retained.
No implemented-unverified changes remain in this group. No live external glyph
service, new GPU rendering, Browser/AOT, atlas/upload/cache or official golden
parity evidence is claimed. Progress remains local/unpushed; objective unfinished.

## Local bounded glyph alpha-distance atlas / existing-owner integration group

MapLibreGlyphAtlas.Prepare accepts one exact font stack across1..16 unique decoded
ranges and at most4096 glyphs. ID-sorted deterministic shelf packing does not rotate
or reinterpret bitmaps. Fixed dimensions4..4096 and explicit preparation budget
bound pixels plus conservative serialization/manifest/metrics/scratch charges;
source-range residency remains separately host-budgeted. Packing/capacity checks
precede the large pixel allocation. Cancellation runs between ranges/glyphs/rows.
CPU RGBA8 retains raw bytes in alpha, zero RGB and a one-texel clear gutter around
each copied bitmap. Output retains only copied metrics/font identity/regions,
pixels and prepared manifest, not source range/bitmap references.

MapLibreGlyphAtlasEntry retains source bearing/ink dimensions/advance and the full
three-border bitmap region under deterministic `g<scalar>` keys. Blank glyphs retain
advance but have no sprite region. Explicit pixelRatio does not shape, position or
kern text. Every rendered manifest entry is SDF; caller-verified distance encoding
is required and declared halo padding cannot exceed protocol border3. No guessing
of distance range/contour, mixed physical encoding or implicit reshaping occurs.

The existing MapSpriteAtlasOwner.AdoptSdfUploaded can consume this manifest and
encoding after a host-confirmed raw-linear RGBA8 upload. Existing explicit uses
must pin all prepared sprites/draw lists through their consuming submission's real
completion, including retained replay. Preparation itself creates no GPU resource,
new owner type, upload manager/cache or stop/recovery behavior. One-texel gutters
isolate base-level bilinear samples, not arbitrary mip/aniso footprints. Native
text/run integration and automatic upload/device-loss recovery remain unfinished.

Full official Fallout Maps tile/HTTP280 passed/0 skipped
(/tmp/lumyte-glyph-atlas-cpu-verified.log;519ms tests) and MapsSession731 passed/0
skipped including26 actual software-Vulkan tests
(/tmp/lumyte-glyph-atlas-gpu-verified.log;115s tests/153s group). New CPU fixtures
cover reversed range ordering/fingerprints, exact alpha bytes and clear gutters,
source-unit signed metrics/blank advances, explicit pixelRatio, immutable output,
exact preparation budget vs one-byte-short, shelf fit/overflow, duplicate ranges/
font identities, hard dimensions/padding and mid-enumeration cancellation.

New Vulkan fixture decodes two distinct analytical PBF glyph fields, packs them,
performs a host-confirmed raw-linear GPU upload and adopts the existing SDF owner.
Twelve readbacks across halo off/on and DPI1/1.5/2 compare immediate vs retained
nonidentity transforms, distinct source regions, fill alpha, independent halo
alpha, halo-only/outside pixels and actual consuming-submission retirement. Type
style analyzers were corrected before final full verification. No implemented-
unverified work remains in this group. This verifies glyph fields as prepared SDF
symbols, not automatic shaped text, upload recovery, hardware, Browser/AOT or
reference renderer golden parity. All progress remains local/unpushed and the
comprehensive requested objective is unfinished.

## Local explicitly positioned glyph runs / MapLibre text-field integration group

MapPreparedGlyphRun copies at most4096 explicitly positioned nonblank SDF glyph
quads per text key. Caller-supplied full padded bounds, typographic advance bounds,
line count, font/size/layout metadata define the run; no interpretation of text as
shaping instructions, kerning, baseline placement, blank advance inference or font
loading occurs. Positions/bounds/endpoints are finite and bounded65536; line counts
1..256, text keys<=16384 units and explicit cumulative preparation bytes bound
paths/geometry/bindings before allocation. Empty runs can represent no visible ink.
MapLibreTextCatalog.FromGlyphRuns copies<=4096 exact keys,<=65536 glyph bindings
and a bounded font contract under its own cumulative snapshot budget. Source
containers are not retained; borrowed GPU storage remains separately host-owned.

The text importer preserves typed glyph layouts and bindings instead of replacing
field masks with solid recolored rectangles. Run-space padded geometry controls
placement/collision/line sampling; separate cached local paths and origin rebasing
control sampling, so point scale/rotation and curved tangents do not displace atlas
UVs. Literal/feature/camera text color/opacity feed the field's ink child, not its
mask. Halo width/color use existing independent-alpha SDF passes and strict source
padding preflight. text-halo-blur now accepts bounded logical outward linear fade
for typed field runs only; ordinary outline text still rejects the property. This
is not Gaussian filtering or verified official glyph gamma/group-opacity parity.

Point and line/line-center use existing candidate/sort/overlap/anchor/source-edge/
geometry/CPU limits. Field text may remain a paired companion under existing fit
eligibility; using a whole multi-glyph run as a fitted icon is explicitly rejected.
The old vector catalog/recoloring route is unchanged. New typed bindings create no
HTTP, glyph fetch, GPU upload/owner or submission/stop behavior; every retained or
immediate use must still pin the atlas externally through consuming completion.
Automatic shaping, cache/upload/recovery and comprehensive specification coverage
remain unfinished. Caller metadata is a contract, not verified backend shaping.

Full official Fallout MapsSession739 passed/0 skipped including27 actual
software-Vulkan tests (/tmp/lumyte-prepared-glyph-text-group.log;126s tests/177s
group) and Maps tile/HTTP280 passed/0 skipped
(/tmp/lumyte-prepared-glyph-http-group.log;533ms tests/36s group). Seven new CPU
cases cover negative/per-glyph origins, original field regions/view identity,
local path coordinates, independent alpha/halo contour scaling for point and
line-center, immutable source containers, preparation/position/type/count/budget/
cancellation guards and recording/source-padding zero-write rejection.

New Vulkan text fixture performs72 readbacks: decoded/packed glyph fields bound to
text-field catalogs, point vs line-center, size16/32 and point0/90 rotation,
feature color/camera opacity/halo/fade vs literals, DPI1/1.5/2 and retained
nonidentity replay. Field interior/halo-only/outside pixels and full-buffer
equivalence pass under actual atlas consuming-submission retirement. No group
regression failures remained; no implemented-unverified work remains in this group.
Mesa lavapipe is not hardware, Browser/AOT or official shaping/golden parity.
Text positioning is still explicit host work, not automatic complex-script layout.
All progress remains local/unpushed and comprehensive coverage remains unfinished.

## Owned shaped-outline to true-distance text atlas

`MapLibreTextDistanceAtlas.Prepare` connects existing owned outline text catalogs
through Lumyte's managed MTSDF generator: raw-linear RGBA8 uses true distance in
alpha, zero RGB, explicit distance range and known contour0.5. Deterministic
ordinal text/glyph shelves reserve control-hull dimensions, gutters, segment,
image and cumulative scratch/metadata charges before generation; bounded calls
check cancellation before/after, copy rows check stop individually. At most4096
fields/4096 segments each, dimensions4..4096 and per-field cap<=2048. Sources and
native fonts are not retained. This is not inferred remote PBF encoding.

`Bind` validates supplied borrowed field regions, resolution and explicit profile
and constructs typed glyph-run catalogs automatically from copied shaped origins.
Optional verified ink rectangles preserve original text anchors/advance while
`PaddedBounds` separately tracks full sampled quads and visibility margin. The
original two-argument glyph placement constructor and deconstruction remain.
Parley `PrepareDistanceAtlas` adds registered-font shaping with independent outline
and generation budgets; no automatic font acquisition. Actual upload, cache,
resource budgets, consuming-submission retirement, stop/drain and recovery remain
explicit host responsibilities. No IO, native allocations or uploads in Record.

Verified local group: full official Fallout Parley4 passed/0 skipped with real
Latin/Japanese registered fonts and engine-disposal isolation
(/tmp/lumyte-owned-distance-parley-verified.log), MapsSession743 passed/0 skipped
including28 software-Vulkan tests
(/tmp/lumyte-owned-distance-render-verified.log;2m9s tests), and Maps tile/HTTP280
passed/0 skipped (/tmp/lumyte-owned-distance-http-verified.log;532ms tests).
New CPU tests exercise automatic origins, unchanged anchor/advance/font metadata,
namespace binding, exact budget and one-byte-short, field/atlas caps, cancellation,
and ink/padded bounds separation. New Vulkan fixture24 readbacks covers automatic
binding, point/line-center, zoom size16/32, point rotation0/90, independent ink/halo
alpha and outward fade, DPI1/1.5/2, nonidentity immediate/retained full-buffer
comparison and actual consuming-submission retirement. Real-font shaping and
synthetic-field GPU rendering are separate evidence, not a real-font GPU golden.
Initial analyzer failures were fixed before successful complete suites. No
implemented-unverified work remains in this group. All changes local/unpushed.
This is Mesa lavapipe, not hardware/Browser/AOT/official shaping or image parity.
Automatic font acquisition/cache/upload/recovery, global ordering/history, line
patterns/gradient/blur and other ledger gaps remain; comprehensive work is unfinished.

## Global explicit symbol-sort-key pass

Explicit symbol keys now collect all eligible source features across the current
pass's DrawItems and visible world copies before collision/placement. Ascending
finite key is primary; a captured traversal index is the stable tie-breaker.
Lower-key colliding labels get first opportunity, while higher-key overlapping
labels paint later, independent of which source tile was loaded/enumerated first.
Ties retain normalized tile/copy/source-layer/feature traversal, not input demand
or asynchronous publication order. Source-mode unsorted passes and polygon/line/
circle sorting stay unchanged. The following z-order group adds viewport painter
sorting; persistent history ordering is not implemented.

One immutable task references the already adopted source, placement and feature;
no native owners, data copies, IO, uploads or persistent history are added. Full
record preflight charges256 bytes per eligible feature-copy plus existing sorting
scratch and candidate/output charges; total tasks per pass are capped at65536,
including zero-path features. Aggregate overflow/invalid keys reject before canvas
writes. Existing point/polygon/curved/repeated labels, paired optional/fitted/
variable-anchor handling and source ownership share one per-feature placement
method; collision acceptance and GPU lifetime contracts remain unchanged.

Verified: complete official Fallout MapsSession755 passed/0 skipped, including29
actual software-Vulkan tests (/tmp/lumyte-global-symbol-sort-complete.log;2m17s
tests). Eight new CPU cases cover collision/painter priority with reversed
cross-tile key assignment and stable ties under reversed input demand. Three
preflight cases cover65538 aggregate empty-path feature copies, tiny CPU budget
and an invalid key in a later tile, all zero-write failures. New Vulkan fixture24
readbacks verifies cross-boundary low-key collision selection/high-key painter
order atDPI1/1.5/2, reversed key assignment and transformed immediate/retained
full-buffer equivalence. Existing text, pairs, variable/fitted/curved placement,
world-copy, ownership and resource regressions pass unchanged. Initial declaration
analyzer and fixture byte/immutable-array type errors were fixed before successful
full verification. No implemented-unverified changes remain in this group. No
hardware/Browser/AOT or official global bucket/history/viewport-y parity claim.
All progress local/unpushed; comprehensive coverage remains unfinished.

## Symbol source/auto/viewport-y painter policy

Immutable MapStyleLayer.WithSymbolZOrder literal/camera-only enum and strict
ResolveSymbolZOrder support auto/viewport-y/source. Hand-written API defaults to
Source for compatibility; importer defaults to Auto for icon/text/paired layers.
Auto/Source prefer explicit keys. Explicit ViewportY disables key evaluation and
key placement sorting. Viewport painter sorting, when active, defers only accepted
label components until pass end, sorts original projected anchorY ascending and
stable accepted index, then draws existing cached geometry/transforms/fields.
Point, polygon, repeated and curved line candidates all carry their actual anchor;
pair/fit/variable alternatives share one anchor rather than sorting offset glyphs.
Collision priority remains the source/key placement result, not Y sorting.

Queue references are transient under Record's existing entry guard and are cleared
in finally even on errors. Each candidate component reserves an additional256
bytes under full preflight; existing cumulative glyph/candidate/output budgets and
MaxLabelCandidates cap cover retained arrays. No new IO/upload/native owners,
persistent history or stop/drain changes. Direct typed numeric sort values now
accept expression numeric representations (double/float/long/ulong/int/decimal),
including feature IDs, without string/bool coercion; nonfinite results reject.

Reference consulted: maplibre-gl-js src/data/bucket/symbol_bucket.ts (main fetched
2026-12-06, SHA256 4fb4f11ae50352c4fb80474733be13bd635194fefe85ab6ba24a1aae1095f052),
constructor canOverlap/sortFeaturesByKey/sortFeaturesByY and index sorting. The
implementation follows renderer canOverlap (non-never overlap OR ignore=true),
not current style prose's contradictory ignore=false wording. This discrepancy,
reference pixel-Y rounding/reversed feature-index ties, bucket segmentation and
placement history remain explicit parity gaps; our equal-Y order stays stable.
Verified full official Fallout MapsSession779 passed/0 skipped, including30
actual software-Vulkan tests (/tmp/lumyte-symbol-z-order-success.log;2m29s tests,
3m05s group), plus Maps tile/HTTP280 passed/0 skipped
(/tmp/lumyte-symbol-z-order-http.log;534ms tests/35s group). Nine new CPU scenarios
cover default/auto/source/viewport key precedence, overlap vs ignore-placement and
repeated-record queue cleanup; camera switching/literal reset/dependency/enum
checks, three malformed camera output cases and ten numeric representation guards
also pass. New Vulkan fixture36 readbacks verifies native source/viewport/auto
foreground divergence, keys opposing anchorY, DPI1/1.5/2 and transformed immediate/
retained whole-buffer equivalence. Initial analyzer failures were fixed; new tests
also exposed and fixed direct ulong feature-ID keys rejected by the former
double-only resolver. All complete suites passed after that correction. No
implemented-unverified work remains in this group; all changes local/unpushed.
No hardware/Browser/AOT, official rounding/tie/bucket/history/golden equivalence
is claimed. Comprehensive coverage and other ledger gaps remain unfinished.

## Prepared line text rotation/alignment group

MapSymbolRotationAlignment and immutable MapLabelStyle.WithRotationAlignment
literal/camera-only policy connect text-rotation-alignment auto/map/viewport/
viewport-glyph for prepared point and AlongLine text. Auto selects tangents for
line and viewport for point. Whole-label Viewport uses source anchor plus rotated
local offset with one shared paragraph transform; ViewportGlyph keeps line-following
glyph centers but their axes in viewport coordinates. Map alignment retains
existing direction normalization and tangent bend checks. Explicit text-rotate
now composes literal/feature/camera rotation with tangent or viewport glyph axes;
source positions stay separate from field sampling coordinates. Whole viewport
captions rotate around the paragraph anchor. Current camera has bearing/pitch0;
point map/viewport equivalence is not general camera alignment support.

Only actual nonzero line segments produce viewport anchors; short valid segments
can carry a wider viewport caption without imposing along-line text length.
Legacy hand-written LineCenter admission remains unchanged. All prepared line
catalogs still require one line. Existing candidate/CPU/output preflight,
source/fallback/world-copy anchor ownership, collision padding/halo, painter queue
anchorY and GPU use/submission/stop-drain contracts are preserved. Alignment is
strictly prevalidated even with absent features; no shaping/network/native owner/
cache/upload machinery is added inside Record. Existing point-named rotation API
is retained for source/binary compatibility. Official curved shaping/vertical text/
nonzero camera/reference pixel equivalence remain unfinished.

Verified complete official Fallout MapsSession796 passed/0 skipped, including31
actual software-Vulkan tests (/tmp/lumyte-line-orientation-complete.log;2m41s
tests). Seven CPU transform scenarios cover map/auto/viewport/viewport-glyph with
additional0/90 rotation; a camera alignment/feature rotation and clone/reset/enum
fact, five malformed camera-output cases with no source features, a short valid
line case and two empty/collapsed line cases pass. New native fixture36 readbacks
covers three concrete modes x camera rotation0/90 xDPI1/1.5/2 x immediate/retained:
known glyph centers, distinguishing rotated edges, outside ink and transformed
whole-buffer equivalence. Nullable line-layout guard fixed, obsolete point-only
rotation rejection tests updated to invalid enum/unsupported legacy placement,
and final full suite rerun after degenerate-line hardening and viewport-glyph
completion. No implemented-unverified work remains in this group; changes remain
local/unpushed. Mesa lavapipe is not hardware/Browser/AOT or official golden/
curved-shaping/pitch parity. Comprehensive coverage and other ledger gaps remain.

## Rigid prepared line icons

WithRigidLinePlacement clones fixed point geometry into line-center/repeated
AlongLine candidates but keeps every icon geometry component under one original
point-anchor transform, never spreads components along a curved text baseline.
Map/auto compose source tangent with additional icon rotation; viewport keeps
whole-icon axes in screen orientation. Local point offset follows combined
scale/rotation, preserving color/SDF sampling and original source regions. Camera
spacing/upright/alignment share strict existing preflight/resolvers; icon alignment
rejects viewport-glyph. keep-upright defaultsfalse and normalizes source direction
before additional icon rotation. Short nonzero lines accept rigid icons without
requiring icon width to fit source path; collapsed/empty paths remain omitted.

Existing copied vector/raster/SDF catalogs, selector/opacity/halo, source-anchor
ownership, global sort/painter queue, candidates/CPU/output/label reservations and
actual consuming-submission retirement/stop-drain remain shared. No new IO,
uploads, native owners, atlas encoding inference or layout work inside Record.
Optimized literal vector symbols retain their precomputed local anchor; point
styles are not mutated. Line fitting/variable anchors explicitly reject; the next
group below adds coupled line pairs.
Point pair/fitting behavior remains unchanged. Official repetition/history,
combined-rotation upright parity and nonzero bearing/pitch remain unverified.

Verified full official Fallout MapsSession814 passed/0 skipped, including32
actual software-Vulkan tests (/tmp/lumyte-rigid-line-icons-complete.log;2m56s
tests). Seventeen new CPU cases cover rigid multi-geometry transforms, map/viewport/
auto and additional rotation, reversed/upright direction, camera spacing and
alignment, immutable clone guards, optimized literal anchors, strict empty-source
camera policy errors, and short/collapsed/empty line admission. New native fixture
72 readbacks covers vector/color bitmap/explicit SDF x map/viewport x camera0/90
rotation xDPI1/1.5/2 x transformed immediate/retained equivalence. Local offset
changes actual sample centers; color source alpha is preserved and fields tint
with independent opacity, with real upload/consuming-use retirement. Initial XML
analyzer and one-world repeat fixture corrections were completed; color-only
fixture initially requested unsupported tint and was corrected to remain untinted,
not by changing that product restriction. Complete suite passed after corrections.
No implemented-unverified work remains in this group; all progress local/unpushed.
Mesa lavapipe is not hardware/Browser/AOT or official repetition/upright/golden/
paired-line parity. Comprehensive coverage and remaining ledger gaps persist.

## Coupled prepared line icon/text placement

PairedSymbols accepts fixed point pairs or rigid-line icon + nonrigid AlongLine
text. Importer prepares each component with its own alignment/upright/rotation/
local offsets and shares one source path repeat/center anchor. Each component may
reverse the same projected path independently; at most one reversed path array is
shared per original path, with distance adjusted to keep the same physical source
anchor. Font axes/field sampling do not change icon geometry or source ownership.

Both members test earlier accepted boxes independently, not against each other.
Required missing/blocked/curvature/edge-failing components suppress the pair;
optional flags permit the surviving member, including a capacity-safe one-slot
fallback. Both-fit pairs are preferred; text-only precedes icon-only when both are
optional and only one acceptance slot remains. Accepted component overlap/ignore
metadata and painter anchorY stay independent/shared respectively. Camera spacing
must match between components and is validated even without source features;
existing component-factor candidate/CPU/output/label reservations cover both.
Static fit:none works, actual/dynamic line fitting and variable anchors reject.

The integration also fixes double screen translation in singleton rigid line
icons and whole-viewport line text: their PointGlyphs omit screen translation
when RecordLabel applies it; pair components include it exactly once before
bounds/collision. No acquisition/shaping/upload/new native owners/history in
Record, and actual submission use/stop/drain contracts remain unchanged. Official
joint line anchor/history/golden/curved-shaping equivalence is not established.

Verified complete official Fallout MapsSession835 passed/0 skipped, including33
actual software-Vulkan tests (/tmp/lumyte-line-pairs-complete.log;3m06s tests).
Twenty new CPU cases cover camera missing-member gates, independently reversed
component orientation, blocked translated members, accepted-capacity fallback,
repeated pair counts/candidate budget/empty-source spacing mismatch, explicit
fit:none and unsupported fitting guards, plus exact one-time singleton screen
translation. New native fixture48 readbacks covers SDF icons with vector map/
viewport text, independent offset/rotation/screen translation/opacity, camera
required/optional missing-member states, DPI1/1.5/2 and nonidentity immediate/
retained full-buffer equality with actual consuming-submission retirement.
Declaration analyzer issues were fixed before the successful full suite. No
implemented-unverified work remains in this group; all progress local/unpushed.
Mesa lavapipe is not hardware/Browser/AOT or official coupled-anchor/history/
curved-shaping/golden parity. Comprehensive coverage and remaining gaps persist.

## Unified strict numeric style values

One internal MapStyleNumber validator accepts finite primitive CLR numbers
(double/float/long/ulong/int/uint/short/ushort/byte/sbyte/decimal), not booleans,
characters, strings or arbitrary convertible objects. Expression numeric operators
and type assertions, symbol scalar/vector offsets/scale/rotation/opacity/halo/fade/
padding, camera line policies, geometry translate/offset/gap/blur, pattern opacity,
fit padding and stable sort use the same representation boundary. Existing per-
property range/float-cast limits remain; there is no new clamping or string coercion.
Dynamic geometry numeric paints/round-limit/dash elements no longer call broad
Convert.ToDouble on arbitrary values. Explicit to-number is unchanged. Existing
null-to-literal fallback in dynamic paints remains, not full default/type inference.

The O(1) validator allocates no catalogs/arrays/native owners and performs no IO;
only known sealed primitive conversions run. Existing bounded expressions,
recording preflight/capacities, immutable source snapshots and submission/stop-drain
contracts stay unchanged. Raw MVT retains its own typed scalar wire representation;
hand-authored readonly mixed numeric arrays exercise vector components but no wire
array format or GeoJSON support is added. Comprehensive coverage is unfinished.

Verified full official Fallout MapsSession867 passed/0 skipped, including34
actual software-Vulkan tests (/tmp/lumyte-style-numeric-complete.log;3m25s tests),
and Maps tile/HTTP280 passed/0 skipped
(/tmp/lumyte-style-numeric-http-complete.log;533ms tests). Thirty-one new CPU cases
cover11 CLR numeric representations across scalar/vector policies and operators,
6 nonnumeric/nonfinite rejections,6 dynamic paint string/bool zero-write guards,
2 dash guards, explicit opt-in conversion and5 actual decoded MVT scalar wire
formats. New native fixture45 readbacks decodes actual float/double/int64/uint64/
sint64 fields into circle radius/opacity and vector symbol size/rotation/opacity,
compares full literal/expression buffers atDPI1/1.5/2 and nonidentity retained
replay, and asserts independent interior/rotation/outside pixels. Declaration
analyzers and a fixture inspecting circles through a path-only helper were fixed
before successful complete suites. No implemented-unverified work remains in this
group; all changes local/unpushed. Mesa lavapipe is not hardware/Browser/AOT or
full official defaults/typechecking/operator/pixel parity. Remaining coverage gaps
and comprehensive objective persist.

### Explicit scalar/color conversion group

Added explicit to-boolean (null/false/zero/empty string false; arrays and colors
true) and strict color-only to-rgba, returning a readonly four-number straight-
alpha array with RGB in 0..255. Compose with existing length/at operations;
strings require explicit to-color first. Existing expression node/execution and
string bounds remain; conversion adds only a fixed four-element result, no
native owner, IO, upload or shutdown changes. Full official Fallout Session suite:
844 passed, 34 GPU skipped, 0 failures (/tmp/lumyte-explicit-conversion.log).
Eleven added cases cover truthiness, alpha/channel preservation, composition,
strict input and arity. This group has CPU verification only, not new GPU or
official differential coverage. Comprehensive implementation remains incomplete.
All changes local; publication remains stopped.

## Bounded object expression group

- Immutable object literals, nested two-argument get/has, object assertion with fallback, and typeof object are supported. Missing keys return null; has distinguishes present-null from absence; ordinal keys are case-sensitive.
- Object/array literal trees share a 4096-node preparation limit per literal, in addition to JSON size/depth bounds. Dictionaries and arrays are read-only and independent of the JSON document. No network, GPU ownership or Record IO introduced.
- CPU Session regression: 850 passed, 34 GPU skipped. Official object differential, static inference/default fallback and comprehensive rendering compatibility remain open; property counts are unchanged.

## Typed array assertion group

- array assertions support untyped values, number/string/boolean item metadata, optional exact length or null length, and lazy ordered fallbacks. Assertions do not coerce string/boolean elements to numbers.
- Referenced upstream expression/definitions/assertion.ts to match metadata argument positions; static type inference and official differential execution are still incomplete.
- Each examined item consumes the shared evaluation budget; arrays and declared lengths are capped at4096. Successful assertions return the same read-only array, without copying it during recording.
- Group boundary verification: Session870 passed,34 GPU skipped,0fail;20 regression cases include syntax/range/type rejection, fallback laziness and repeated scan budget exhaustion. No new property coverage or GPU parity claimed.

## Official object/array/conversion comparison group

- Pinned official corpus expanded517→640 cases with recursive object-result comparisons. Fixed typeof array element/length descriptions, surrogate-safe object JSON stringification and to-rgba CSS string color coercion.
- Array type scans charge the execution budget; no GPU/resource ownership changes. Session870 passed,34 GPU skipped; official corpus is one test containing640 comparisons, not640 extra xUnit tests.
- Native own-key lookup intentionally differs from inherited JavaScript prototype lookup. Prototype inheritance parity remains open and excluded from passing corpus counts. Static inference/defaults, full upstream fixtures and rendering parity remain incomplete.

## Finite glyph preparation group

- Added LoadPlanAsync and immutable MapLibreGlyphBatch to connect unique Unicode range plans to counted HTTP/decode. Entire scope validation precedes IO; sequential range decoding reserves full scratch beside accumulated retained CPU data.
- Preserves caller cancellation and reader stop/drain; no partial batch on failure, no implicit retries/cache/parallel admission, no native/GPU owners. Empty plans after stop reject. Retained snapshots remain independent after loader disposal.
- Tile/HTTP suite283 passed,0skipped; includes immutable/order/dedup/budget/pre-cancel checks and uncooperative-body shutdown through both single and plan routes. No rendering/property-count/GPU compatibility increase claimed.

## Explicit CPU glyph snapshot cache

- Added host-managed bounded count/bytes LRU storage with monotonic fixed TTL, exact URI/font/range identity and immutable borrowed results. Expiration pruning, atomic same-key replacement, oversized-entry rejection without eviction and disposal reference release are supported.
- No automatic HTTP cache is claimed: host must authorize retention using response/auth policy and revalidate current scope before reuse. No IO/revalidation/coalescing/persistence/native ownership occurs; outstanding borrowed snapshots remain independently host-budgeted.
- Tile/HTTP regression285 passed,0skipped. CPU cache tests cover fixed expiration despite hits, URI isolation, LRU, exact replacement charges, undersized/oversized limits, wrong identity, invalid config and post-disposal read/write rejection. No property-count or GPU parity change.

## Scoped CPU glyph reuse through atlas preparation

- Finite glyph plan loading can borrow an explicit host-authorized cache. All scopes validate before hits, no automatic miss insertion, no revalidation/cache-control claim. Cached-only batches need retained-memory capacity but no decoder scratch reservation.
- Batch.PrepareAtlas keeps source range retention inside the combined preparation budget and forwards explicit encoding, cancellation and existing one-font/16-range limits.
- Tile/HTTP285 passed0skip. Extended pipeline tests verify no repeated HTTP on full hits, exact range references/charges, undersized cached batch rejection, narrower-policy rejection before IO, atlas pixel determinism, exact peak bound and cancellation. GPU upload integration remains open.

## Explicit GPU glyph upload operation

- Added generic-device MapLibreGlyphUpload with checked row-aligned staging, explicit copy/sample barriers and per-operation CPU/staging/logical-destination charges before allocation. No Vulkan-specific dependency in production code and no IO/upload inside Record.
- StartAsync returns an owned submitted operation. CompleteAsync only transfers destination/view/sampler into MapSpriteAtlasOwner after confirmed completion. Cancelling the wait retains in-flight resources; untransferred disposal waits without cancellation, and failed waits/cleanup retain progress for retry.
- Native glyph pixel fixture now uses the production upload operation rather than a test-only uploader. It checks pre-cancel/budget rejection, cancelled completion then successful retry, single transfer, abandonment/drained repeated disposal and existing glyph alpha/halo/DPI/immediate-retained equality.
- Session904 passed0skip including34 actual Vulkan tests; tile/HTTP285 passed0skip. Opaque driver memory, wait/device-loss failure injection, global upload scheduling, device recovery and Browser validation remain incomplete.

## Shared color/SDF upload group

- Generalized verified upload ownership into MapSpriteUpload in the own 2D map core, with an unchanged glyph adapter. Added sRGB color texture/nearest sampling and explicit all-SDF linear UNORM mode, checked source-memory/manifest/reservation compatibility before native allocation.
- Copies source bytes before StartAsync returns; source mutation afterwards cannot alter submitted staging. Destination transfers only after completion; existing cancelled-wait/drain/retirement rules remain shared, not duplicated.
- Native raster pixel fixture now uses production upload and verifies bad length/source charge/mode/budget rejection, source mutation independence, atlas subregions, color/alpha/rotation/DPI; glyph suite continues through same implementation.
- Session904 passed0skip including34 Vulkan tests; tile/HTTP285 passed0skip. Mixed-format atlases must still be split. Global scheduling/device recovery/driver memory proof and Browser parity remain open.

## Mixed source sprite partition group

- Added bounded deterministic SelectFormat metadata views with original name/region/content/stretch/density retained, plus atomic AcquireUnqualified across up to16 separately uploaded partitions.
- Existing catalog acquisition shares one rollback/use-retirement implementation. Duplicate logical names reject; no hidden prefixes are injected. Mixed source pixels upload into separate sRGB color and linear SDF textures through the production uploader.
- CPU partition metadata/identity/cancel/exact-cap tests and native mixed sprite fixture now cover one mixed source atlas partitioned into two physical textures. Native checks include duplicate/entry-limit lease rollback, style selection, pattern color, SDF tint/halo/blur at DPI1/1.5/2; other consumers retain original icon/mask names.
- Session905 passed0skip including34 Vulkan tests. Full texture pixel allocations are duplicated, not repacked; host budgets both. Global automatic resource orchestration/recovery and full official/Browser parity remain incomplete.

## Compact physical sprite partition group

- Added CropToEntries descriptor rebasing and CropFormat independently owned pixel copying with aggregate source/metadata/temporary/output preparation bounds. Names, dimensions, source-relative content/stretch and density stay invariant.
- CPU regression checks exact source texels, deterministic revision, source-disposal independence, missing format/low budget/cancellation/disposed source rejection. Native shared mixed fixture now uploads cropped2x2 color plus10x10 SDF instead of two12x10 textures: logical RGBA destination bytes960→416 in this fixture, not driver RSS.
- Session906 passed0skip including34 Vulkan tests; existing pattern/tint/halo/blur/line/combined-source pixel consumers retain their expected output. Rectangular cropping does not repack internal gaps or add padding; global resource orchestration/recovery and full official/Browser coverage remain open.

## Fitted point symbol paint translation group

- Removed the unnecessary screen-translation preparation restriction for unrotated point fitting. Icon/text paint translations are independent post-layout shifts, not inputs to fitted text dimensions; fitting retains local anchor/offset/content/padding semantics.
- Fitted affine and sliced placements now apply resolved icon translation once. Text uses its existing point transform; collision/edge/viewport checks see translated geometry and reservations/margins use existing bounded pathways.
- Four new CPU comparison cases cover width/height/both, doubled intrinsic scale, independent opposite text translation and camera icon translation, checking scale invariance and exact per-component deltas.
- Full Session910 passed0skip including34 Vulkan tests. Nine-patch native fixture validates camera icon shift plus independently shifted hidden text across border/content/multi-stretch, opacity, scale and DPI cases. Official paint-order pixel parity/rotation/line-fit remain incomplete.

## Fitted icon offset/anchor semantics group

- Reviewed upstream GL JS symbol/shaping.ts fitIconToText: active fitting ignores icon-anchor, applies icon-offset in intrinsic icon-size units, and centers unfitted axes on text bounds. Own renderer now follows that ordering for affine and sliced point sprites.
- Removed unnecessary centered-anchor/zero-local-offset guards. Literal and feature/zoom offset expressions use existing bounded preflight, margins and translated collision geometry; rotation/halo restrictions remain.
- Extended CPU width/height/both and feature-offset comparisons verify ignored bottom-right icon anchor and intrinsic scale2 offset rather than fitted scaling. Corrected anchored-width/height expectations to text-center on the unfitted axis, instead of retaining the old feature-center bug.
- Session910 passed0skip including34 Vulkan tests. Nine-patch fixture verifies ignored icon-anchor, feature offset scaled at icon-size1/2, camera paint shift and independent text paint shift across border/content/multistretch/DPI/opacity cases. Full official golden/rotated/line fitting remain incomplete.

## Strict flat-camera pitch policy group

- Added typed immutable four-policy metadata and literal/camera import support for circle pitch scale/alignment and text/icon pitch alignment. Defaults and enum sets match pinned style-spec27.1.0; feature dependence rejects.
- Zero-pitch orthographic MapCamera makes these modes visually equivalent; this is explicitly limited flat-camera support, not tilted/perspective rendering. Auto is retained, not converted into an invented camera projection.
- Recording preflight validates all configured camera policies before writes, even without matching features. Dynamic circle paint keeps these properties out of scalar paint extraction. No renderer resources or perspective transforms are added.
- Session925 passed0skip including34 Vulkan tests. Ten metadata/clone/mode cases and five zero-write invalid-result cases added; native circle blur/stroke, raster icon and paired nine-patch fixtures retain original pixel expectations with explicit flat policies. Full pitched/Browser/reference projection coverage remains open.

## Independently rotated text in fitted point pairs

- Removed the unnecessary text-rotation gate for prepared fitting text while retaining a separate strict no-rotation guard for fitted icons. Prepared layout bounds remain the fit input; text uses its existing independently rotated point glyph path.
- New visible native fixture draws a blue fitted frame plus white text at0/90 degrees (feature expression), checks distinguishing interior/exterior/frame pixels at DPI1/1.5/2 and nonidentity immediate/retained full-buffer equivalence.
- Full Session925 passed0skip including35 Vulkan tests. Replaced the old unsupported-text-rotation case with actual positive rendering coverage; no reshaping, rotated sliced-icon clip, line fitting or official golden parity claim.

## Affine fitted icon rotation group

- Added independent fitted icon rotation for vector and non-stretch sprite catalogs. Rotation composes around the original anchor before paint translation, preserving intrinsic local offsets and text's independent orientation.
- Finite matrices validate in the existing fit preflight. Stretch-sliced catalogs retain explicit import rejection; hard ownership clips are not approximated by larger axis-aligned boxes. Prepared boolean compatibility avoids scanning sprite catalogs during Record.
- Existing visible native frame/text fixture now tests all four0/90 icon/text orientation combinations, including camera icon and feature text expressions, DPI1/1.5/2, distinguishing wide/tall frame and text pixels and nonidentity immediate/retained equality (24 readbacks).
- Session924 passed0skip including35 Vulkan tests. Removed obsolete blanket vector-icon rotation rejection; sliced-rotation rejection is explicitly tested across native nine-patch profiles. Full bitmap/SDF-fit rotation-specific golden fixtures, arbitrary-angle official parity and rotated slice clipping remain open.

## Upload completion/cleanup failure recovery group

- Added a retained completion-confirmed phase shared by CompleteAsync and DisposeAsync. If submission disposal throws after native release, retries skip waiting on a disposed handle and finish remaining cleanup without losing prior completion proof.
- New test-only forwarding device injects a wait failure, sampler creation failure and disposal-after-effect failure around real Vulkan resources. Checks live texture views before confirmed cleanup, safe completion retry/ownership transfer, post-stop cleanup retry, repeated disposal and final texture rejection.
- Full Session925 passed0skip including36 Vulkan tests. This closes a recoverable cleanup failure path; no early release on failed waits, simulated completion, renderer resource-policy weakening or automatic real device-loss recovery claim. Reflection forwarding is test-only, not production/AOT dependency.

## Signed tracking and fixed-anchor automatic justification group

- Accepted bounded signed em tracking through metadata/import and existing native Parley preparation; all other numeric importer properties remain nonnegative by default. Native tracking applies before line wrapping with its unchanged pixel bound.
- Fixed-point text-justify:auto maps left/right anchor families to concrete prepared paragraph alignment, center/top/bottom to center. Metadata mismatch, variable-anchor and line-auto requests explicitly reject rather than shaping during Record.
- Session931 passed0skip including36 Vulkan tests; real Parley preparation4 passed0skip. Six CPU anchor/negative-spacing/mismatch cases and native real-font condensed-vs-normal advance assertions plus auto-import integration added. Negative tracking has no separate GPU golden or comprehensive RTL/variable-auto parity claim.

## Rounded polygon 2D foundation group

- Added own PathBuilder2D.AddRoundedPolygon with quadratic corner joins, half-adjacent-edge trim clamping, winding preservation, duplicate/closing-vertex normalization, bounded input and failure/cancellation atomic append.
- Drawing2D521 passed0skip; MapsSession932 passed0skip including37 Vulkan tests. Four CPU cases cover zero/normal/oversized trim geometry, ownership and atomic failure. New native outer+opposite-winding hole fixture checks rounded corner exclusion, material/hole interiors, DPI1/1.5/2 and nonidentity immediate/retained buffer equality.
- fill-rounded-corner-distance remains UNSUPPORTED at style level: pinned spec uses meters, while this primitive uses explicit logical distance. Meter conversion, importer/API integration and generated-geometry recording reservations must be implemented and verified before changing that property's coverage. Quadratic rounding is not an exact circular fillet or official golden parity claim.

## Local ground-meter rounded fill integration group

- Added immutable literal/camera-only `WithFillRoundedCornerDistance` and strict numeric resolution before canvas writes, including absent layers. Feature-dependent policies, coercions and out-of-range values reject explicitly. Camera expressions and literal values propagate through dynamic color/opacity resolution.
- Ground meters convert with `worldPixels * cosh(pi*(1-2*mercatorY)) / 40075016.68557849` per source vertex, not camera latitude or ownership tile. Source tile identity makes fallback/child coordinates consistent; buffered Y clamps to [0,1] (Web Mercator supported latitude). DPI is handled only by the backend.
- Rounded contours normalize adjacent/closing duplicates, preserve winding, clamp edge trims to half the shorter neighbor, and use a quadratic through each original corner. Zero uses the exact prior straight path. Solid/image/outline passes share the result. Each rounded contour caps input at65536 vertices; additional conservative4096 bytes per input vertex plus existing path/outline costs are reserved before any Record writes.
- Ten added CPU cases cover meter scale at equator/60deg, zoom, buffered latitude, parent/child equivalence, duplicate contours, huge edge-clamped trim, dynamic paint propagation, strict camera result failures even without geometry, API immutability and atomic budget rejection.
- Full official Fallout Session943 passed0skip, including38 software-Vulkan tests; new style-to-native outer/hole fixture checks three DPI scales and immediate/retained whole-buffer equality. Initial native assertion found transparent fixture background exposing the deliberate magenta clear, fixed by declaring black background rather than relaxing pixel assertions. Initial build analyzer/test-private-access failures were corrected without disabling checks or exposing production internals.
- This remains LIMITED: local Mercator differential scale, not geodesic polygon surgery; quadratic rounding is not an exact circular fillet. Original corners are not reconstructed from tile-cut contours, so cross-tile topological/official render parity is unverified. Upstream pinned spec lists experimental issue links, not a usable golden fixture. Pattern-specific rounded pixel comparisons, legacy functions and comprehensive official/Browser coverage remain unfinished. All changes stay LOCAL, no publication.
- Additional full official Maps metadata/tile/HTTP regression285 passed0skip; logs: /tmp/lumyte-rounded-fill-group-verified.log and /tmp/lumyte-rounded-fill-fetch-regression.log.

## Local native soft-stroke and line-blur group

- Added native immutable StrokeStyle2D.EdgeSoftness (logical ramp half-width, finite[0,65536], finite expanded width); default0 preserves single-mask lowering. Positive softness uses16 smoothstep-weighted whole-stroke union masks, then applies paint exactly once. Internal triangles/self-crossings do not repeatedly composite paint alpha; this is a stepped width approximation, not Gaussian image convolution.
- Native instruction shape18 and compact fixed-record shape10 carry16 numeric offset/count/weight headers, with unchanged96-byte draw ABI. Both shader paths support weighted mesh coverage. Compact lowering remaps every source triangle range and includes headers+copied triangle cells in stream admission. Existing256-instruction/262144-cell/per-contour caps retained; added incremental numerical-payload check before appending each generated mesh so sixteen oversized meshes cannot accumulate before rejection.
- Expanded DrawLine and StrokePath scissors account for softness with square cap/miter/round-limit envelopes. Caller transforms and DPI scale logical softness. No new textures, asynchronous work, ownership transfer or submission lifetime path.
- MapLibre line-blur literal/feature/camera/supported legacy functions feed the same stroke model, bounded[0,64] logical pixels. Dynamic paint/width remain independent. Explicit null/string/boolean are not numeric values. Generated line charges multiply existing path/dash estimate by16 plus descriptor overhead before canvas mutation; gap envelope includes expanded width. Gapped sides/dash fragments remain separate paint operations with existing overlap semantics.
- Nine native CPU cases cover single-mask zero, bounded descriptors for narrow/wide softness, one premultiplied paint leaf, malformed/range admission, compact remapping for successive shapes, exact budget rejection and3000-segment incremental-cap stress. Eleven Map CPU cases cover literal/camera/feature/legacy resolution, five invalid results and atomic reservation failure.
- Full official Fallout Drawing2D530 passed0skip (/tmp/lumyte-soft-stroke-native-cpu-verified.log); Session955 passed0skip including39 software-Vulkan tests (/tmp/lumyte-soft-stroke-maps-verified.log); Maps metadata/tile/HTTP285 passed0skip (/tmp/lumyte-soft-stroke-fetch-regression.log). Native fixture checks alpha0.5 center, finite-support exterior, soft edge, solid/dash gaps, DPI1/1.5/2, nonidentity immediate/retained full-buffer equality and self-crossing round-cap/round-join single-alpha behavior.
- Initial GPU run exposed unsupported graph-shaped mask in compact record lowering. Replaced it with a bounded first-class weighted mesh descriptor in both backends and added CPU remapping/admission regression; did not bypass fixed records or weaken pixel assertions. Corrected one test formatting analyzer finding before successful complete suites.
- Remaining limits: sixteen-level approximation, no exact MapLibre gamma/filter or Gaussian parity, butt caps retain tangential cutoff, overlapping separate dash/gap operations may differ, gap-specific blur pixels/legacy-renderer readback not separately verified, transitions/global-state/feature-state and comprehensive official/Browser parity remain unfinished. Line pattern/gradient and other ledger limitations still outstanding. LOCAL only; no publication.

## Local native polyline-arclength gradient foundation

- Added PaintGraph2D.PolylineGradient and immutable PolylinePaintNode2D. Factory snapshots2..1025 input vertices and2..256 normalized ordered color stops, normalizes adjacent duplicates, bounds coordinate magnitude and edge/total length to1e12, rejects nonzero edges shorter than0.0001 and entirely degenerate lines. No borrowed mutable input/native resource ownership.
- Each logical sample projects onto the nearest centerline segment and uses cumulative arclength / total length; equal-distance ties select the earliest segment. Endpoint colors pad; existing premultiplied linear-light or optional straight-alpha sRGB interpolation applies. Nearest-centerline joins/crossings are not stroke-mesh interpolation, geodesic metrics or upstream golden parity.
- Native instruction paint19 and compact-directory leaf10 lower two-vector edge/metric ranges plus stop ranges. Compact stream admission charges both copied ranges and four descriptor vectors, remaps offsets, retains shared paint identities and unchanged96-byte draw ABI. Direct leaf and nested-opacity graph shader paths decode the new descriptor. Existing geometry/payload/instruction limits remain; no new asynchronous/resource lifetime mechanism.
- Four CPU cases verify copied ownership, duplicate normalization, finite/range/size admission, metric accumulation, captured transforms, direct/opacity compact remapping and fixed-stream budget rejection. Full official Fallout Drawing2D534 passed0skip (/tmp/lumyte-polyline-gradient-cpu-verified.log). Initial build found only local test var-style analyzer errors; corrected before passing full suite.
- Full Session956 passed0skip including40 software-Vulkan tests (/tmp/lumyte-polyline-gradient-native.log). New actual native arclength fixture checks red/blue color positions across a90deg bend, opacity graph nesting, soft round stroke coverage, DPI1/1.5/2 and nonidentity immediate/retained whole-buffer equality (12 readbacks). Legacy fallback shader compiles but is not separately readback-tested here.
- IMPORTANT: paint.line-gradient remains UNSUPPORTED. Pinned spec explicitly requires GeoJSON source with lineMetrics:true. This native foundation does not supply required source-wide metrics, GeoJSON preparation, line-progress expression/import orchestration or tile-cut progress continuity. Do not substitute each arbitrary decoded MVT path's0..1 progress and call it comprehensive support. Other ledger limitations/official/Browser work remain. LOCAL only; no publication.

## Local bounded GeoJSON line-source metric preparation

- Added explicit CPU-only GeoJsonLinePreparation.Parse to prepare implicit-WGS84 FeatureCollection LineString/MultiLineString as one application-named world tile, extent2^30. Geometry projection and per-component cumulative source distance precede quantization; adjacent identical projected positions normalize, each complete component retains0..1 fractions and normalized-Mercator total length (not ground meters).
- Added immutable MapLineMetrics snapshots for strictly increasing source fractions and total source-component length, bounded2..1025 vertices; narrower future clipped ranges remain source-relative rather than being renormalized. CoversCompleteComponent distinguishes full0..1 range. Optional MapTilePath.LineMetrics remains null for ordinary MVT; no implicit tile-local progress tagging.
- Profile enforces input/DOM/decoded/reservation/attribute/feature/vertex capacities. Conservative16x-input transient DOM reservation occurs before parse; cancellable pre/post bounded DOM parse and feature/path/vertex/property loops. Output owns private immutable arrays and detached scalar strings/boxes, no caller buffer/native ownership. Failure returns no partial content; no I/O/background work.
- Strict limited schema rejects explicit CRS at collection/feature/geometry levels, unsupported geometries, null/nested properties, non-uint64 IDs, duplicate keys, out-of-domain2D positions, antimeridian-crossing edges, degenerate/sub-quantization components and1026+ component vertices. Supports typed long/ulong/double/bool/string properties; MultiLineString components retain independent complete metrics. Foreign members otherwise retain standard nonrendered semantics.
- Eleven CPU source cases cover projected source distance, mutation independence, typed scalars, complete/clipped fraction ranges, multiple components, malformed coordinates/schema, collection/input/DOM/vertex/attribute/combined peak capacity, exact1025/1026 vertex boundary and cancellation. Source registration/tiling are not implied.
- Full official Fallout Maps296 passed0skip (/tmp/lumyte-geojson-metrics-regression-verified.log). Added actual ResourceManager/Session adoption-to-path-recording fixture: prepared and detached world geometry reaches expected logical positions, source metrics remain unchanged; full Session957 passed0skip including existing40 software-Vulkan tests (/tmp/lumyte-geojson-metrics-session-regression.log). No new GeoJSON-specific native readback or gradient style import claim.
- Initial build findings were constructor summary, multi-statement layout and expression-body analyzers; fixed before full passing suites without suppression. README updated with world-tile high-zoom quantization limitation, unsupported source types/schema, logical allocation accounting and bounded parse stop granularity.
- paint.line-gradient remains UNSUPPORTED: lineMetrics:true source orchestration/registration, tiling/clipping that preserves fractions, line-progress expression/import/paint connection and official parity are still unfinished. This is finite world-source preparation, not complete GeoJSON support. All LOCAL; no publication.

## Local explicit registered GeoJSON source orchestration

- Added GeoJsonLineRegistration, GeoJsonLineSource, GeoJsonLineResourceStage and GeoJsonLineTileSet. Constructor requires explicit lineMetrics:true, bounds metadata and preflights input+DOM capacity before reading/copying caller payload. Registration owns a single immutable private UTF8 copy; no worker/network/source refresh is created.
- Exact raw SHA256, dataset/content version, profile fingerprint, layer hash and decoder/schema/lineMetrics policy partition keys. World-only tile set requires explicit bounded attribution and supplies the expected source SHA256 through existing Session manifest revision checks. Wrapped world X normalizes; nonworld zooms reject.
- Full-read-only snapshots reject range reads and new reads after disposal; already admitted streams may finish over immutable private bytes. Stage validates exact resource address policy before source access, then accepts only snapshots of its exact registration object. JSON/capacity/type validation occurs in the bounded preparation stage; malformed data never becomes adopted content.
- Explicit host-owned registration input survives snapshots; RetainedInputBytes accounts only its conservative input-array charge. This is not decoded Session tile storage, aggregate registration admission, runtime metadata or process RSS accounting. Borrowed manager outlives Session; existing core build cancellation, retirement and disposal completion are preserved, with no custom bypass/new background path.
- Five CPU resource cases cover caller mutation/private stream access/revision and real manager decoding, exact stage mismatch and variant rejection, key partition by bytes/profile/layer/data/version, world coverage/attribution, pre-copy rejection with unreadable memory, missing/range/cancel/disposed observations and malformed pipeline rejection.
- Full official Fallout Maps301 passed0skip (/tmp/lumyte-geojson-source-resources-verified.log). Full Session958 passed0skip including41 software-Vulkan tests (/tmp/lumyte-geojson-source-session.log). New actual private registration→source→stage→tile set→Session→native fixture verifies line/exterior pixels at DPI1/1.5/2, nonidentity direct/retained whole-buffer equality (six readbacks), manifest revision acceptance after caller buffer wipe and completed Session disposal with zero published tiles.
- Initial build primary-constructor and test string.Empty analyzer findings corrected before complete passing suites without suppression. All LOCAL; no publication.
- Still limited to explicit world-line sources/manual schema-bound MapStyle passes. Automatic GeoJSON style sources, HTTP/general geometries, tiling/clipping/source-progress paint integration and paint.line-gradient remain unfinished. World-tile high-zoom precision restriction and other ledger limitations persist.

## Local atomic inline GeoJSON style/source binding

- Added GeoJsonLineStylePreparation.Create: exactly one selected inline type:geojson,lineMetrics:true source is fully validated before returning a coherent immutable registration/world TileSet/imported style. Original GeoJSON layers omit source-layer; a private canonical layer binding reuses the strict existing native importer, with no fake vector document exposed for export.
- Explicit source options restricted to type/data/lineMetrics/attribution. URLs are never fetched; missing/false lineMetrics, vector/foreign/multiple sources, duplicate JSON members, GeoJSON source-layer, unsupported source settings/visible paint and invalid line data reject without returning a partial bundle. Root/layer importer feature limitations remain explicit.
- Source keys/revisions depend on exact inline data and policy, independent of paint-only changes; style version adds exact original document SHA256 to host content version. Source attribution or guarded explicit fallback populate TileSet metadata.
- Conservative style DOM/normalization/model/source-serialization/metadata charge preflighted against shared profile, then source parser receives remaining decoded and combined reservation capacity before its allocations. PeakPreparationBytes reports logical cumulative preparation charge, not RSS or future Session residency. Bounded parses check cancellation before/after and object/layer/data loops check throughout. No manager/worker/native upload/I/O/cache starts in this helper.
- Ten new CPU style/source cases verify atomic actual manager decode/binding, independent source/style revision identities, fallback attribution, seven unsupported source contracts, malformed/duplicate input, unsupported visible line-gradient, decoded/combined peak capacities and cancellation.
- Full official Fallout Maps311 passed0skip (/tmp/lumyte-geojson-style-source.log); Session959 passed0skip including42 software-Vulkan tests (/tmp/lumyte-geojson-style-native.log). New original inline style→source→stage→Session→native fixture has no caller source-layer, uses legacy attribute filter and feature-driven width/color plus opacity/blur, validates line/exterior pixels and .25logical immediate/retained full-buffer equality at DPI1/1.5/2 (six readbacks), then completed Session stop with zero published tiles.
- All first full suites passed without build/test failures or analyzer suppression. All LOCAL; no publication.
- paint.line-gradient remains UNSUPPORTED. Still needed: line-progress evaluation/import/paint connection, source-fraction-aware gradient metric transfer, tiling/clipping that preserves fractions, broader sources/URL/resources/official parity. Existing unsupported-gradient CPU assertion is intentionally a current-boundary guard and must be updated when that feature is implemented, not used to retain obsolete rejection.

## Local explicit line-progress and original-source gradient preparation

- Native PolylineGradient overload snapshots explicit fractions aligned to each geometry vertex. Counts, adjacent geometric duplicates, nonfinite/out-of-range/nonincreasing fractions and float-conversion collapse reject. Nonuniform edge progress and clipped subranges are not renormalized to geometric/local0..1.
- Existing edge metric spare channels carry source start/delta, with descriptor.W selecting source interpolation in both shader backends. Compact remapping preserves the flag; no draw ABI, payload count or resource lifetime expansion. Nearest-centerline projection/crossing tie policy and old geometric mode remain unchanged.
- Added MapStyleExpression.ParseLineGradient and EvaluateLineProgress with finite[0,1] explicit source context. Ordinary Parse rejects active progress syntax, and ordinary Evaluate of an explicitly compiled progress expression throws rather than inventing camera/tile progress. Literal arrays and match labels remain literal. Conservative purity rejects camera/feature getters/IDs; pinned gradient parameter scope remains line-progress only.
- MapLineGradient prepares65 fixed color samples outside Record. Batch shares65536 total execution units including existing array-scan work, retains8192 per-sample cap and limits cumulative string-result characters to262144. Cancellation checks around each bounded sample and before snapshot publication. Existing ordinary feature-expression budgets unchanged. CreatePaint transfers original MapLineMetrics fractions and applies independent finite opacity; future caller must charge/preflight copies before frame writes.
- Two native CPU cases verify snapshot ownership, source metric flag/start/delta and compact relocation/admission, invalid/count/duplicate/float-collapse rejection. Four new Session CPU cases verify dedicated/ordinary scope, purity/literal/match labels, sampled colors/opacity/metric alignment and cumulative work/string/cancel rejection despite each individual evaluation succeeding.
- Full official Fallout Drawing2D536 passed0skip (/tmp/lumyte-source-progress-cpu-verified.log); Session964 passed0skip including43 software-Vulkan tests (/tmp/lumyte-source-progress-native-verified.log); source/style/HTTP311 passed0skip (/tmp/lumyte-source-progress-source-regression.log). New native nonuniform clipped range[0.2,0.7,0.8] over unequal geometric edges checks colors that differ from both local arclength and naive range rescaling, direct/opacity graphs, DPI1/1.5/2, nonidentity immediate/retained buffer equality (12 readbacks). Legacy shader compiles but is not separately readback-tested.
- Initial test type-style and batch-array explicit-type analyzer findings corrected before final full passing suites without suppression. Sampling hardened before marking group verified; no frame-time sample loop introduced.
- paint.line-gradient remains UNSUPPORTED: explicit prepared-source importer capability, MapStyleLayer/Record integration, pre-canvas geometry/metric/opacity reservation validation, tiling/clipping and official parity still required.65 samples approximate nonlinear/discontinuous color expressions; no exact step/gamma/mesh-joint parity claim. All LOCAL; no publication.

## Local prepared-source line-gradient importer/Record connector

- Added explicit ParsePreparedGeoJsonLineMetrics schema-bound entry and prepared inline source opt-in. Generic MVT Parse rejects line-gradient before attempting ordinary expression compilation; no tile-local progress inference. GeoJSON source preparation still validates original type/lineMetrics/inline data before private normalized layer import.
- MapStyleLayer.WithLineGradient caches immutable MapLineGradient (65 samples prepared once), propagates it through dynamic Resolve and preserves independent original literal/feature/camera opacity. Gradient does not multiply ordinary line-color alpha. Opacity is taken from original JSON, not the sanitized dynamic-paint numeric placeholder.
- RecordGradient uses actual source metrics, never reconstructed local fractions. Support includes translated/blurred solid lines, gap/offset geometry and shared legacy opacity functions; dash combinations still reject explicitly. Expert import bounds gradient passes to16; inline source preparation charges4MiB cumulative sampler capacity per declared gradient before native style construction under existing profile limits.
- Whole-record preflight adds16KiB per path plus256bytes/vertex, existing path/copy/softness costs, then validates every source entry/copy using the exact same source position and preparation as Record. Line geometry/2..1025 vertices/matching metrics/finite float-distinct fractions/native positions/opacity failures occur before ANY background, clip or draw write. Cached color expressions are not evaluated per feature/frame; no loading/upload added.
- Seven new Session CPU cases cover generic versus prepared import, unsupported combinations, dynamic width/opacity/source fractions through recording, missing/count/float-collapse/invalid-opacity atomic failures after earlier valid features, and tight-capacity rejection. Positive inline source gradient+sampler-capacity case added; old unsupported-gradient assertion changed to unsupported gradient+dash rather than retaining obsolete feature rejection.
- Full official Fallout Session972 passed0skip including44 software-Vulkan tests (/tmp/lumyte-gradient-connector-native-verified.log); source/style/HTTP312 passed0skip (/tmp/lumyte-gradient-connector-sources.log). New inline original GeoJSON line-gradient→real registered source→Session→native fixture checks dynamic opacity0.5 despite transparent ordinary line-color, width/blur/translation, DPI1/1.5/2, .25logical direct/retained whole-buffer equality (six readbacks) and completed Session stop.
- Initial blank-line/type analyzer findings corrected without suppression. Review identified sanitized opacity would lose the expression; fixed by retaining original opacity before successful full suites, not by weakening pixel/atomic assertions. All LOCAL; no publication.
- Coverage is LIMITED, not comprehensive:65 uniform samples approximate nonlinear/step functions, nearest-segment join/crossing colors are not official mesh interpolation, world-source quantization/tiling/data clipping, broader source/resource combinations and official/Browser parity remain unfinished. Data-supplied narrower original fractions preserve their range; dataset clipping generation itself is not implemented.

## Local gradient displacement, center-gap and legacy-opacity combination group

- Prepared-source gradients now share ordinary line-offset/line-gap-width lateral geometry, including literal/feature/camera resolution and the existing bounded displaced-stroke envelope. Both side strokes retain original source fractions rather than normalizing their displaced lengths. Whole-record dry preparation validates every side/copy before writes; existing gap doubling, gradient-vertex, world-copy and softness reservations remain in force. No per-frame color sampling, I/O or native lifetime changes.
- Independent gradient line-opacity uses the same typed legacy identity/stops converter as ordinary numeric paint, preserving original JSON rather than sanitized placeholders. Missing/wrong-type identity defaults and categorical/zoom stops are covered; dash combinations still reject explicitly.
- Ten new CPU theory cases check source fractions/opacity on all wrapped copies, central side geometry, literal/feature/camera policies, legacy defaults/stops and invalid offset/envelope/opacity zero-write failures. New real inline GeoJSON→manager→Session→Vulkan fixture checks signed offset, center gaps, identity opacity, blur and translation at DPI1/1.5/2, nonidentity direct/retained full-buffer equality (18 readbacks), black gap/exterior and completed stop.
- Full official Fallout Session983 passed0skip including45 software-Vulkan tests (/tmp/lumyte-gradient-combinations-verified.log); source/style/HTTP312 passed0skip (/tmp/lumyte-gradient-combinations-sources.log). Initial test assumptions about conservative wrapped-copy counts and an envelope still within the valid limit were corrected to inspect all copies and genuinely exceed the bound; a blank-line analyzer finding was corrected without suppression before passing suites.
- LOCAL/unpushed. LIMITED support remains: dash/pattern combinations, data clipping/tiling, exact discontinuous/nonlinear curves, nearest-segment joint/crossing behavior and official/Browser parity unfinished. No comprehensive completion claim.

## Local original-fraction XYZ tile clipping and buffered seams

- Added GeoJsonLineTilePreparation.Parse for explicit host-driven preparation of one zoom0..16 XYZ tile from the existing strict line-only inline GeoJSON input. Normalize X and validate Y/zoom/buffer before input parsing. Report extent WorldExtent>>zoom, preserving quantization scale rather than pretending fixed MVT extent. This does not yet supply tiled registration/ResourceStage/TileSet or automatic style-source orchestration.
- Liang-Barsky cuts interpolate original source fractions at new endpoints, retain original total component lengths/IDs/immutable attributes/revision, split exit/reentry, omit tangent-only contacts and reject positive-length quantization collapse. Source staging plus clip lists/output snapshots share one cumulative profile allocation reservation; conservative original retained charge covers shared attributes/metadata. Cancellation throughout bounded feature/path/segment preparation; no I/O/native tasks/partial published result.
- Optional tile-coordinate buffer preserves source-relative ranges outside the owner tile while reporting unbuffered extent. Buffer is explicitly admitted before parsing, at most one extent and within signed coordinate capacity. Host must choose adequate stroke envelope and use exact owner clips/order; zero-buffer caps are not seam-free. World quantization/interpolating on quantized segments, cap/join recovery for complex geometry and arbitrary official parity remain limits.
- Ten new CPU cases check nonuniform source fraction continuity across adjacent tiles, both clipped endpoints/internal vertices, reentry, tangent/empty paths, world identity/wrapped X, immutable input ownership, exact shared capacities/one-byte rejection, stop, tile and buffer admission. New real native fixture compares full-source versus adjacent buffered clipped pieces, full output tolerance1/channel including seam colors, DPI1/1.5/2 and .25logical direct/retained equality (nine readbacks). Initial unbuffered split exposed a real AA seam; explicit buffered preparation plus exact owner clips fixed it without widening pixel tolerance.
- Full official Fallout source/style/HTTP322 passed0skip (/tmp/lumyte-source-tile-clipping-cpu-verified.log); Session984 passed0skip including46 software-Vulkan tests (/tmp/lumyte-source-tile-clipping-native-verified.log). All LOCAL/unpushed; no comprehensive coverage claim.
- Reference correction: installed pinned style-spec dist/latest.json line-gradient.requires explicitly forbids line-dasharray and line-pattern. Their rejection is intended specification scope, NOT a missing combination to enable. Earlier checkpoint wording suggesting gradient+dash as next work is superseded.

## Local finite tiled GeoJSON resource adoption and style binding

- Added immutable GeoJsonLineTilePolicy for1..256 unique normalized tiles at one zoom0..16 and explicit clip buffer. Canonical coverage/zoom/buffer/clip-version fingerprint partitions finite keys; addresses also contain exact source SHA, layer/profile, dataset/content and XYZ. Null policy preserves original world-only key/decoder identity; finite membership never falls back to a world tile.
- Existing registration/source/stage/tile-set now accept finite policy. One private source input serves all addresses; stage resolves exact address to tile and checks exact snapshot registration before bounded clipping. Manifest supplies exact coverage/fixed source zoom and original revision. Existing ResourceManager/Session ownership, buffering, owner clips, stop and retirement machinery remains unchanged; no new workers/native owners.
- Conservative finite address/dictionary metadata admission precedes input copy and is reported separately as RetainedAddressBytes, not misrepresented as input-array bytes or automatically shared tile residency. Atomic inline style binding reserves address metadata and cumulatively validates EVERY declared clipped tile under remaining shared preparation limits before exposing a coherent style/registration/TileSet bundle.
- Four new CPU groups cover canonical/private policy snapshot, dataset/coverage/buffer/tile key isolation, world compatibility, fixed coverage/revision, invalid/duplicate/mixed/over-capacity/stop admission, unreadable-input metadata preflight, real manager adoption of both source ranges, foreign exact-snapshot rejection and exact shared style capacity/one-byte failure.
- New actual style→finite source/stage→Session→Vulkan fixture compares tiled gradients against full-world source data at the SAME camera zoom, including feature filter/width/opacity, transparent ordinary color, blur, translation, owner seam, DPI1/1.5/2 and .25logical direct/retained equality (12 readbacks). Full-world reference uses a test manifest allowing coarse fixed world data at zoom1; default world TileSet remains zoom0-only. Initial fixture incorrectly compared different manifest-clamped camera zooms; corrected the reference manifest/camera rather than changing product camera bounds or widening pixel tolerance.
- Full official Fallout source/style/HTTP326 passed0skip (/tmp/lumyte-finite-geojson-source-cpu-verified.log); Session985 passed0skip including47 software-Vulkan tests (/tmp/lumyte-finite-geojson-source-native-verified.log). Strict blank-line/type-style diagnostics corrected before final passing suites; no suppressed/disabled checks.
- LOCAL/unpushed. Finite single-zoom universe requires explicit host selection, adequate buffer and Session admission limits; each tile reparses full source under normal per-tile/concurrency budgets. No shared decoded-world cache, URL/HTTP source build, mixed source zooms, general GeoJSON geometry, arbitrary cap/join or official/Browser parity claim.

## Local genuine whole-pass fill/line opacity groups

- Added pure-model IOpacityLayerCanvas2D capability; RenderGraphCanvas2D forwards it to existing genuine isolated offscreen layers. Pure Canvas2D still has no layer operations/RenderGraph dependency. Maps depends only on pure drawing and capability-checks the caller before writes; no new offscreen/native owner is created in Record.
- Immutable MapStyleLayer.WithLayerOpacity/ResolveLayerOpacity accept only feature-constant supported scalar expressions, finite [0,1], default1. Dynamic paint clones preserve policy independently. Import fill/line properties (including prepared fill-pattern branch); pinned27.1.0 declares these data-constant zoom/global-state properties, not per-feature alpha. Existing parser has no global-state support, so no claim for it.
- Record wraps the entire visible pass (all source items/copies/features) once, not every primitive/tile; parent viewport/group scopes restore via finally even with pass continues/failures. Ordinary feature opacity accumulates within the layer; group opacity then applies once. Non-unit opacity on plain canvas rejects atomically; exact unit result uses ordinary path.
- Whole-record preflight validates every policy and optional canvas capability before writes, reserves4KiB/group CPU commands and caps group count16 by default (maximum64) plus aggregate logical viewport pixels at16,777,216. Logical bounds are NOT a DPI-adjusted/native allocation claim; host layered pipeline still owns physical capacity/GPU lifetimes. No per-feature group multiplication shortcut.
- Eight CPU theory/fact cases check fill/line camera import, begin/end grouping, plain-canvas zero-write rejection, null/bool/range results, clone immutability/feature-dependency rejection, logical area/count limits. New real Vulkan public DrawingRenderer2D pipeline fixture checks opaque and translucent overlapping fill AND line features, group alpha0.5, independent green post-map overlay and exterior, DPI1/1.5/2 (12 readbacks). Expected overlap is0.5 for opaque features,0.375 for feature-alpha0.5, versus single-feature0.25; these distinguish genuine offscreen grouping from incorrect per-feature multiplication.
- Final official Fallout Session994 passed0skip including48 software-Vulkan tests (/tmp/lumyte-whole-layer-opacity-native-verified.log); Drawing2D536 passed0skip (/tmp/lumyte-whole-layer-opacity-drawing.log). Source/style/HTTP326 passed0skip (/tmp/lumyte-whole-layer-opacity-sources.log). Initial test harness used internal graph helpers; replaced with supported public layered pipeline/native target/readback rather than expanding friend access. Strict API ordering/type/test diagnostics corrected without suppression before verification.
- LIMITED: RenderGraph-capable recording required; plain/retained UI routing, global-state, transitions, blend modes and official/Browser parity remain unfinished. LOCAL/unpushed; not comprehensive completion.

## Local isolated whole-layer blend capability

- Added pure IBlendLayerCanvas2D, LayerOptions2D.BlendMode and immutable MapStyleLayer.WithLayerBlend. MapLibre fill/line fields use the17 exact pinned literal names; expressions/aliases reject. Dynamic paint resolution preserves independent blend policy without changing feature paints.
- Standard typed DrawingRenderer2D layer pipeline snapshots the full finite parent into a separate sampled image, then composites completed group content after effects/opacity against the stable snapshot. No active-target feedback sampling. Existing shared native COLRv1 premultiplied-linear composite algebra handles RGB/HSL/plus operations using new GraphMode values; DrawingArguments ABI and paint-stream payload layouts remain unchanged. Clip coverage preserves original backdrop outside the composite region.
- Nonnormal blend requires a Sampled parent target and IBlendLayerCanvas2D. Generic layer enums validate before recording. Legacy callback adapter deliberately rejects nonnormal blend before GPU preparation; did not leave a new unverified fallback path silently using source-over. Normal/default source-over retains previous paths.
- Map group scope covers all tiles/features once, applies feature opacity accumulation THEN group opacity THEN backdrop blend. Existing group count/logical-pixel limits cover blend groups and reserve20KiB CPU metadata per nonnormal group. Full parent snapshot may be larger than the Map viewport; physical/DPI allocation bounds and GPU retirement remain HOST pipeline contracts, not falsely reported as Map logical byte accounting.
- CPU tests cover literal mapping for both geometry types, strict policy/clone/default/invalid enum/expression admission, plain-canvas zero-write rejection, sampled-target positive/negative typed analysis and explicit legacy-adapter rejection before a mock device can allocate. Native Vulkan fixture independently checks all17 modes for overlapping translucent fills AND lines, group opacity0.5, single-member versus overlap alpha, unchanged transparent-source exterior and post-map green overlay at DPI1/1.5/2 (102 readbacks).
- Final supported native pipeline Session998 passed0skip including49 software-Vulkan tests (/tmp/lumyte-whole-layer-blend-native-verified.log). Drawing2D538 passed0skip (/tmp/lumyte-whole-layer-blend-drawing-verified.log); source/style/HTTP326 passed0skip (/tmp/lumyte-whole-layer-blend-sources.log). Initial blank-line/mock-device/capability fixture diagnostics fixed without suppression or pixel tolerance changes. No new legacy GPU blend branch remains unverified: unsupported adapter is explicitly guarded and CPU-tested.
- LIMITED linear-color behavior: primary-color oracles are not full official sRGB/gamma/HSL/transparent-backdrop/HDR golden parity. Default plain/retained UI routing, legacy blend support and Browser verification remain unfinished. All LOCAL/unpushed; no comprehensive coverage claim.

## Local bounded native path-image coordinates

- Added immutable PolylineImagePaintNode2D/PaintGraph2D.PolylineImagePattern. PatternToLocal maps source texels into (cumulative logical distance, signed lateral distance); nearest-edge ties choose earliest edge and longitudinal cap coordinate clamps. Input2..1025 vertices, duplicate normalization, finite coordinate/total-distance cap2^20, copied descriptors/points and existing image/source/transform admission. Image views remain borrowed, never adopted/disposed by paint.
- Native instruction20 and compact directory kind11 carry independent canvas inverse, image inverse, copied per-edge metrics and existing image descriptor references. Numeric/image budgeting includes all copied ranges and descriptor admission; image reuse accounting remains conservative. No GPU record struct/image descriptor ABI enlargement. Both evaluators compile the bounded nearest-line sampler; fixed stream performs atlas-safe existing manual nearest/linear taps and tiling after line-coordinate lookup.
- Legacy graph image/view discovery recognizes the new node; standard compiler already discovers borrowed views from native image requests. Native readbacks here exercise the default fixed-record direct/retained paths, not a separate custom legacy paint backend.
- Three CPU cases verify ownership snapshots, normalization/source/matrix/vertex/precision capacity rejection and native+compact matrix/metric/image remapping under direct and opacity graphs, including tight stream reservation failure. New actual Vulkan fixture uploads a2x2 color subregion surrounded by magenta in a4x4 atlas, tests shifted repeat phase, signed lateral rows and non-period-aligned turn length, both filters, opacity1/0.5 and DPI1/1.5/2. Independent16-tap CPU texture/transfer-function oracle checks eight interior probes and black exterior; .25logical transformed immediate/retained whole-buffer equality (24 readbacks).
- Full official Fallout Drawing2D541 passed0skip (/tmp/lumyte-polyline-image-cpu-verified.log); Session999 passed0skip including50 software-Vulkan tests (/tmp/lumyte-polyline-image-native-verified.log); source/style/HTTP326 passed0skip (/tmp/lumyte-polyline-image-source-regression.log). Strict type-style/multiple-statement fixture diagnostics corrected before final success, no disabled checks or widened oracle tolerance.
- `paint.line-pattern` remains UNSUPPORTED: native image coordinates are not importer/MapStyleLayer selection/preflight/resource/phase continuity. Nearest-line bends/crossings, extreme float phase, clipping/tiling continuity, pattern size/zoom policy, crossfade and official/Browser parity remain unfinished. LOCAL/unpushed; no comprehensive claim.

## Local prepared color line-pattern style/Record connector

- Added immutable WithLinePattern/HasLinePattern borrowed catalog and selector/opacity/integer-width policies. Dynamic Resolve clones share metadata; do not copy4096 entries per feature/frame. Import via existing prepared raster style/composite path, preserving raw opacity/width functions and ignoring ordinary line-color as specified. A feature/camera selector evaluates at floor zoom, numeric opacity at current zoom, pattern aspect uses floor-zoom width while geometry uses current width.
- Pinned resolvedImage spec permits feature/zoom selection and recommends power-of-two width; bounded selected-color subset enforces2..512 texel width, minimum logical texel scale1/512 and existing native2^20 coordinates/path length plus logical viewport bound. Missing names skip, bad result/SDF/non-power-of-two/precision/metric geometry fail explicitly. Dash/gradient incompatible; offset/gap are explicitly unsupported subset, not silent approximations.
- Native Record consumes LineString and closed polygon rings, existing translation/blur and ownership clips. Optional original-source metrics contribute initial distance, reduced modulo repeat period in double precision before float conversion; untagged MVT remains local phase0, not fabricated source-wide continuity. Follow-up distance uses prepared geometry; source quantization drift/complex joins remain limits.
- Reserves16KiB+256bytes/vertex per path plus old copies/softness charges, then exact dry source-placement preparation for every eligible item/copy before ANY canvas writes. Later invalid geometry/selector/metric/image cannot leave earlier commands. No Record acquisition/upload/image resampling/new owner; atlas consumers retain existing submission use contracts.
- Thirteen new CPU theory/fact cases cover immutable catalog, integer-only selection (threshold1.25 tested at zoom1.5), integer repeat width versus continuous stroke width, independent legacy opacity/ignored invalid color, nonzero original phase, missing names, incompatible settings, closure, later invalid geometry, nonstring/NPOT/tight recording/minimum-scale/mismatched-metric zero-write failure. New actual prepared source→four clipped registered tiles→Session→native fixture checks selected/missing borrowed translucent atlas, dynamic width/filter, independent opacity despite invalid ordinary color, translate/blur/ownership seam, completed stop and DPI1/1.5/2 immediate/retained equality (12 readbacks).
- Official Fallout Session1013 passed0skip including51 software-Vulkan tests (/tmp/lumyte-imported-line-pattern-native-verified.log); source/style/HTTP326 passed0skip (/tmp/lumyte-imported-line-pattern-sources.log). All strict member-order/documentation/type-style fixture findings corrected without suppression before success. GL JS main shader path404 retried successfully against v5.0.0 vertex/fragment sources for aspect/floorwidth context; this is source review, not a current golden comparison.
- paint.line-pattern is now LIMITED, not comprehensive. Automatic inline style bundle+catalog binding, general resource orchestration, crossfade/resolved-image fallback, offset/gap, arbitrary MVT seams/nearest-line bends/caps and official/Browser parity remain unfinished. All LOCAL/unpushed.

### Atomic prepared image / inline source binding

`GeoJsonLineStylePreparation.CreateWithRasterIcons` validates one inline
lineMetrics source, every finite tile and a bounded prepared borrowed catalog
before exposing the style/source/tile bundle. Separate pattern and gradient
passes share that schema. Catalog snapshot and per-pass dictionary capacity
are charged cumulatively; no native ownership transfer, fetching or upload.
Host `contentVersion` must include catalog revision; JSON SHA alone does not
identify textures. Font catalog orchestration, generic URL source construction
and automatic lifetime management remain outside this API.

Validation: official Fallout Session1019 passed0skip (51 software-Vulkan cases),
source/style/HTTP326 passed0skip. Six atomic bundle CPU cases and the original
inline-source bundle→four buffered tiles→native patterned line fixture verify
DPI1/1.5/2, image selection/missing names, opacity/translation and retained replay.
Logs: `/tmp/lumyte-geojson-pattern-bundle-session-verified.log`,
`/tmp/lumyte-geojson-pattern-bundle-sources.log`. Local/unpushed; no comprehensive
coverage or automatic font/image acquisition claim.

### Pattern offset / center-gap geometry verification

Pattern passes now accept existing literal/feature/camera offset/gap policies.
One bounded-miter offset centerline determines the image field, with its original
source start phase preserved. Both gap bands share the same image (vertical span
`gap + 2 * width`); their geometry masks its center. Per-band finite coordinate
checks and doubled existing CPU reservations run before canvas writes.
Session1025 passed0skip (52 software-Vulkan cases), source/style/HTTP326 passed0skip.
Seven new CPU cases include miter bends, phase, envelope/capacity rejection; the
new native two-row color oracle covers positive/negative offset, gap/no-gap,
legacy opacity, blur/translate and DPI1/1.5/2 with direct/retained buffer equality.
Logs: `/tmp/lumyte-pattern-gap-offset-session-verified.log`,
`/tmp/lumyte-pattern-gap-offset-sources.log`. Native factory/shaders unchanged.
Nearest-line mapping at bends/caps, quantized/offset arclength drift, MVT seams,
crossfade and official/Browser parity remain LIMITED. All local/unpushed.

### Unified discrete image-name policies

Background/fill/line patterns normalize supported legacy identity, categorical,
interval/default-exponential and composite image-name functions as discrete
string policies. All selectors evaluate at integer zoom; numeric opacity remains
continuous and fill/background now accept shared legacy numeric policies.
Wrong/missing identity/numeric attributes use typed declared string default or
empty name; background feature dependency rejects. Outputs/defaults<=513 chars,
property names<=1024, stops<=4096; composite lowering copies each local group,
not the entire original table for every group. Existing expression bounds apply.
Pinned fill-outline-color excludes fill-pattern, so that combination remains
explicitly rejected rather than counted as compatible missing functionality.

Official Fallout Session1049 passed0skip (53 software-Vulkan cases), source/style/
HTTP326 passed0skip. New23 CPU cases plus36 native readbacks cover fractional1.5
versus integer2 selectors, independent continuous alpha, cropped red/blue images,
DPI1/1.5/2, fill hole/line exterior, actual camera assertion and retained equality.
Logs: `/tmp/lumyte-pattern-policy-bounded-session-final.log`,
`/tmp/lumyte-pattern-policy-bounded-sources-final.log`. No native implementation
changes, no transition/crossfade/availability or official differential claim.
Local/unpushed; all borrowed owner/submission lifetime contracts unchanged.

### Prepared-pattern resolved-image availability

Explicit `ParseImageSelector` plus private copied `WithAvailableImages` context
supports typed image(Name,Available), lazy unavailable-image coalesce, empty
names, typeof and to-string. Background/fill/line factories bind their own
immutable prepared catalog membership outside Record. Ordinary expression and
pure-gradient compilers still reject image syntax; icon-image wiring is pending.
At most64 image operations/evaluation; additional8192 CPU bytes per enabled
feature-copy or9216 total/background are reserved before resolving. Plain string
selectors retain earlier reservations. No resource ownership, upload or fetch.

Session1066 passed0skip (54 software-Vulkan cases), source/style/HTTP326 passed0skip.
New16 CPU cases and36 native readbacks test fallback/primary selection at zoom1.5/2,
continuous alpha, clipped atlas/hole/exterior, DPI1/1.5/2 and retained equality.
Logs: `/tmp/lumyte-image-availability-session-complete.log`,
`/tmp/lumyte-image-availability-sources-complete.log`. Six valid image/coalesce/
typeof/to-string cases matched pinned style-spec27.1.0 outputs, recorded in
`/tmp/lumyte-image-availability-reference-final.ndjson`. Static mixed null/image
or numeric-image arguments remain a typecheck gap versus its compiler; runtime
bounds/prewrite failure are not claimed as full reference validation.
Transitions/crossfade, general icon-image availability and official/Browser parity
remain incomplete. All local/unpushed; borrowed resource/stop contracts unchanged.

### Prepared icon image availability integration

Vector/raster icon factories bind explicit image/coalesce selectors to their own
copied name context; mixed color/SDF and paired point/line optional members keep
their existing rendering/resource contracts. Supported legacy image-name
functions share bounded typed normalization. Symbol camera evaluation remains
current-zoom; official layout bucket/zoom matching is not newly claimed.
Recording reserves selector metadata before eligibility, including missing icons:
per enabled member/feature-copy16384+8192*(1+sum(path.Points.Length+1)), supplementing
existing placement/draw charges. Ordinary strings retain prior frame accounting.

Session1081 passed0skip (56 software-Vulkan tests), source/style/HTTP326 passed0skip.
New13 CPU cases and2 native fixtures verify fallback/missing selection, copied
catalogs, legacy names, camera threshold, optional members and atomic rejection;
72 native readbacks cover mixed two-owner point color/SDF and paired line
rotations/opacity/text/optional behavior, DPI1/1.5/2 and retained equality (including
an unchanged background crosscheck). Logs: `/tmp/lumyte-icon-availability-session.log`,
`/tmp/lumyte-icon-availability-sources.log`. Native code unchanged; no fetch/upload
inside Record or ownership transfer. Crossfade/transition/full static defaults
and official/Browser pixel/layout parity remain incomplete. Local/unpushed.

### Static image-selector typing and conditional availability coercion

Explicit image selectors reject known nonstring inputs, ordered incompatible
case/match/step/coalesce branches, nonboolean case conditions/nonnumeric step
inputs and image interpolation during preparation. Known let/var types propagate.
Image-first conditional outputs convert later strings/unknowns to image values,
so an absent conditional name can fall back through outer coalesce. Coalesce
itself preserves its pinned bare-string rule. Unknown feature values remain
runtime checked; this is not full property/operator type inference or defaults.
Original/normalized JSON64KiB, depth32 and1024-node traversal/compilation caps
remain; all conversion work occurs outside Record. Existing runtime image budgets
and immutable resource contexts apply to inserted image operations.

Session1105 passed0skip (57 software-Vulkan tests), source/style/HTTP326 passed0skip.
New23 CPU cases and36 all-pattern native readbacks cover preparation rejection,
conditional fallback, camera/alpha, DPI1/1.5/2 and retained equality. Pinned27.1.0
reference matches all21 one-argument fixture rows:5 valid results,16 rejected
known-type forms (/tmp/lumyte-image-types-reference.ndjson). Regression logs:
`/tmp/lumyte-image-type-session-verified.log`, `/tmp/lumyte-image-type-sources.log`.
Earlier static null/image and numeric-image counterexamples are now rejected;
other unknown/static/default, crossfade and full official/Browser gaps remain.
Local/unpushed; native code and resource ownership unchanged.

### Finite feature-to-text preparation demand

Shared CompileTextField token/transform semantics now feed both style import and
MapLibreTextDemand.Collect. Explicit host-selected features/finite zoom samples
produce sorted immutable unique text; sources/filters/refresh policy remain host
work. Preparation globally caps evaluations, executed nodes, intermediate/duplicate
string work and cumulative logical bytes, not merely per-evaluation cost.
PrepareCatalog shares retained demand with existing backend snapshot reservation;
no shaping/IO/upload or new resource ownership in Record.

Source/style/HTTP335 passed0skip, Session1106 passed0skip (58 software-Vulkan
cases), native registered-font Parley5 passed0skip. New9 CPU cases, real Latin/
Japanese demand→shaping→engine disposal→distance-generation case and24 native
point/line/scale/rotation/halo/blur/DPI readbacks verify the handoff and exact
retained replay; callback count stays1 during recording. Logs:
`/tmp/lumyte-text-demand-sources-final.log`, `/tmp/lumyte-text-demand-session.log`,
`/tmp/lumyte-text-demand-parley.log`. Native graphics unchanged. Live/unseen text,
font/source discovery, automatic resource refresh and official/Browser typography
parity remain incomplete. Local/unpushed.

### Affine device-center ownership foundation (verified locally)

Drawing2D preserves hard pixel ownership under parent rotation/shear, including
Replay and retained scene placement. Existing axis-aligned/reflected fast path
is unchanged. Shared transformed endpoints and canonically oriented FMA edges
provide deterministic complementary center ties; each affine owner admits all
16 AA samples or none. Ordinary outer AA masks still intersect independently.
Owner unions remain unsupported; singular transforms remain empty. Four owner
edges count toward existing65536 aggregate edges; existing4096 captured elements,
1048576 mask pixels,268435456 conservative sample-edge work, clip cache and
vector payload limits remain enforced. No shader/GPU payload ABI changes.

Eight CPU cases cover rotation/shear/reflection at DPI1/1.5/2 with fractional
origin, exact shared-center tie, independent inverse membership, ordinary AA
intersection and oversized-mask rejection. Native Session fixture uploads a
translucent fitted nine-patch and checks rotation/shear at three DPI values,
independent interior alpha oracle and exact immediate/retained equality
(12 readbacks). Submission-specific borrowed leases and completed stop remain.
Official Fallout Drawing2D549, Session1107 (including59 software-Vulkan fixtures)
and source/style/HTTP335 passed, zero skips/failures. Logs:
/tmp/lumyte-affine-ownership-drawing-verified.log,
/tmp/lumyte-affine-ownership-session-complete.log,
/tmp/lumyte-affine-ownership-sources-complete.log.
Intrinsic rotated stretch fitting and line fitting remain explicitly unsupported;
this foundation does not implement camera bearing, automatic resources,
whole-layer retained routing or comprehensive official/Browser parity.
Local only; no push/publication.

### Intrinsic rotated stretch fitting (verified locally)

Point fitted stretch sprites now accept literal/feature/camera icon-rotate,
independently of text rotation/paint translation. Fitting and proportional
multi-stretch/content dimensions remain in the unrotated frame. All slices
capture the SAME rotation frame for both ownership and source sampling, then
compose with any parent Replay/retained transform. Collision/viewport bounds
use all four rotated ownership corners (allocation-free), not the unrotated
rectangle or each full stretched source. Per-glyph/patch conservative recording
metadata reserves32 additional bytes for the frame. Existing1024 patches per
candidate, frame/recording admission, native clip limits and submission lifetime
contracts remain; no new IO, shaping, upload, resource owner or shader ABI.

Six CPU cases check signed literal/feature rotations, content/multiple stretch
regions, unrotated local scales/shared clip frame; four more check horizontal
and vertical collision decisions swap correctly at90degrees. Obsolete sliced
rotation import-rejection probes now assert successful import. New actual
uploaded translucent color fixture covers literal213, feature-37 and camera90,
content/multiple stretches, intrinsic offsets and independent icon/text paint
translation, parent shear, DPI1/1.5/2, inverse-frame interior alpha oracle and
exact immediate/retained equality (36 readbacks). Existing actual explicit-SDF
fit fixture additionally checks90degree rotation, tint/opacity/content/border
pixels at three DPIs (12 additional readbacks). No tolerance widening.
Official Fallout Session1118 passed0skip including60 software-Vulkan fixtures
(/tmp/lumyte-rotated-fitting-session-final.log); source/style/HTTP335 passed0skip
(/tmp/lumyte-rotated-fitting-sources-verified.log). Drawing2D unchanged since
prior549 verification, not rerun/claimed fresh. Local only, no publication.
Line fitting, icon halo fitting, full official fit/layout/pixel comparisons,
whole-layer retained UI routing, automatic resource orchestration and Browser
coverage remain incomplete; this does not establish comprehensive coverage.

### String-array text expression integration (verified locally)

Added ordinal split/join with pinned empty-field/non-overlapping delimiter rules.
Empty delimiter splits UTF-16 units, preserving surrogate pairs as separate units
and lone surrogates; join requires string elements rather than implicit coercion.
Split output is immutable. Count<=4096, joined UTF16 length<=16384 are admitted
before allocation; element scans charge existing8192 execution work. Each
Evaluate shares262144 conservative text-array scratch bytes (split64+32*n+2*chars,
join64+2*output). Whole-demand preparation additionally charges copied split
characters and pre-admits joined output against cumulative string work. Existing
recording/resource/stop limits are unchanged; not full CLR/GPU/frame accounting.
Image-specific known typing treats split as array and join as string; full
ordinary static inference/default fallback remains unfinished.

Twenty-nine expression cases exercise empty/multiple/Unicode delimiters, UTF16
roundtrip, immutable outputs, exact type/arity errors, lazy branches,4096 element
and16384 output boundaries, cumulative scratch/work and image fallback typing.
Two Session cases confirm invalid later feature selectors fail before ANY writes.
New actual text-demand→owned outlines→distance atlas→upload→Session→Vulkan fixture
uses split/join to produce ABtail from source AB, prepares once and verifies
point/line size/rotation/tint/opacity/halo/blur and exact immediate/retained output
at three DPIs (24 readbacks). Borrowed submission leases unchanged.
Pinned style-spec27.1.0 comparison:16 valid results (including UTF16 and real text
field) and8 dynamic input/element errors match /tmp/lumyte-text-arrays-reference.ndjson.
These are scoped comparisons, not full static import/error/default parity.
Official Fallout Session1150 passed0skip including61 software-Vulkan fixtures
(/tmp/lumyte-text-arrays-session-verified.log); source/style/HTTP/demand336
passed0skip (/tmp/lumyte-text-arrays-sources.log). Drawing2D implementation
unchanged, prior549 not rerun/claimed fresh. No unverified code remains in this
supported group; all changes local/unpushed. Line fitting, advanced typography,
whole-layer retained UI routing, live bounded resources/cache/recovery, broader
expression/property typing/defaults and comprehensive official/Browser parity
remain unfinished.

### Bounded feature-object expression context (verified locally)

`properties` returns an evaluation-local immutable snapshot of scalar attributes,
shared by repeated properties calls within that evaluation only. Explicit get/has,
text fields and image selectors can consume it. Dependency analysis marks it
feature-dependent (also inside explicit object get/has); pure gradients reject it.
Known image typing recognizes object output rather than accepting image(objects).
Snapshots preserve null/string/bool/finite CLR numeric scalars; no implicit
feature metadata, mutable nested containers or native resource references.
Malformed duplicate-name host inputs retain existing first-occurrence semantics;
lookup is ordinal, reserved-looking names have no special prototype behavior.

All attributes validate BEFORE dictionary allocation: <=4096 enumerated entries,
name<=1024 and string<=16384 UTF16 units. Attribute scans charge8192 execution
work once; conservative256+48*count+2*(name/string chars) bytes share the existing
262144 collection scratch allowance with split/join. Fixed256 admission also
applies to EMPTY snapshots after earlier collection work. Text-demand preparation
charges all snapshot string/name characters cumulatively. Limits are logical
operator admission, not total frame/CLR/native allocation accounting. Nested
GeoJSON object/array properties and full generic static/default inference remain
outside this scalar profile.

Sixteen expression cases cover get/has/null/missing/reserved-looking names, immutable
snapshot isolation/CLR types, duplicate hosts,4096 boundary, cached repeated
access, oversized/foreign/nonfinite input, shared collection exhaustion including
empty-object fixed overhead, feature dependency and image typing. Two Session
cases verify invalid later property data produces zero writes. One demand case
checks key dedupe and cumulative work failures. New actual demand→owned outlines→
distance atlas→upload→Session→Vulkan fixture uses get(name,properties) in the SAME
preparation/rendering field, checks point/line camera size/rotation/paint/halo,
three DPIs and exact immediate/retained output (24 readbacks). Resource consuming
leases/stop machinery unchanged; no IO/upload/shaping added to Record.
Pinned style-spec27.1.0 comparison13 valid values/objects plus2 known-type/arity
rejections match /tmp/lumyte-feature-properties-reference.ndjson. Scoped scalar
comparison only; no full nested/property/error/default parity claim.

Official Fallout Session1169 passed0skip including62 software-Vulkan fixtures
(/tmp/lumyte-feature-properties-session-verified.log); source/style/HTTP/demand337
passed0skip (/tmp/lumyte-feature-properties-sources.log). Native Drawing2D remains
unchanged (prior549 not rerun/claimed fresh). Supported group has no unverified
code; local/unpushed. Line fitting, advanced typography, whole-layer retained UI,
automatic live resource orchestration, nested data, broad static/default inference
and comprehensive official/Browser comparisons remain incomplete.

### Deterministic decimal number-format integration (verified locally)

Added decimal number-format with compiled input/option expressions, explicit
locale profiles en/en-US, de/de-DE, fr/fr-FR and ja/ja-JP, deterministic en-US
fallback, grouping and min/max integer fraction digits0..20. Decimal rounding
uses finite double shortest invariant digits and bounded BigInteger scaling,
not binary fixed-format rounding; signed zero/scientific extremes are preserved.
Currency/unit, other locale/numbering profiles, noninteger option coercion and
complete Intl/CLDR/shortest-number parity remain explicitly unsupported.
Pinned27.1.0 falsy literal option omission (max-fraction-digits:0 defaults, whereas
literal-expression0 selects zero digits) is documented and tested, not silently
changed. Generic static/property fallback/error-stage compatibility remains partial.

Option-object values participate in feature/progress/image dependency traversal
and known image typing; options cannot hide forbidden dependencies. Each call
admits4096 conservative scratch bytes before formatting, max64 calls sharing the
existing262144 collection budget; locale length<=64 before normalization.
Finite text-demand collection now clamps per-evaluation collection scratch to
its already reserved65536 logical allowance; ordinary Evaluate can admit more.
No native owner/IO/upload/shaping added during Record; not total CLR/frame RSS.

Thirty expression cases cover locales, dynamic options, decimal ties/carry,
negative zero,1e308/subnormal input, option omission, strict profile/arity/type
errors, dependency/image scope and shared operation capacity. Two Session cases
check later invalid locale options cause zero writes; one demand case checks
camera/feature keys and preparation scratch refusal despite ordinary evaluation
success. New actual finite-demand→owned test outlines→distance atlas→upload→
Session→Vulkan fixture selects formatted AB12,345.5 identically during planning
and point/line rendering, verifies scale/rotation/paint/halo/blur and exact
immediate/retained buffers at three DPIs (24 readbacks), retaining submission leases.
Pinned style-spec27.1.0 comparison18 supported decimal results match
/tmp/lumyte-number-format-reference.ndjson (not unsupported-profile parity).
Official Fallout Session1202 passed0skip including63 software-Vulkan fixtures
(/tmp/lumyte-number-format-session-verified.log); source/style/HTTP/demand338
passed0skip (/tmp/lumyte-number-format-sources.log). Native Drawing2D unchanged,
prior549 not rerun/claimed fresh. Supported group fully verified locally, no push.
Line fitting, typography/resource orchestration, retained layer routing, broad
static/default inference and comprehensive official/Browser comparison remain.

### Extended decimal grouping/fraction profile (verified locally)

Added hi/hi-IN/en-IN3-then2 grouping, es/es-ES and it/it-IT grouping only from
five integer digits, pt/pt-BR three-digit grouping. Fraction options now accept
finite0..100 and floor fractional values per Intl; pinned literal-zero omission
remains unchanged. Existing max64 operation/shared collection/preparation/string
limits, immutable compilation and resource/stop contracts remain unchanged.
Seven new scalar examples, extended100-digit boundary and demand zoom selection
verify these profiles. Pinned8-case comparison matches
/tmp/lumyte-grouping-reference.ndjson; initial reference inspection corrected
Italian four-digit grouping rather than weakening the oracle. New actual finite
text-demand→distance atlas→Vulkan fixture uses Indian formatted text with
point/line scale/rotation/paint, three DPIs and exact immediate/retained equality
(24 readbacks). Official Fallout Session1210 passed0skip including64 software
Vulkan fixtures (/tmp/lumyte-grouping-session-final.log); source/style/HTTP/demand
339 passed0skip (/tmp/lumyte-grouping-sources.log). First cold runner exceeded
tool90s execution window; checked no test runner remained and reran successfully.
No unverified changes in supported group. Local/unpushed; currency/unit/other
locales, full Intl/CLDR/shortest-double parity, advanced typography/line fitting,
resource orchestration and comprehensive official/Browser comparisons remain.

### Explicit currency number-format integration (verified locally)

Currency option expressions support USD/EUR/GBP/JPY with case normalization,
locale-specific symbols/prefixes/suffixes and U+00A0 spacing in existing profiles.
Currency defaults2 fraction digits (JPY0), with min/max override/default coupling;
negative/negative-zero sign placement and pinned falsy-option omission retained.
Unsupported codes/units remain explicit errors. Option dependency traversal and
known image typing include currency. Same64-call/shared collection/preparation
bounds, immutable compilation and borrowed resource/stop contracts remain.
Forty pinned reference cases (nine locale/currency matrices plus four defaults/
overrides) match /tmp/lumyte-currency-reference.ndjson and C# regression fixtures;
four additional invalid-code/type cases verify strict profile errors. One demand
case checks camera USD/JPY exact keys. New actual finite-demand→owned test outlines→
distance atlas→upload→Session→Vulkan fixture prepares currency text once, verifies
point/line size/rotation/paint at three DPIs and exact immediate/retained equality
(24 readbacks). No IO/shaping/upload inside Record. Session1255 passed0skip,
including65 software-Vulkan fixtures (/tmp/lumyte-currency-session-final.log);
source/style/HTTP/demand340 passed0skip (/tmp/lumyte-currency-sources.log).
Initial file-end analyzer finding fixed without suppression. Drawing2D unchanged,
prior549 not rerun/claimed fresh. Supported group verified locally, unpushed.
Units/other currencies/locales, full Intl/CLDR/shortest-double parity, advanced
layout/line fitting, resource orchestration and official/Browser parity remain.

### Explicit short-unit number-format integration (verified locally)

Unit expressions support meter, kilometer, meter-per-second, kilometer-per-hour,
celsius and percent in the existing nine locale profiles. Immutable suffix tables
preserve exact spacing/Unicode symbols. Percent is a unit, not percent-style
multiplication; no measurement conversion occurs. Currency/unit are mutually
exclusive at compilation; identifiers are case-sensitive and <=32 characters.
Unsupported units reject. Same operation/shared scratch/preparation/AST/string,
resource ownership and stop contracts remain; no IO/shaping/upload in Record.
Pinned54-case locale/unit matrix matches /tmp/lumyte-unit-reference.ndjson and
C# fixtures;4 invalid identifier/type cases verify profile refusal. One demand
case checks camera unit selection; new actual finite-demand→owned test outlines→
distance atlas→upload→Session→Vulkan fixture prepares unit text once, exercises
point/line scale/rotation/paint/halo/blur at three DPIs with exact immediate/
retained output (24 readbacks), submission leases unchanged. Official Fallout
Session1314 passed0skip including66 software-Vulkan fixtures
(/tmp/lumyte-units-session-final.log), source/style/HTTP/demand341 passed0skip
(/tmp/lumyte-units-sources.log). Initial generated switch formatting fixed without
suppressions. Native Drawing2D unchanged, prior549 not rerun/claimed fresh.
Supported group verified locally/unpushed; other units/currencies/locales,
plural-sensitive long forms/full Intl/CLDR, advanced layout/line fitting,
resource orchestration and comprehensive official/Browser parity remain.

### Rounded duration-unit plural integration (verified locally)

Added day/hour/minute/second in the nine prepared locales. Short plural forms
use rounded visible numeric operands: en1 day vs1.0 days, it1 giorno vs1.0 giorni,
pt-BR0/1/1.5 dia vs2 dias; en-IN hr/min/sec pluralize unlike en-US abbreviations.
Signs use absolute operands; values rounded to1 select singular where visible
precision permits. Other short forms retain exact symbols/spacing. This is a
bounded duration rule set, not general CLDR plural/long-unit support. Same
operation/shared scratch/preparation/AST/string/resource/stop limits remain.
Pinned183-case corpus matches /tmp/lumyte-duration-reference.ndjson and C# tests
(9locales×4units×5precision/value cases plus3 signed/rounding cases). One demand
case verifies camera precision yields distinct1 day/1.0 days keys. New actual
finite-demand→owned test outlines→distance atlas→upload→Session→Vulkan fixture
selects the same duration text during point/line rendering, scale/rotation/paint
at three DPIs and exact immediate/retained equality (24readbacks). Borrowed leases
unchanged. Cold runner exceeded90s tool window; inspected absence of active test
runner then reran warm. Official Fallout Session1498 passed0skip including67
software-Vulkan fixtures (/tmp/lumyte-duration-session-final.log); source/style/
HTTP/demand342 passed0skip (/tmp/lumyte-duration-sources.log). Drawing2D unchanged,
prior549 not rerun/claimed fresh. Supported group verified locally/unpushed;
other units, general Intl/CLDR, advanced typography/line fitting, retained-layer
routing, resource orchestration and comprehensive official/Browser parity remain.

Extended currency group VERIFIED LOCALLY: prepared CAD/AUD/CNY/CHF/
INR/KRW/KWD/BHD profiles across existing nine locales, including zero/three
minor-unit digits and locale-specific alphabetic-symbol spacing. Static tables
were derived from Intl parts;216 pinned style-spec expression results are stored
in /tmp/lumyte-expanded-currency-reference.ndjson and new C# regressions.
Existing bounded formatting/preparation/resource contracts unchanged. Classified
CPU Session lane passed1647/0skip/0fail (official Fallout, concurrency1;
/tmp/lumyte-currency-cpu-classified.log). Group remains partially verified:
source suite342/0skip/0fail also passed (official CPU lane;
/tmp/lumyte-expanded-currency-sources-final.log). Final classified GPU lane PASSED100/0skip/0fail in9m51s
(/tmp/lumyte-currency-gpu-long.log), official Fallout, software Vulkan,
1800-second outer bound and90-second per-test diagnostics. Build had zero
warnings/errors. All34 split blend cases retain the original102 readbacks;
no tests or assertions excluded. Earlier timeouts are superseded, not passes.
Optional runner CLI diagnostics compiled and emitted actual trace/collector
files. Final affected CPU classification PASSED1647/0skip/0fail after theory
restructuring (/tmp/lumyte-currency-cpu-final.log), build zero warnings/errors.
Combined grouped evidence: CPU1647 + GPU100 + source342 =2089 passing tests.
Source342 pass above remains valid (source code unchanged). Supported currency,
runner diagnostics and test restructuring are verified; comprehensive work remains open.
No comprehensive Intl/rendering compatibility claim; all changes local/unpushed.

Typography preparation metadata group VERIFIED LOCALLY (CPU contract/integration): new bounded
ReadTextLayoutOptions reads one symbol layer before shaping, copies wrapping,
line-height, signed tracking and fixed-anchor auto alignment. Import uses the
same resolver to avoid diverging preparation/import contracts. No shaping or
network operation occurs; layer JSON capped64KiB/depth32, existing typography
bounds retained. Added default/custom/invalid/bounds regressions and connected
fixed-auto import tests to this preparation API. Official full Session CPU lane passed1658/0skip/0fail, build zero warnings/errors
(/tmp/lumyte-typography-justify-fixed.log). No rendering algorithm changed;
this is not fresh GPU parity evidence or a new property-coverage claim. Variable-anchor auto, dynamic typography,
line fitting and comprehensive rendering verification remain open.

Layer-level text-demand helper VERIFIED LOCALLY (CPU contracts): CompileTextLayerField
shares bounded static typography validation and field token/transform compilation
before finite demand collection. Six selector/unsupported-transform regressions
added. Full official Session regression passed1664, skipped67 GPU tests, failed0; build zero warnings/errors
(/tmp/lumyte-layer-demand-cpu-fixed.log). No fresh GPU evidence or property coverage claim.

Layer text-demand collection integration VERIFIED LOCALLY (CPU contracts): CollectLayer
connects static typography/token/transform validation to bounded finite demand
collection. Caller still selects source/filter inputs; no Record-time shaping or
network work. Regressions cover token/case, zoom samples, uniqueness, execution
and memory limits, cancellation before compilation. Full official Session regression
passed1667, skipped67 GPU tests, failed0; build zero warnings/errors
(/tmp/lumyte-collect-layer-cpu-fixed.log). No fresh GPU/parity claim.

Verified local CPU preparation group: PrepareLayerCatalog joins finite layer
 demand validation to shared static typography and catalog shaping, retaining
explicit host font/size/source/filter contracts and combined retention bounds.
Regressions cover successful shaping/deduplication, copied font metadata, atomic
invalid-demand/budget rejection, cancellation and backend failures. Full official
Session regression passed1670, skipped67 GPU tests, failed0; build zero warnings/errors
(/tmp/lumyte-layer-catalog-recovered.log). No fresh GPU or comprehensive
compatibility evidence claimed.

Verified local preparation ownership hardening: snapshot fonts before
caller-controlled demand enumeration and reject invalid metadata/budgets before
feature enumeration. Mutation and early-rejection regressions passed in the full
official CPU Session lane: 1672 passed, zero failures/skips; build zero warnings/errors
(/tmp/lumyte-layer-snapshot-fixed.log). No fresh GPU/parity claim.

Grouped rendering verification of the accumulated static typography, layer demand,
catalog orchestration and metadata ownership changes completed locally: official
Maps CPU lane 342 passed and Session GPU lane 100 passed, zero failures/skips;
software Vulkan (lavapipe), individual 90-second hang diagnostics retained.
Logs: /tmp/lumyte-typography-boundary-maps.log and
/tmp/lumyte-typography-boundary-gpu.log. Together with the unchanged Session CPU
lane (1672 passed), this boundary has 2114 passing tests. This is regression
evidence, not official pixel parity, Browser/UI verification or comprehensive
coverage; dynamic typography, line fitting and resource orchestration remain open.

UI/source integration recovery VERIFIED LOCALLY: the full map UI CPU suite
exposed ambiguous MvtResourceStage DI activation after finite multi-source support
added an IEnumerable constructor (DI resolves even an empty IEnumerable).
Collection routing now uses explicit FromRegistrations factory; local, memory
and single bounded constructors remain available for DI. Updated HTTP group and
duplicate-registration regression call sites; no route validation was weakened.
Official Fallout Maps.UI CPU10 and Maps CPU342 passed, zero failures/skips,
zero build warnings/errors. Logs /tmp/lumyte-map-ui-fixed.log and
/tmp/lumyte-map-ui-maps.log; initial10 activation failures in
/tmp/lumyte-map-ui-boundary.log are superseded. Covers retained map reuse,
unmount/session ownership, input capture, viewport sizing and source contracts;
not GPU pixels, Browser rendering, AOT, or whole-layer UI composition parity.
All changes local/unpublished; comprehensive implementation remains open.

Portable/native/transport activation and application retirement group VERIFIED
LOCALLY: added explicit DI regressions for local, in-memory (Browser-style) and
single bounded stages, plus factory-routed multi-source validation (empty,
duplicate and null inputs). Full official Maps.UI all-lane passed17/0fail/0skip,
including three real headless application retirement modes previously excluded
from CPU classification. Held resource cleanup keeps stopping incomplete,
quiescent producers do not advance again, and retirement stays on the owner
thread. Build zero warnings/errors; /tmp/lumyte-map-ui-all-contracts.log.
No new rendering property, Browser runtime, GPU pixel or AOT evidence claimed.

Portable in-memory source admission VERIFIED LOCALLY: InMemoryMvtRegistration
now preflights aggregate private payload/container reservation (default64MiB)
and finite entry count (default/max4096), not merely each tile independently.
It validates the complete input before copying payloads, rechecks charges during
copying, exposes EstimatedResidentBytes and supports cancellation before/between
copies and before publication. Charges include aligned payload, revision and
identity/container/admission overhead; excludes caller buffers and decoding and
is not an exact CLR RSS guarantee. Caller must still serialize input mutation.
Unreadable-first-buffer regressions prove aggregate/count rejection occurs
before payload access; exact6224-byte two-entry budget preserves independent
immutable copies after caller mutation. Full official Maps CPU344 and Maps.UI
all-lane17 passed, zero failures/skips, build zero warnings/errors. Logs
/tmp/lumyte-memory-admission-maps.log and /tmp/lumyte-memory-admission-ui.log.
Not new style property, Browser runtime, GPU or AOT coverage. Local only.

Evaluated text demand to glyph acquisition VERIFIED LOCALLY (CPU):
MapLibreGlyphSource.PlanDemand connects immutable layer token/transform demand
to scoped Unicode requests. Its retained metadata reservation includes the
upstream demand strings, is carried into LoadPlanAsync batch admission and
subsequent atlas budgeting, and does not retain features/selectors/demand objects.
Existing glyph planner limits256 unique strings/65536 UTF16 units/256 ranges and
policy scope remain explicit; this does not claim arbitrary-demand support.
Integration regression covers uppercase/deduplication across features/zooms,
exact combined-budget boundary, no-request failure, HTTP/PBF independent bitmap
result and cancellation. Full official Maps CPU345 passed, no failures/skips,
build zero warnings/errors (/tmp/lumyte-demand-glyph-group-final.log).
Analyzer diagnostics fixed without suppression. No shaping from server glyph
metrics, GPU upload automation, cache refresh or official/Browser parity claim.

Trimmed Browser importer group IMPLEMENTED, NOT FULLY VERIFIED: Browser map sample
now parses an actual v8 background/fill/line style including a camera expression,
instead of constructing hand-written MapStyle layers. Strict local WASM publish
exposed IL2026 reflection paths: replaced object JsonSerializer with a bounded
known-value Utf8JsonWriter traversal, and selected non-generic JsonNode insertion
for legacy composites/identity and text token construction. No trim/analyzer
suppression or disabled trimming. Five new compact Unicode/nested/scalar/escape,
UInt64 precision and output-cap regressions; full Session CPU1677 passed with
zero failures/skips and build warnings/errors (/tmp/lumyte-trim-json-final-cpu.log).
Strict trimmed WASM local artifact build PASSED
(/tmp/lumyte-maplibre-browser-final-publish.log). Real Chrome adopted MVT and
recorded13 commands, including retained reuse, but the full Browser verifier
FAILED on CDP Input.dispatchMouseEvent mouseWheel timeout
(/tmp/lumyte-maplibre-browser-final-execution.log). No complete input/shutdown,
GPU pixel or Browser compatibility claim. Keep this group open for diagnosis.

Browser wheel diagnosis remains OPEN (not verified): reproduced with existing
Chrome158 and test Chrome159; Chrome159 explicitly audited bundled SwiftShader.
Added bounded timeout diagnostics preserving failure: last20 errors/progress,
last4096 browser stderr and one3s read-only renderer-state probe on Input timeout.
Actual pan reached expected longitude-28.125/latitude13.92340389772334; app remains
Running, renderer responds, no reported JS/GPU errors, but the timed-out wheel
never appears in DOM capture events/default records and zoom remains0. This
narrows the observed boundary to CDP/browser wheel dispatch before application
wheel handling; it does NOT establish a root cause or exonerate hosting/rendering.
Disabling threaded scrolling experimentally did not help and was removed.
Logs /tmp/lumyte-browser-wheel-diagnostics.log,
/tmp/lumyte-browser-wheel-state.log and /tmp/lumyte-browser-wheel-main-thread.log.
Verifier syntax check passed; no relaxed assertions, synthetic DOM wheel,
increased original input timeout or success claim. Dedicated browsers cleaned up.

Browser input/presentation diagnosis remains OPEN: minimal native DOM wheel,
real pointer capture/drag/release and continuous WebGPU clear controls all passed
under the same Chrome159/SwiftShader flags. The map's first native wheel before
pan also passed; repositioning the scrolled canvas did not fix post-pan failure.
Waiting two animation frames after observed camera mutation reveals WebGPU
loss: `A valid external Instance reference no longer exists.` Device recreation
can follow while the public app state again says Running. This is a concrete
presentation/device-loss failure, not proof of its underlying root cause.
The strict verifier now waits that frame boundary, classifies graphics failures
from console warnings/info as well as errors, and rejects device loss promptly;
no synthetic input, retries or reduced assertion coverage. Classification's two
Node regressions passed; full strict Browser verifier still FAILED on the newly
explicit loss (/tmp/lumyte-browser-loss-strict.log). Broader Browser group stays
IMPLEMENTED/PARTIALLY VERIFIED, not complete. Temporary adapter/GPU wrapper
retention experiment did not help and its generated artifact was restored.
Control logs: /tmp/lumyte-minimal-wheel.log,
/tmp/lumyte-minimal-wheel-capture.log, /tmp/lumyte-minimal-wheel-webgpu.log,
/tmp/lumyte-browser-wheel-first.log, /tmp/lumyte-browser-wheel-visible.log,
/tmp/lumyte-browser-wheel-frame.log, /tmp/lumyte-browser-adapter-lifetime.log.

Browser loss chronology CORRECTION: bounded real WebGPU tracing shows the FIRST
queue submission (at14.458s page time) never completed successfully; its
onSubmittedWorkDone rejected33.223s later with device.lost reason unknown and
`A valid external Instance reference no longer exists.` No explicit device
 destroy occurred first. Therefore loss observed after pan is NOT evidence that
pan/redraw caused it; initial GPU work/presentation was already pending while
CPU tile adoption and retained recording succeeded. Trace has32events, no
truncation: /tmp/lumyte-maps-browser-loss-trace.json; strict run log
/tmp/lumyte-browser-loss-traced.log. Isolated generated-artifact loss/destruction
logging was restored after diagnosis (/tmp/lumyte-browser-device-order.log).
Maps now reuses the existing opt-in bounded GPU trace (max2000events), writes it
on success/failure, and observes native device destroy/lost chronology without
replacing promises, adding GPU work, retaining descriptors, or swallowing errors.
Full related Node trace/loss/diagnostic regressions19passed, zero failures/skips,
including hostile loss-metadata isolation. Actual Browser gate remains FAILED;
no initial successful GPU rendering or comprehensive Browser compatibility claim.
Next isolation must target first submitted draw work, not assume input routing
or adapter-wrapper collection is the cause.

Basic draw-record specialization VERIFIED LOCALLY (final boundary completed): diagnostic
controls suppressing all draws or only observed pipeline3 complete native input
and stop, but are NOT rendering verification. Every generated artifact restored.
Captured failing actual fragment WGSL (~97KiB) was the basic record interpreter
with large private evaluator arrays. Added real basic-small/basic-medium shader
variants selected only with conservative CPU-verified root closure bounds<=8
or<=16; larger graphs retain the full evaluator. Canonical basic metadata/ABI,
immediate/retained uploads and RenderGraph routing all remain consistent.
Exact threshold regressions added; full Drawing2D CPU525 passed, zero failures/
skips, build zero warnings/errors (/tmp/lumyte-basic-specialization-cpu.log).
Strict trimmed WASM build passed (/tmp/lumyte-basic-specialization-wasm.log).
Actual full Browser verifier WITH ALL DRAW CALLS ENABLED passed pan/wheel,
Ctrl+wheel/default ownership, tile adoption, retained reuse and clean stop
(/tmp/lumyte-browser-specialization.log). Trace proves3successful queue
completions, zero rejects, and only normal destroyed loss at shutdown
(/tmp/lumyte-browser-specialization-trace.json). This establishes useful local
software-Browser regression evidence, not a driver root-cause proof or parity.
Final grouped Browser PNG and full Drawing2D/Session CPU/Maps/UI/Session GPU
regression command is still running; do not mark the full group verified until
it succeeds. No push/publication or comprehensive coverage claim.

Final specialization boundary completed successfully (all original draws enabled):
Drawing2D ALL553, Session CPU1677, Maps CPU345, Maps.UI ALL17 and Session
GPU100 passed:2692 total, zero failed/skipped. Official runner logs are
/tmp/lumyte-basic-final-{drawing,session-cpu,maps,ui,gpu}.log. Browser PNG gate
also passed800x600/22colors plus native pan/wheel/Ctrl+wheel, page ownership,
z1 tile adoption, direct/retained reuse and orderly stop; evidence in
/tmp/lumyte-browser-specialization-pixels.log. The preceding pending-boundary
statement is superseded by this terminal result. Software SwiftShader/lavapipe
local regression only: no official pixel parity, hardware-driver root cause,
dynamic typography, line-fitting or comprehensive coverage claim. All changes
remain local; no push/publication.

Catalog stop/atomic retry boundary: Prepare rejects pre-cancellation before caller
input enumeration and font snapshot. Backend cancellation/failure regressions
prove no catalog is returned and immutable demand remains reusable for retry.
Full official Maps suite348 passed, zero failures/skips, zero build warnings/errors
(/tmp/lumyte-catalog-stop-group.log). Verified locally for CPU preparation/stop
contracts only; no new GPU/Browser or comprehensive coverage claim.

Verified local catalog ownership group: bounded single indexed font snapshot and
actual enumerated layout-count admission; glyph catalog early cancellation.
Added adversarial font enumeration/mutation and invalid-name regressions.
Full official Maps352 and Session1677 CPU tests passed (2029 total), zero failures;
Session67 GPU tests skipped. Logs /tmp/lumyte-catalog-index-final-{maps,session}.log.
CPU ownership contracts verified; no new GPU/Browser/comprehensive coverage claim.

Verified local CPU demand-to-owned-distance-atlas pipeline: shapes finite demand then
runs Lumyte's owned distance-field generator, admitting simultaneous retained
demand, reserved outlines and generator capacities before backend work. CPU
regressions cover empty results, overlapping reservation rejection/overflow and early cancellation.
Full official Maps suite357 passed, zero failures/skips and zero build diagnostics
(/tmp/lumyte-demand-distance-final.log). No new rendering parity or GPU evidence.

Verified local CPU layer-to-distance-atlas preparation group: importer typography,
finite transformed demand and owned CPU field generation connected through one
convenience API. Added propagation/admission/cancellation regressions. Full official Maps
boundary passed359 tests, zero failures/skips and zero build diagnostics
(/tmp/lumyte-layer-distance-final.log). CPU preparation verified, not rendering
parity or comprehensive coverage. No fresh GPU/Browser evidence. No publication.

Verified local layer-to-owned-distance-atlas rendering boundary: the currency text
GPU fixture now prepares directly from layer JSON through demand/shaping/field
generation, then binds uploaded fields and renders point/line text at three DPI
scales with camera size/rotation, opacity/halo and immediate/retained equality.
All24 readbacks retained; backend exact text/font/size and nonempty fields asserted.
Official SessionCPU1677 and SessionGPU100 passed, zero failures/skips or build
diagnostics (/tmp/lumyte-layer-distance-render-{cpu,gpu}.log). Together with prior
Maps359 preparation boundary this verifies the convenience pipeline locally,
not official pixel parity, automatic resource updates or comprehensive coverage.
No new Browser evidence. No publication.

Verified local CPU binding admission group: owned text distance-atlas binding admits
all text/field reservations before consulting borrowed sprites or constructing runs,
and checks stop between field lookups. Multi-text admission/cancellation/failure-retry
regressions pass. Official Session boundary: 1678 passed, 67 GPU tests skipped,
zero failures (/tmp/lumyte-bind-batch-final.log). No fresh GPU/Browser or
comprehensive coverage claim. Local changes only; no publication.

Verified local owned-text upload integration: production upload overload
uses exact CPU distance atlas encoding/descriptors and conservative source retention;
shared text pixel fixtures now use production staged upload rather than bespoke
GPU allocation. Budget/stop and retry fault tests extended. Official full Session CPU 1678 and
GPU 100 passed, zero failures/skips and zero build diagnostics
(/tmp/lumyte-owned-upload-cpu-fixed.log, /tmp/lumyte-owned-upload-gpu.log).
Existing text pixel fixtures retain point/line, DPI, camera and immediate/retained
readbacks through production upload. No fresh Browser, official parity, automatic
resource-update or comprehensive coverage claim. Local only; no publication.

Verified local CPU admission correction: include font metadata in the owned text
atlas Bind whole-batch reservation before consulting borrowed sprites. Regression
covers long font names, stop and repeat binding. Official full Session boundary:
1679 passed, 67 GPU skipped, zero failures; build succeeded with no diagnostics
(/tmp/lumyte-bind-font-admission.log). No fresh GPU/Browser or parity claim.
No publication; comprehensive coverage remains unfinished.

Verified local CPU layer-demand policy integration: PrepareLayerDistanceAtlas now
accepts whole-plan evaluation, expression-node and demand-memory limits rather than
silently fixing them to defaults. Demand memory must fit combined admission;
exhausted policies reject before shaping, and empty demand respects small explicit
policies. Existing positional cancellation calls remain source-compatible.
Official full Session:1680 passed,67 GPU skipped,zero failures
(/tmp/lumyte-demand-policy-verified.log). Constructor/formatting diagnostics fixed
without suppression before final verification. No fresh GPU/Browser/parity claim;
comprehensive coverage unfinished and no publication.

Verified local CPU eligible text-demand compiler: CompileEligibleTextLayerField
combines modern expression filters, static visible/none and half-open minzoom/maxzoom
with the existing token/transform selector. Ineligible branches return blank without
evaluating text, so Collect charges selection/filter/text nodes under one shared
whole-plan budget. Source selection remains host-owned; legacy filters and dynamic
visibility explicitly reject in this opt-in API. Existing caller-selected APIs keep
their prior behavior. Session1682 passed,67 GPU skipped,zero failures
(/tmp/lumyte-eligible-demand-verified.log); test analyzer diagnostics corrected before
the final boundary. No new GPU/Browser/reference parity or automatic-update claim.
All changes local, comprehensive coverage unfinished.

Verified local rendering group: eligible demand can now be opted into
CollectLayer, PrepareLayerCatalog and PrepareLayerDistanceAtlas; previous caller-
selected defaults remain unchanged. Camera-only visibility expressions validate
visible/none at evaluation and reject feature dependencies. CPU regression1684
passed,67 GPU skipped (/tmp/lumyte-eligible-pipeline-cpu-final.log); initial test
analyzer diagnostics fixed without suppression. Full official GPU boundary100 passed, zero failed/skipped and zero build diagnostics
(/tmp/lumyte-eligible-pipeline-gpu.log). Currency field fixture excludes a second
feature during demand preparation and retains all24 existing point/line/DPI/camera/
immediate-retained readbacks. CPU-only GPU skips are superseded by this separate
GPU lane, not counted as additional successes. Source selection, automatic updates
and official rendering parity remain open; no Browser claim or publication.

Verified local CPU source-aware demand group: CollectSourceLayers binds an
explicit vector source ID and ordinal source-layer name before evaluating eligible
text demand. Layer enumeration and selected feature/zoom work are bounded;
unrelated feature arrays are not evaluated. Full official Session CPU lane:1685
passed,zero failures/skips,zero build diagnostics (/tmp/lumyte-source-demand-fixed.log).
Regression covers matching-layer deduplication, ordinal/source mismatches, invalid
selected arrays, layer/evaluation limits and cancellation. No new GPU/Browser
verification or automatic source-update claim; comprehensive coverage remains open.

Verified locally for CPU contracts: PrepareSourceLayerCatalog connects explicit
vector source/layer binding to eligible demand and bounded immutable catalog
preparation. No backend invocation until whole demand selection succeeds.
Full official Session:1686 passed,67 GPU skipped,zero failures
(/tmp/lumyte-source-catalog-fixed.log). Missing test namespace corrected before
verification. Not fresh GPU, Browser or automatic resource-update coverage.

Verified locally for CPU contracts: source-bound CPU distance-atlas convenience
pipeline uses ordinal source/layer selection and eligibility. Whole demand succeeds
before shaping; combined reservations, stop, backend failure and retry are tested.
Full official Session:1687 passed,67 GPU skipped,zero failures
(/tmp/lumyte-source-distance.log). No fresh GPU/Browser/parity or automatic-update
coverage is claimed.

Source-bound rendering VERIFIED LOCALLY: existing24 currency
point/line/DPI/camera/immediate-retained readbacks exercise explicit source/layer
selection, ordinal nonmatches, excluded features and duplicate layers before
shaping and owned atlas upload. Full official Session CPU1687 and GPU100 passed,
zero failures/skips (/tmp/lumyte-source-bound-render-cpu.log and
/tmp/lumyte-source-bound-render-gpu.log). No fresh Browser, official parity or
automatic resource-update coverage is claimed.

Verified locally: source-bound glyph planning composes eligible demand with scoped
glyph requests and combined retained metadata accounting. Full Maps.Tests: 360
passed, zero failures/skips (/tmp/lumyte-source-glyph-plan-verified.log), covering
Unicode selection, bounds, cancellation and retry. No new rendering or
automatic-update coverage claim.

Verified locally: source-bound glyph acquisition integration exercises eligible
source/layer demand through sequential transport, explicit cache reuse, combined
atlas admission and independent CPU lifetimes. The second-range HTTP failure/retry
fixture checks no implicit cache mutation or partial batch. Full official Maps.Tests:
361 passed, zero failures/skips, successful build with zero diagnostics
(/tmp/lumyte-source-glyph-acquisition.log). No new GPU, Browser, official parity or
automatic-update coverage claim; comprehensive implementation remains unfinished.

Verified locally: opt-in HttpMapLibreGlyphLoader.LoadAtlasAsync composes finite
acquisition and CPU packing under disjoint decode/batch and atlas reservations.
Invalid dimensions, encoding, font/range count and minimum packing reservation
reject before HTTP. No cache insertion, GPU upload or automatic update is added.
Full official Maps.Tests362 passed, zero failures/skips/build diagnostics
(/tmp/lumyte-combined-glyph-atlas.log). Cancellation, pre-I/O admission,
retry and atlas lifetime after loader shutdown covered; no fresh GPU parity claim.

Combined atlas integration VERIFIED LOCALLY for cache and acquisition paths:
two source-bound ranges, exact combined admission and one-byte-short decode/packing
limits, scope validation even on cache hits, cancellation, unchanged cache and
retry, byte-identical atlas and lifetime after shutdown. Full official Maps.Tests362
passed with zero failures/skips/build diagnostics (/tmp/lumyte-combined-atlas-cache.log).
No fresh GPU/Browser/parity or automatic-update coverage is claimed.

Combined atlas lifecycle VERIFIED LOCALLY: an uncooperative response body keeps
owner stop pending until actual release; no atlas escapes shutdown. Second-range
HTTP failure through LoadAtlasAsync leaves the explicit cache unchanged and
permits complete retry. Empty/oversized plans and nonfinite pixel ratio reject
before HTTP. Full official Maps.Tests363 passed, zero failures/skips/build
diagnostics (/tmp/lumyte-combined-atlas-stop.log). CPU/transport evidence only;
no new GPU, automatic-update or comprehensive compatibility claim.

Line typography orientation group VERIFIED LOCALLY for CPU: static tangent line
and line-center preparation resolves all valid justification preferences to center;
viewport line auto resolves its fixed anchor. Shared metadata reader and importer
agree, invalid enums still reject. Existing dynamic rotation alignment behavior is
preserved, not claimed to reshape on alignment changes. Reference inspected:
maplibre-gl-js/src/symbol/symbol_layout.ts textAlongLine and textJustify branches
(upstream main fetched locally during implementation). Full official Session1697
passed,67 GPU skipped,zero failures (/tmp/lumyte-line-justify-verified.log).
No fresh GPU/shaping pixel parity or variable-anchor auto coverage claim.

Line typography rendering group VERIFIED LOCALLY: all24 existing synthetic-outline
distance-field point/line/DPI/camera/immediate-retained readbacks retained while
preparation requests left tangent justification and checks normalized center metadata.
Line imports exercise auto/right preferences. Full official Session CPU1697 and
GPU100 passed, zero failures/skips, successful builds
(/tmp/lumyte-line-typography-cpu.log, /tmp/lumyte-line-typography-gpu.log).
Synthetic geometry integration only, not real-font paragraph or official pixel parity.
Dynamic reshaping, variable-anchor auto and comprehensive coverage remain open.

Real-font paragraph integration: six Parley/DejaVu line-orientation cases added,
VERIFIED LOCALLY: full official Parley suite122 passed, zero failures/skips,
zero build diagnostics (/tmp/lumyte-real-font-line-final.log).
Checks native glyph origins/bounds with unequal lines and negative spacing; not
MapLibre official pixel parity or GPU validation. No coverage status upgraded yet.

Real-font em measurement integration VERIFIED LOCALLY: six additional native
DejaVu cases compare all glyph origins/bounds with independently configured
20px layouts across no-wrap/4em/8em widths, signed spacing and line heights.
Nonvacuous checks require wrapping, line-height and spacing changes to alter
geometry. Backend adaptation maps max-width0 to positive infinity and uses
explicit preparation size20 (layer text-size is not implicitly selected).
Full official Parley128 passed, zero failures/skips/build diagnostics
(/tmp/lumyte-real-font-measurements-final.log). Test-only; not GPU/official
MapLibre shaping parity or dynamic typography support.

Legacy filter strict numeric consistency VERIFIED LOCALLY for CPU: equality,
membership and ordered comparisons now accept all11 CLR numeric representations
via shared MapStyleNumber classification (including int/uint/short/ushort/byte/
sbyte/decimal). Existing decimal comparison retains exact large integer behavior;
strings/booleans are not coerced, NaN/infinity/decimal overflow remain nonmatching.
End-to-end Session recording fixtures cover88 positive type/operator combinations
and numeric boundary exclusions. Full official Session1699 passed,67 GPU skipped,
zero failures/build diagnostics (/tmp/lumyte-legacy-numeric-filters-final.log).
No fresh GPU, official numeric coercion parity or broader filter coverage claim.

Dynamic text-transform group VERIFIED LOCALLY for CPU: shared bounded lazy
match selector used by layer demand, eligibility, catalog preparation and importer.
Supports none/uppercase/lowercase from feature/camera expressions, tokens before
case mapping, strict enum/type failure and hidden-branch laziness. Existing node/
string/admission limits retained; expanded selector may hit compiler capacity sooner.
Session1701 passed with67 GPU skips; Maps363 passed without failures/skips
(/tmp/lumyte-dynamic-text-transform.log, /tmp/lumyte-dynamic-text-transform-maps.log).
No dynamic wrapping/font/size reshaping, fresh GPU or official Unicode parity claim.

Dynamic text-transform GPU integration VERIFIED LOCALLY: all24 existing synthetic
point/line, DPI1/1.5/2, camera, immediate/retained distance-field readbacks now
collect and prepare uppercase/lowercase demand and select it through the imported
camera expression. Existing pixel expectations, scale/rotation/halo checks and
no-draw-time-shaping assertions retained. Full official Session CPU1701 and GPU100
passed, zero failures/skips/build diagnostics (/tmp/lumyte-dynamic-transform-gpu-cpu.log,
/tmp/lumyte-dynamic-transform-gpu.log). Synthetic case layouts intentionally share
geometry; not real-font case-shape or official Unicode/pixel parity. Dynamic
font/wrapping and comprehensive coverage remain unfinished. Local only.

Real-font dynamic case follow-up VERIFIED LOCALLY: six native DejaVu
fixtures check camera-selected token case demand, deduplication, complete
glyph identity/origins/bounds and distinct upper/lower glyph IDs. Full official
Parley regression134 passed, zero failures/skips/build diagnostics
(/tmp/lumyte-real-case-fixed.log). Not new GPU/official Unicode parity;
comprehensive coverage remains unfinished. Local only.

Modern logical text demand group VERIFIED LOCALLY for CPU: nested all/any/none,
empty logical identities and strict lazy boolean predicates normalize before
bounded selector compilation. Legacy filters still reject. Full official Session
1709 passed, 67 GPU skipped; Maps363 passed, zero failures/build diagnostics
(/tmp/lumyte-demand-logical-fixed.log and /tmp/lumyte-demand-logical-maps.log).
No new GPU/official parity claim; comprehensive coverage remains unfinished.

Demand-safety group VERIFIED LOCALLY for CPU: logical normalization avoids
repeated subtree serialization; whole-layer64KiB/depth32 and1024 logical-node
admission remain. Adversarial hidden/wide/deep/mixed-legacy admission and aggregate
execution-budget regressions run before shaping. Full official Session1711 passed,
67 GPU skipped; Maps363 passed, zero failures/build diagnostics
(/tmp/lumyte-demand-safety-fixed.log and /tmp/lumyte-demand-safety-maps.log).
No new property coverage, fresh GPU or official parity claim.

Legacy existence text-demand group VERIFIED LOCALLY for CPU: has/!has
normalize into charged lazy expressions, including $id/$type and nested logical
composition. Unknown special keys and malformed arity reject before evaluation.
Other legacy comparison/membership filters remain unsupported by demand preparation.
Full official Session1712 passed/67 GPU skipped and Maps363 passed, zero failures
(/tmp/lumyte-demand-existence-fixed.log, /tmp/lumyte-demand-existence-maps.log).
No fresh GPU or official parity claim; comprehensive coverage remains unfinished.

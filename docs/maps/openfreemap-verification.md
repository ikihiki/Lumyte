# OpenFreeMap実地図UIの検証

## 対象と再現

- 基準: main `8779e329080032337aac3bc38948d84e48efd808`、作業branch `feat/maps-openfreemap`。
- 検証日: 2026-12-05。Linux x86_64、.NET SDK 10.0.403。
- 初期位置: 東京駅（139.7671, 35.6812）、zoom 14。zoom 12～14、各25個の有限登録。
- データ: <https://tiles.openfreemap.org/planet> のTileJSONが返す `20261122_124456_pt` 版。
- 形式: OpenMapTiles MVT。水域・建物の面とtransportationの線・面を明示decodeし、レイヤー名を維持する。
- 表示: 今回の実行サンプルは水域の面と道路の線に限定。地名、道路名、建物塗り、道路面は表示確認の対象外。

[共通環境](../development-environment.md)を有効化し、次の順で実行する。

```sh
dotnet run --project build -c Release -- --target Compile --project samples/Lumyte.Maps.Sample
VK_DRIVER_FILES=/usr/share/vulkan/icd.d/radeon_icd.json WGPU_BACKEND=vulkan \
  dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/maps/README.md#workflow \
  headless --openfreemap --font /usr/share/fonts/truetype/dejavu/DejaVuSans.ttf \
  --compact --offscreen --verify --screenshot /path/to/tokyo.png
```

`--offscreen` は通常Desktopと同じwgpu rendererを使い、window surfaceは作らない。
UI owner上で記録し、明示的なtexture/barrier/copy、GPU完了待機、readbackを経てPNGを作る。
PNGのencodingだけは既存UIサンプルの実装を再利用する。全透明readbackは失敗として拒否する。

## 確認結果

- Maps.Tests: 92成功、失敗・skipなし。fixtureの厳密性、OpenMapTiles選択、transportationの面、schema間のkey非共有、実Resources stageを含む。
- Maps.Session.Tests: GPU opt-in時は43成功、失敗・skipなし。既存の解析的なVulkan画素oracleを維持。
- 元のローカルHeadless sample: 固定移動経路、実タイル採用、Manager generation回収、正常停止を確認。
- 実HTTP／UI: 可視4/4タイルを採用。通常UI入力leaseでwheel zoom -0.25と復帰、40×20論理pixelのdragを実行し、再び全可視タイルの採用を待って正常停止。
- 操作後camera: 経度139.7653833862305、緯度35.68189717814104、zoom 14。
- GPU: wgpuのVulkan経路、AMD PCI `1002:1586` のradeon ICD、640×480。software GPUの結果とは混同しない。
- PNG: `artifacts/openfreemap/tokyo-verified.png`。道路・水域・東京駅周辺の形状、操作説明、帰属を目視確認。alphaは全画素255で、背景・道路・水域の複数色を確認。
- PNG SHA-256: `60cd81a880dc7c7d31d31832ea280af29f7a43a50b327d1de62fccabdb8f7b85`。

帰属は画面下部へ表示する。公開配信先は利用者が明示opt-inした手動検証だけで使い、CIの外部依存にはしない。
取得したタイルそのものをfixtureとして保存・再配布せず、ディスクcacheも追加しない。

## 検証の境界と未解決事項

- RadeonからXvfbへのpresentはDRI3不足で失敗した。software Vulkanのwindow試行も有界な確認内で完了しなかったため停止した。offscreen画像の成功をnative windowのpresent成功とは扱わない。
- 一部の試行（直接Vulkanの実都市描画、建物・道路面を含む密なスタイル）では全透明readbackを観測した。既存の小さい解析的なVulkan試験は成功しており、backend全体の非対応とは断定しない。原因は未解決で、該当画像を成功の証拠には使わない。
- 動作確認した表示経路はwgpu、水域fill、道路strokeに限定する。建物・道路面を追加するときは、この組合せを独立に再検証する。
- 物理モニター、利用者の端末、Browser、全世界の連続移動、SLA、性能・フレームレートは未検証。

## main統合後の回帰検証

main `afe39ffdfe53ed1d31e3744cddf3a8b4487db761` のカートグラフィ機能との競合を統合し、
明示的なfixture layer・Point geometry・decoder variant v3と、OpenMapTilesのschema分離を併存させた。
統合後にMaps.Testsは108件、GPU opt-inのMaps.Session.Testsは75件が成功し、失敗・skipはなかった。
これは上記の実都市画像を再取得したという意味ではなく、最新mainとの統合に対する回帰検証である。

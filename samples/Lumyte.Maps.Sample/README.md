# 地図UIサンプル

## ローカルfixture

既存のlauncherから実行します。

```sh
dotnet run --project samples/Lumyte.Samples -c Release -- --sample maps --backend headless --configuration Release
dotnet run --project samples/Lumyte.Samples -c Release -- --sample maps --backend desktop --configuration Release
```

Headlessは時間と処理を制限したCPU／描画記録のみのアプリ試験で、デコード済みタイルの実際の採用を待ちます。GPU画像を検証したものではありません。Desktopでは同じ公開`IUiApplicationContent`実装を画面へ表示します。ウィンドウのタイトルには、OSMデータを使わない手作り試験であることを示します。公開タイル配信先へは接続しません。一時的な小さなMVTを生成し、停止後にサンプルが所有する一時ディレクトリを削除します。

contentは`MapSession`を所有し、`ResourceManager`を借用します。Initializeで`MapView`を公開し、Advanceで上限内の完了採用を進め、BeginStopで処理を停止します。ホストのGPU使用完了後にRetireAsyncでsessionを返却し、ReleaseAsyncではサービスの所有権をアプリscopeに残します。CPUのみのcontentでも`IUiApplicationGraphicsContent`で復旧を明示的に確認し、旧GPU viewを保持しません。

試験形状には半透明の水域、穴付き建物、道路の縁取りと内側の別passを含みます。M4 の動的 session を使い、ドラッグによるパンとポインター基準のホイールズームに対応します。zoom 0～2 の全21 IDへ同じ小さな手作り MVT のローカルファイルを割り当てます。これは実都市の異なる解像度ではありません。常駐8 slot、先読み2候補で、不要 tile の LRU と Manager の未使用 generation 回収を進めます。HTTP は使いません。Native／Browserの検証範囲と現在の制約は[検証手順](../../tests/Maps/README.md)を参照してください。

Browser サンプルの検証スクリプトは CDP の実マウス入力を DOM へ配送し、40×20 論理 pixel のパンと +0.25 zoom のポインター基準を camera の公開観測値で確認します。これはブラウザーの実イベント経路の検証で、物理マウスや実画面での操作確認とは区別します。

Headless は 512×256 論理 pixel で zoom 2 の16中心を巡回して再訪する固定経路を実行します。各段の可視採用・配送／maintenance 終端を待ち、Manager の実解放を1回以上要求してから停止します。tile の保持 counter が減るだけの成功扱いにはしません。ローカル registration の21 ID／入力ファイルと host 記録の予算は session の CPU tile 予算とは別です。Browser サンプルは M3 の有限集合の互換確認を継続し、現在の Browser cleanup 例外を成功へ読み替えません。

## OpenFreeMapの実地図を表示する（明示opt-in）

```sh
dotnet run --project samples/Lumyte.Samples -c Release -- --sample maps --backend desktop --configuration Release -- --openfreemap --font /path/to/font.ttf
```

起動時に `https://tiles.openfreemap.org/planet` のTileJSONを最大64 KiBまで読み、現在の版付きタイルURLを解決します。通信先は `tiles.openfreemap.org` のHTTPS配下に限定します。東京駅を初期中心とし、zoom 12～14それぞれ中心付近5×5、合計75個の登録済みタイルから画面に必要なものだけを取得します。これは全世界の無制限ストリーミングではありません。登録地域の外は背景になります。ドラッグでパン、ホイールでポインター基準ズームができます。

OpenMapTilesの `water` と `building` の面、`transportation` の線・面だけを明示選択し、元のレイヤー名を保持してLumyteへ接続します。実行サンプルの既定スタイルは、画素を確認した水域の面と道路の線に限定します。建物・道路面の大量塗りは今回の表示確認に含めません。地名・道路名・POI・ラベル配置や、配布されているMapLibreスタイルの完全再現は対象外です。従来の手作りfixture schemaは既定のまま厳密に検証し、この追加schemaとはcache identityを分離します。

フォントは利用者が明示指定します。帰属は画面下部へ表示します（OpenFreeMap / © OpenMapTiles / © OpenStreetMap contributors、<https://www.openstreetmap.org/copyright>）。配信条件は <https://openfreemap.org/tos/> を参照してください。アプリを識別するUser-Agentを送信し、HTTP sourceは直列取得します。ディスク保存、一括オフライン取得、公開サーバーを使う自動CIテストは追加しません。

検証時だけ `--verify` を追加すると、実タイルの可視集合を待ち、通常UIのwheelとpointer leaseでズーム・パンして再び到着を待ち、正常停止します。Desktopでは `--screenshot /path/to/output.png` を併用すると、完了したGPU frameのPNGを保存します。Headlessでも同じ実HTTP・decode・UI入力を確認できますが、画素の検証ではありません。

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- headless --openfreemap --font /path/to/font.ttf --verify
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- desktop --openfreemap --font /path/to/font.ttf --verify --screenshot /path/to/tokyo.png
```

HTTP sourceの入力cache（128 MiB）、sessionの予約・保持（512 MiB）、記録変換（512 MiB）は別予算です。finite modeでは採用済みタイルを終了まで保持します。ネットワークやTLS、ホストのGPU資源、他のResources資源を含むprocess全体の上限を保証する値ではありません。取得・デコード失敗は `--verify` ではエラーとして報告し、架空の地図を代替表示して成功扱いにはしません。

### 仮想ディスプレイとGPU読戻し

`--compact` は640×480・10pxの表示に切り替えます（既定1024×768・14px）。
Xvfb等がDRI3を提供しない場合、ハードウェアVulkan adapterはそのsurfaceへpresentできません。
その環境では `headless --offscreen --verify --screenshot /path/to/tokyo.png` を使うと、
同じUIの実入力・タイル到着を確認した後、Mapsの画素試験と同じ明示的なbarrier・readback手順で、Desktopと同じwgpuのoffscreen targetへ描き、
GPU完了・readbackを待ってPNGを保存できます。これはnative windowへのpresent検証ではありません。
`VK_DRIVER_FILES` で対象ICDを明示し、software GPUとhardware GPUの結果を区別してください。

実データ・GPU・presentを分けた今回の結果は[OpenFreeMap検証記録](../../docs/maps/openfreemap-verification.md)を参照してください。

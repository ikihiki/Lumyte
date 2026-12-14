# Lumyte.Graphics.Direct3D12

Windows の Direct3D 12 グラフィックスバックエンドです。
C# の `Direct3D12Device` が `IGraphicDevice` を直接実装し、C++ の小さな C ABI を通じて
Agility SDK の Direct3D 12 と Windows SDK の DXGI を使用します。外部 binding package は不要です。

## Agility SDK の切り替え

ビルド時の `--agility-channel` で選択します。既定は `Stable` です。

| 指定 | NuGet version | SDK version |
| --- | --- | --- |
| `Stable`（一般版・既定） | `1.620.1` | 620 |
| `Preview` | `1.722.0-preview` | 722 |

```powershell
dotnet run --project build -c Release -- --target Compile --project samples/Lumyte.Graphics.Direct3D12.Sample --agility-channel Stable
dotnet run --project build -c Release -- --target Compile --project samples/Lumyte.Graphics.Direct3D12.Sample --agility-channel Preview
```

`Publish`、`Pack`、`Test` でも同じ引数を使用できます。通常の MSBuild では
`-p:LumyteAgilityChannel=Stable` または `Preview`、シェルで固定する場合は
`$env:LumyteAgilityChannel = 'Preview'` を使用できます。不明な値は拒否します。
切り替えるときは restore と build を実行してください。`--no-build` の実行は最後にビルドした版を使用します。
native の中間出力は SDK version ごとに分離し、出力の shim と SDK DLL は選択した版を毎回コピーします。
pack したパッケージは選択済みの版を同梱するため、利用先で channel を変えても切り替わりません。
両版のパッケージを保持する場合は `--output` で保存先を分けてください。

NuGet restore で取得した同一 package のヘッダーを CMake に渡し、対応 architecture の DLL と license を
アプリの `AgilitySDK/` へコピーします。publish と NuGet 利用時も同じ配置です。
プレビュー runtime の実行には Windows の開発者モードと、Agility SDK に対応した OS が必要です。
OS 設定はセットアップや実行時に自動変更しません。

`ID3D12SDKConfiguration1.CreateDeviceFactory` に絶対パスと、選択した版の `D3D12_SDK_VERSION` または `D3D12_PREVIEW_SDK_VERSION` を渡し、
factory から device を生成します。プロセス全体の SDK 設定や host exe の export は変更しません。
生成後の `ID3D12DeviceConfiguration.GetDesc().SDKVersion` を検証し、`SdkVersion` に保存します。
指定 runtime がない、version が一致しない、preview が許可されていない場合は失敗し、OS runtime へ fallback しません。
debug layer も同じ factory から取得します。

- [Microsoft の SDK 配布一覧](https://devblogs.microsoft.com/directx/directx12agility/)
- [Device Factory の仕様](https://microsoft.github.io/DirectX-Specs/d3d/IndependentDevices.html)
- [プレビュー runtime の開発者モード要件](https://devblogs.microsoft.com/directx/dx-dump-files-preview/)

```csharp
using var owner = Direct3D12Device.Create(new() { UseWarp = true });
IGraphicDevice device = owner;
```

`AdapterIndex` は DXGI の列挙 index です。既定は hardware の index 0 で、software adapter を拒否します。
`UseWarp = true` は WARP を明示選択し、hardware index との同時指定は拒否します。
fallback は行いません。feature level 11.0 以上と Enhanced Barriers を要求し、direct queue を生成します。
`EnableDebugLayer` は同梱 SDK Layers と DXGI debug 機能を要求し、利用できなければ生成に失敗します。

## 対応範囲

Vulkan と同じ `IGraphicDevice`／command／encoder API を実装します。

| 機能 | Direct3D 12 実装 |
| --- | --- |
| Buffer | Default／Upload／Readback、型付き・shader data、map、copy、Index／Indirect／SRV／UAV |
| Texture | 2D、mip、array、color 10 形式、Depth32Float／Depth24Stencil8、view、明示的 copy |
| Sampler／Argument Table | 論理 slot と参照、device共有heap内のtable専用descriptor block |
| Shader | Slang DXIL SM 6.6、root 定数、参照を含む shader data、オンライン／オフライン共通 ABI |
| Graphics | clear／load／store、depth／stencil、blend、viewport／scissor、indexed／indirect draw |
| Compute | root 引数、dispatch／indirect dispatch、GPU 書き込み |
| Synchronization | Enhanced global／whole-buffer／texture subresource barrier、binary semaphore、submission fence |
| Presentation | 借用 HWND、DXGI flip-discard、acquire／present／resize、frame lease |

buffer の実装上限は 128 MiB、copy offset／size alignment は 1 です。Count と stride は丸めません。
texture buffer copy は offset 512 byte、row pitch 256 byte alignment を要求します。
array copy は各 layer の先頭も 512 byte alignment を満たす必要があります。
color format は RGBA8／BGRA8 Unorm・sRGB、R8／RG8 Unorm、R16／RG16／RGBA16 Float、RGB10A2 Unorm。
depth/stencil は attachment 用途のみ、sample count は 1 です。

Shader root signature は Resource Binding Tier 2 以上と SM 6.6 を要求します。
texture 128 slot、sampler 16 slot、buffer 64 slot を設けます。参照は 16 byte の slot／byte offset／count／reserved です。
DXIL の root は `b8, space0`、texture は `t0, space0`、sampler は `s0, space0`、
raw SRV／UAV buffer は `t0/u0, space1`。shader data の stride は Slang の natural layout、
root は constant-buffer layout を reflection から取得し、同じレイアウトだと仮定しません。
GPU へ渡す root と descriptor は command が保持し、以降の SetArguments や table 変更で書き換えません。
GPU 書き込み buffer は UAV を作成し、readonly buffer は SRV を使用します。
SM 6.6 の頂点番号に開始位置を加える場合は `LumyteVertexIndex(SV_VertexID)` を使います。
内部予約の `b9, space0` に直接描画の開始位置を渡し、間接描画では `t0, space2` から GPU 上の引数を読みます。
間接引数のレイアウトは変更せず、IndirectRead の同期にはこの vertex shader 読み取りも含めます。
`lumyteDrawInfo` は内部定数なのでアプリの root schema から除外します。
helper の texture sampling は単一 layer の Texture2D のみです。array／cube view は作成できますが、helper への binding は拒否します。

## PSO と Preview の分離

共通 API の shader program と draw state の分離は両 channel で使用できます。
既定では完全な native PSO を state／attachment format ごとに生成して cache します。
viewport、scissor、blend constant、stencil reference と resource の内容は cache key に含めません。

Preview で native の Partial Graphics Programs を使う場合は明示します。

```csharp
using var device = Direct3D12Device.Create(new()
{
    EnablePartialGraphicsPrograms = true,
    EnableDebugLayer = true,
});
Console.WriteLine(device.PartialGraphicsProgramsEnabled);
```

この指定は Preview SDK、Windows 開発者モード、state-object experiment、対応ドライバーを必要とします。
Device Factory に対して experiment を有効にし、`D3D12_FEATURE_PARTIAL_GRAPHICS_PROGRAMS` の Tier 1.0 以上を確認します。
Stable や非対応ドライバーへの自動 fallback はありません。通常の PSO を使用する場合は指定を false にします。

program 作成時に VS／PS を合わせた partial collection を生成し、draw 時に rasterizer／blend／depth／attachment 等を link します。
`PreferReuse` は `PREFER_MINIMAL_LINK`、`FullSpecialization` は `FULL_SPECIALIZATION` を executable state object に指定します。
background specialization は起動しません。通常 PSO 経路ではこの最適化 hint に対応する native 制御がなく、両値で同じ cache 方針です。
link 結果も program とともに保持して等価な state で再利用します。現在の環境ではドライバー制約により Preview の実行ができないため、
link コストと cache 比較は未測定です。初回 link 時間・native shader 再コンパイル回数・性能改善を保証しません。

- [Partial Graphics Programs の仕様](https://microsoft.github.io/DirectX-Specs/d3d/PartialGraphicsPrograms.html)
- [共通の program／draw state 契約](../../../docs/adr/graphics/GRAPHICS-0008-pipeline-programs-and-render-state.md)

## 提出・寿命

Upload は GPU read 用途、Readback は CopyDestination 専用です。buffer barrier は範囲を指定でき、
managed 側で範囲を検証した後、D3D12 の制約に合わせて全バッファへ広げ、Enhanced Barriers の access／sync として記録します。legacy resource state decay をアプリ側で追跡する必要はありません。
texture の layout、access、subresource は利用側が指定します。Undefined からの遷移は内容を破棄します。
同じ提出の list は一度の ExecuteCommandLists にまとめます。semaphore の待機は指定 stage を含む queue 全体を待ち、
binary signal の消費を native fence の値に対応付けます。未 signal の wait、二重 signal、同一提出の重複 semaphore は拒否します。

Map は GPU を待ちません。Readback は明示的な submission 完了後に読んでください。
WaitAsync は最初の未完了待機でID3D12Fence.SetEventOnCompletionを登録し、Windows eventのThreadPool登録待機から共有Taskを完了します。1 msタイマーやcallerごとのblocking workerは使用しません。キャンセルはそのcallerの待機のみを取り消し、native登録と他のcallerの待機を維持します。native登録は別のCOM参照とevent handleをsignalまで保持するため、全callerのキャンセルやsubmission.Disposeでもhandleを早期解放しません。Statusは従来どおり非blocking照会です。
Dispose は GPU 待機・依存 resource の生存走査を行いません。利用者が GPU 使用完了と並行操作の同期を保証し、
submission／command／pipeline／resource を device より先に解放してください。
提出後の signal 失敗では command を Faulted にし、再提出を禁止します。
device loss 後は `WaitForRetirementAsync` で native removal を確認してから解放します。

## HWND と画面表示

```csharp
using IGraphicsSurface surface = device.CreateSurface(hwnd);
using IGraphicsSwapchain swapchain = surface.CreateSwapchain(new()
{
    Width = 640,
    Height = 480,
    Format = TextureFormat.Bgra8Unorm,
});
```

window の作成、message loop、寿命はアプリが管理します。surface は HWND を破棄しません。
Fifo を使用でき、DXGI tearing 対応時に Immediate も使用できます。alpha は Auto／Opaque、format は
RGBA8／BGRA8 Unorm、RGBA16 Float、RGB10A2 Unorm に限定します。要求値の暗黙の変更はしません。
各 swapchain は一度に一つの frame lease を貸し出します。GPU 提出と present に渡す semaphore は利用側が明示します。
frame の texture は借用で、texture 単独の Dispose は拒否します。
WaitForReleaseAsync は未提示の画像では取得時の同期を、提示後は Present の後に同じキューへ発行したフェンスを確認します。
未完了のときはフェンスのイベント通知を待ちます。同じフェンスを待つ呼び出しは通知を共有し、キャンセルは呼び出し元の待機だけを終了します。
この通知はディスプレイの走査完了を示しません。描画コマンドの送信完了は IGraphicsSubmission.WaitAsync で別に確認します。
GPU 使用完了と release 待機の後に frame／view を破棄してから再取得・resize してください。
未提出 frame の破棄も可能です。HWND の失効、device removal、DXGI の失敗は例外として通知します。

## ビルドと検証

開発環境を有効化した native Windows PowerShell で実行します。
MSBuild hook が復元済み SDK を Fallout の Direct3D12Native target に渡し、CMake／Ninja／MSVC で DLL を生成します。
pack は現在の Windows SDK host RID のみを含みます。Linux は managed assembly のコンパイルのみで、device 生成・pack は非対応です。

```powershell
# GPU を起動しない検証。Preview でも同様に実行可能。
$env:LUMYTE_GRAPHICS_GPU_TESTS = '0'
dotnet run --project build -c Release -- --target Test --project tests/Graphics/Lumyte.Graphics.Direct3D12.Tests --agility-channel Stable
dotnet run --project build -c Release -- --target Test --project tests/Graphics/Lumyte.Graphics.Direct3D12.Tests --agility-channel Preview

# 対応環境でのみ有効化する GPU 検証。
$env:LUMYTE_GRAPHICS_GPU_TESTS = '1'
dotnet run --project build -c Release -- --target Test --project tests/Graphics/Lumyte.Graphics.Direct3D12.Tests --agility-channel Stable
# Preview の partial program テストは別途明示する。
$env:LUMYTE_D3D12_PARTIAL_TESTS = '1'
dotnet run --project build -c Release -- --target Test --project tests/Graphics/Lumyte.Graphics.Direct3D12.Tests --agility-channel Preview
```

GPU を使わないテストは DXIL container、helper の binding、natural／constant-buffer layout、オンライン／オフライン一致、
stage 間の schema 不整合を確認します。GPU テストは Vulkan と同じ Buffer／Texture／Sampler／ArgumentTable／Shader／Command／Pipeline／ShaderBinding／AdvancedCommand／Semaphore／RenderGraph exercise を使用します。
一般版 SDK 620 の window サンプルは実 GPU で三角形表示と連続 Present を確認済みです。両 channel のビルドと CPU テスト、およびこの表示確認と、
Stable の WARP（debug layer 有効）では共通 suite 全体も成功しました。Preview partial program は未実行です。

## シェーダー転送の検証

shader-dataのCopyFromはmapped uploadのSpanへ直接書き込み、参照を最終16-byte領域へ符号化します。
この経路はStable 620のWARP・native debug layerで、1／64／1024要素の一括転送、offset付き部分更新、
DXIL shaderの読み取りを確認しています。rawとValidationDeviceの両方を含むDebug／Releaseの結果は
[転送の検証記録](../../../docs/shader-transfer-validation.md#windows-direct3d-12-の追加検証2026-11-15)を参照してください。

## 任意のmanaged検証

このraw backendはValidationEnabledがfalseで、診断engine、nullable tracker、検証切替APIを持ちません。[Lumyte.Graphics.Validation](../Lumyte.Graphics.Validation/README.md)のValidationDevice(IGraphicDevice backend)で包み、すべての子資源をwrapperから生成してください。Debug／Releaseで同じ明示的な選択です。native backendはValidationプロジェクトを参照しません。Direct3D12のnative debug layerは独立した設定です。

raw側にはdriver API、host spanの範囲・overflow・mapping安全性、参照ABIと実際のwire容量・完了状態、root／program状態、artifact容量、およびnative失敗時の所有権に必要な検査を残します。選択table全体の有限descriptor／registration／remap生成も機能上必要であり、binding可能とGPU使用済みは同義ではありません。寿命・同期は利用者が管理します。

wrapperはbuffer、texture／view、sampler、table／GpuRef、shader／pipeline、command／encoder、queue／submission／semaphore、surface／swapchain／frameを同じdomainで扱います。backend固有factoryで作るsurfaceだけは、新規・同一backendのものをWrapSurfaceで借用します。rawの子資源や別domainは混在できません。raw参照やreflectionを使った迂回は診断対象外です。

検証層のqueue／presentationはnative前に照合し、成功後だけ状態を公開します。不透明なSubmit例外は部分発行の可能性があるため元例外と候補operandを保持してqueueを隔離し、健全queueの回復は公開しません。解放には明示的なbackend device-loss retirementが必要です。キャンセルは完了ではなく、frameのWaitForReleaseAsyncもsubmission完了ではありません。Windows D3D12のnative失敗時のfence owner保持は、この任意診断とは独立した必須の正しさです。

## Mesh / Task の任意経路

Mesh Shader Tier 1、SM 6.6 と Resource Binding Tier 2 を確認できるデバイスでのみ
MeshShader／TaskShader と各 limits を公開します。Task は AS に対応し、AS／MS／PS を含む
pipeline-state stream から native PSO を生成し、ID3D12GraphicsCommandList6.DispatchMesh を記録します。
Mesh program は通常の描画状態と root／descriptor ABI を共有しますが、通常 draw と mesh dispatch は混在させません。
同じ pass 内で SetPipeline により切り替えられ、index buffer は mesh dispatch から参照しません。
LineList／TriangleList のみ対応し、Point と strip restart は拒否します。

Mesh／Task の同期は Enhanced Barriers の vertex-shading scope（非 pixel shader を含む）へ保守的に対応付けます。
上限検査には D3D12 の 32-element output block 丸め、attribute row 上限、payload と出力の合計を含めます。
Mesh PSO は従来の Preview partial-program collection を使用せず、両 channel で完全な PSO を cache します。

この追加経路の Windows native build／GPU 実行は Linux 開発環境では未確認です。
portable admission test や shader compile の成功を native Mesh／Task 描画確認として数えないでください。

## ArgumentTableのdescriptor保持と診断

通常のshader helper bindingはArgumentTableごとに一つのdescriptor blockを保持する。同じtableの登録変更は対象slotを直接書き換え、blockの世代化、copy-on-write、GPU待機は行わない。Releaseは対象slotをnull descriptor（samplerは既定値）へ戻す。同一resource・範囲・accessの再登録ではdescriptor書込みも省く。bufferの内容だけを転送してもdescriptorは変えない。借用resourceの生存検査は各描画で続ける。

物理heapはdeviceのpage poolで共有する。各blockは256 resource／16 sampler、1pageは128 block（32,768 resource／2,048 sampler）。tableと、それを使用した各command bufferがblockの割当を保持する。記録済みcommandへ更新前のdescriptorを保存する保証はない。最後の参照解放後にblockをpoolへ戻す。command bufferはGPU完了後に破棄する既存の寿命契約に従う。pageはdeviceの最大使用量まで保持し、blockをtable間で再利用する。同じpageの連続bindingではSetDescriptorHeapsも省く。既存のshader ABIと論理slot上限は変えない。

GPUが使用するslotへの上書きの結果はDirect3D12へ委ねる。raw backendは競合検出や退避を行わない。`ValidationDevice`で包んだ場合は記録済み・実行中のtableへの既存登録の書込み／Release、および失効した登録参照の使用を`System.Diagnostics.Trace.TraceWarning`で通知し、更新や提出を続ける。詳細は[検証層](../Lumyte.Graphics.Validation/README.md#argumenttableの上書き警告)を参照する。native debug layerの有効化とは独立した機能である。

`LUMYTE_DIRECT3D12_GPU_TIMINGS`へJSONLの出力先を設定すると、その間に作成したcommand bufferの先頭と末尾へtimestampを記録する。queueのtimestamp frequencyでmsへ変換し、実際のsubmission完了後にreadbackして一度だけ出力する。値は`totalMilliseconds`、scopeは`whole-command-buffer`。GPU上のcopy・barrierも含み、CPU準備・記録・提出待ち・presentは含めない。`queueWaitMilliseconds`はネイティブ送信直前のQPCからGPU先頭timestampまでの時間を表す。`GetClockCalibration`でCPUとGPUの時計を対応づけ、`submittedTimestamp`、`gpuStartTimestamp`、`gpuEndTimestamp`をQPCの単位で記録する。先頭timestampはパイプラインの完了点なので、待ち時間にはドライバの送信や先頭マーカーまでの時間も含まれる。未設定時はquery heapとreadback領域を作らない。診断に伴う割当・readback・ファイル出力があるため、CPU時間は無効にした別実行で測る。

### GPU区間別の計測

`LUMYTE_DIRECT3D12_GPU_TIMINGS`に加えて`LUMYTE_DIRECT3D12_GPU_SCOPES=1`を指定すると、
render／compute pass、copy、barrierの切替位置へtimestampを記録します。
Graph encoderは明示labelがなければpass名を使い、raw encoderはdescriptorのLabelを使います。
Drawing2Dは走査線compute、strokeのmask／resolve、距離場packet参照、描画cache合成などを区別します。

JSONLの`sections`は`Name`、`StartMilliseconds`、`DurationMilliseconds`を持ちます。
同じcommand bufferの区間は重複せず、合計が`totalMilliseconds`と一致します。
実行完了後にまとめてreadbackし、区間ごとのCPU待機は追加しません。
計測上限はcommand bufferごとに16,384点です。上限後は新しい区分を省略して
`droppedSections`を増加させるため、内訳の分析ではこの値が0であることを確認してください。

細分化したtimestampはGPUの重なりやスケジューリングへ影響する場合があります。
区間計測を無効にした別実行も保存して比較してください。`between-passes`とbarrierの値だけから
stallの原因やshader命令時間を断定せず、必要ならPIX／Nsightと組み合わせます。
区間計測だけを指定して出力先を設定しない場合は、query heapや区間リストを作りません。

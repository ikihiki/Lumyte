# Lumyte.Graphics.Vulkan

[Silk.NET.Vulkan](https://www.nuget.org/packages/Silk.NET.Vulkan/2.23.0) 2.23.0 を使用し、Vulkan instance と logical device を生成します。対象は .NET 10 です。OS に Vulkan loader と対応ドライバーが必要です。

## 生成と所有権

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;

using VulkanDevice owner = VulkanDevice.Create(physicalDeviceIndex: 0);
IGraphicDevice device = owner;
Console.WriteLine(device.Caps.MaxBufferSize);
```

`VulkanDevice.Create(uint physicalDeviceIndex = 0)` は同期 API です。Vulkan 1.3 instance を生成し、列挙した physical device から指定 index の一つを選びます。graphics と compute の両方を扱える queue family から一つの queue を持つ logical device を作ります。surface と validation layer は生成・有効化しません。`VK_EXT_mesh_shader` が利用可能なら Mesh と任意の Task feature を有効化します。複数 adapter の自動 fallback は行いません。

Vulkan 1.3と `maintenance4`・`dynamicRendering`・`synchronization2` を必須とし、device生成時に有効化します。`maxBufferSize` を実際の property から取得するためで、古いドライバーで推測値を返しません。adapter がない、必要なVulkan 1.3機能に対応しない、必要な queue がない場合は `NotSupportedException`、存在しない index は `ArgumentOutOfRangeException`、Vulkan の失敗 result は `InvalidOperationException` になります。native loader のロード失敗は binding の例外に従います。失敗時は生成済みの device／instance と binding を解放します。

所有者の `Dispose()` は logical device、instance、binding を解放します。再度の呼び出しは何もしません。生成・解放の並行呼び出しはサポートしません。`Caps` は非所有の保存済み情報なので解放後も読み取れます。

## 画面提示とフレームの同期

デスクトップ UI では `LUMYTE_UI_GRAPHICS_BACKEND=Vulkan` を設定します。独自のホストでは `VulkanDeviceDesc.EnablePresentation` を有効にし、`InstanceExtensions` に Win32 用の `VK_KHR_win32_surface` または X11 用の `VK_KHR_xlib_surface` を指定します。デバイス作成後に `CreateWin32Surface(hInstance, hwnd)` または `CreateXlibSurface(display, window)` で接続します。ウィンドウと表示接続はサーフェスを破棄するまで保持します。

画面提示を有効にして作成したデバイスでは `SupportsFrameOverlap` と `SupportsOrderedPresentation` が有効です。独立した資源で次のフレームを準備し、取得後の描画とその結果を読む合成を同一キューに続けて送信できます。書き込みから読み取りへのバリアは呼び出し側で記録し、両方の送信が完了するまで資源を保持します。ワーカーからの送信と画面提示はデバイス内でキューへのアクセスを直列化します。

`WaitForReleaseAsync` は取得と提示のフェンスを確認し、未完了のときだけ GPU 送信の完了処理とは別のワーカーでネイティブのフェンスを待ちます。キャンセル後も待機は再利用できます。フレームの破棄と次の取得に先立ち、送信処理の完了と画像の返却を両方確認してください。

## Caps の対応

physical device の properties と features を生成時に取得し、有効にした機能と実際の上限を保存します。

| 共通の値 | Vulkan の取得元 |
| --- | --- |
| MaxBufferSize | VkPhysicalDeviceVulkan13Properties.maxBufferSize |
| MaxStorageBufferBindingSize | maxStorageBufferRange |
| MaxTextureDimension2D | maxImageDimension2D |
| MaxColorAttachments | min(maxColorAttachments, 8)：backend の実効上限 |
| MaxSampledTexturesPerStage | maxPerStageDescriptorSampledImages |
| MaxSamplersPerStage | maxPerStageDescriptorSamplers |
| MaxUniformBuffersPerStage | maxPerStageDescriptorUniformBuffers |
| MaxStorageBuffersPerStage | maxPerStageDescriptorStorageBuffers |
| MaxComputeInvocationsPerWorkgroup | maxComputeWorkGroupInvocations |
| StorageBufferOffsetAlignment | minStorageBufferOffsetAlignment |

`VkBufferCopy` の offset と size は byte 単位で、copy offset／size alignment は `1` を返します。image copy の row も一律の追加 byte alignment はないため `1` です。image の texel block、aspect、queue family による追加制約は別途検証が必要です。`optimalBufferCopyOffsetAlignment`／`optimalBufferCopyRowPitchAlignment` は性能上の推奨値なので、必須 alignment として返しません。

`IndirectDraw` は基本機能として返します。`SamplerAnisotropy`／`DepthBiasClamp` が対応していれば device で有効にし、それぞれ `AnisotropicFiltering`／`DepthBiasClamp` を返します。`MeshShader`／`TaskShader` は `VK_EXT_mesh_shader` の対応 feature と記録 entry point を実際に有効化した場合だけ返します。非対応時の制限は null です。

このプロジェクトはデバイス生成・解放、Caps 取得と型付き buffer を扱います。[共通契約](../Lumyte.Graphics.Abstractions/README.md) と [native サンプル](../../../docs/features/graphics/native.md) を参照してください。

## Buffer

生成済みの `IGraphicDevice` から `CreateBuffer<T>(BufferDesc<T>)` と `GetBufferLayout<T>()` を使用します。Count と SizeInBytes は指定した raw storage のサイズを保ち、alignment のために補正しません。数値型・enum・unmanaged struct は sizeof(T) の stride で格納します。shader target の layout 互換性は別途検証が必要です。

CPU access は `MemoryPreference.Upload` の MapAsync → CopyFrom → Unmap、`Readback` の MapAsync → CopyTo → Unmap で明示します。Automatic は map できません。CopyFrom／CopyTo では map、待機、GPU copy、submit を行いません。GPU copyと同期はcommand bufferへ明示的に記録します。

CPU-mapped buffer は managed byte span で扱える int.MaxValue byte までに制限します。mapping pending 中の再 map・Unmap・Dispose は拒否します。API内部では並列操作を同期しません。bufferとdeviceの解放順、GPU完了とCPU accessの同期は利用者が管理します。親子resource数による解放拒否は行いません。CPU spanの範囲、mapping状態、解放済みinstanceの局所的な検査は維持します。

buffer usage は TransferSrcBit、TransferDstBit、StorageBufferBit、IndexBufferBit に対応付けます。Automatic は DEVICE_LOCAL、Upload／Readback は HOST_VISIBLE | HOST_COHERENT の memory type を選びます。指定 usage の VkMemoryRequirements と条件を満たす type がなければ NotSupportedException になります。

VkBuffer の size は正確な論理 SizeInBytes とし、内部の VkDeviceMemory は VkMemoryRequirements.Size に従って確保します。MapMemory／UnmapMemory で CPU access を切り替え、CopyFrom／CopyTo は pointer 上の CPU span をコピーします。HOST_COHERENT を必須にしているため、CPU copy の中に flush／invalidate を挿入しません。Vulkan の MapMemory は GPU の完了待機を行わないので、利用者が同期を保証してください。

Buffer Device Address、GPU address の公開・登録、shader binding はこの buffer API に含めません。

## TextureとView

生成済みの `IGraphicDevice.CreateTexture(TextureDesc)` から2D imageを確保します。RGBA8／BGRA8のUnorm／sRGB、単一sample、mip／array layer、CopySource／CopyDestination／Sampled／RenderAttachmentを扱います。属性は変更・丸め・暗黙変換しません。capsのMaxTextureDimension2DとMaxTextureArrayLayersを照合し、mip数とusageを検証します。

CreateViewはD2・D2Array・Cube・CubeArrayのsubresourceを選択し、Infoで解決済みのcountを返します。Viewはsourceへの参照を持ちますが、live view／child数の追跡は行いません。利用者がGPU使用の完了を保証し、View、Texture、Deviceの順に解放してください。textureへ自動upload／readbackやGPU待機は追加していません。

Silk.NET.Vulkanでoptimal tilingのVkImageとdevice-local VkDeviceMemoryを確保し、VkImageViewでcolor aspectの範囲を選びます。GetPhysicalDeviceImageFormatPropertiesでformat・usage・寸法・mip・layerとsample count 1を照合し、不対応はNotSupportedExceptionです。native allocation失敗時はimageとmemoryをcleanupします。初期layoutはUndefinedで、barrierを挿入しません。

squareかつ6 layer以上のimageにはCubeCompatibleを指定します。imageCubeArrayはphysical deviceで対応していればlogical deviceで有効化し、不対応deviceのCubeArray viewはNotSupportedExceptionです。view、image、memoryの順に解放し、GPU完了は利用者が保証します。

DescとView範囲の検証は、このbackend assembly内のinternalなTextureValidationで行います。Abstractionsの内部型へのアクセスやInternalsVisibleToは使いません。

resource APIは並列実行の安全性を保証しません。内部lockやアトミックな所有カウンターは設けず、backendの実行制約と、生成・CPUコピー・map／unmap・解放の競合に必要な同期を利用者が管理します。GPUでの使用中判定や依存resourceの生存走査は行いません。

## Sampler

CreateSamplerは具象backendのIGraphicsSamplerを返し、Descを変更せずにsampling stateを確保します。enum、有限で非負のLOD、min <= max、正のanisotropyとlinear filter条件をbackend内のSamplerValidationで検証します。caps超過はNotSupportedExceptionで、暗黙補正しません。

Silk.NET.VulkanのvkCreateSampler／vkDestroySamplerを使用し、normalized coordinates、LOD bias 0のVkSamplerを確保します。SamplerAnisotropyはdeviceで有効化した機能だけを利用し、上限はphysical MaxSamplerAnisotropyの整数部分と16の小さい方、非対応時は1です。anisotropy > 1の場合だけAnisotropyEnableを有効にし、Compare未指定ならCompareEnable=falseです。生成失敗はResultに応じた例外で返します。

samplerはtexture／Viewを所有しません。Disposeは一度だけnative資源を解放し、利用者がsamplerをdeviceより先に解放します。子resource数による解放拒否は行いません。CPU／GPUの利用・解放に必要な同期は利用者の責務です。内部lock、InternalsVisibleTo、sampler cacheは設けません。

## Argument Table

CreateArgumentTableはbackendのIArgumentTableを返し、texture view・sampler・bufferを種類別のDictionaryへ疎に登録します。capacityは論理slotの上限で、巨大な事前確保やshaderのbinding数を意味しません。別tableの同じslotと、種類ごとの同じslotは独立します。Labelは診断用の指定です。

各登録instanceがidentityを持ち、`GpuReference<T>` は同じ登録の型・Count・byte offset／sizeを保持します。GetElementは登録rangeに対するoffsetをchecked計算し、内部Resolveは登録されたresourceとrangeを返します。登録の世代・失効検出は行いません。公開APIへnative handleや整数IDを出しません。

登録resourceは同じdeviceの具象型に限定します。textureはSampled view、bufferはShaderRead／ShaderWrite用途を検証します。登録、派生IGpuRef、記録済みcommandが使用するresourceの寿命は利用者が管理します。置換・Release・table Dispose後の古い参照は使用しないでください。tableは登録resourceをDisposeせず、登録の保持カウンターや失効検出の走査も行いません。同期は利用者の責務で、lock・アトミックカウンター・InternalsVisibleToを使いません。

登録はVkDescriptorSetを確保・更新せず、backendのresource instanceと選択byte rangeを保持します。descriptor set／descriptor indexingやbuffer device addressへの接続はshader／commandの設計で扱います。現在のdeviceでbuffer device addressを有効化したことを意味せず、有限bindingへの変換方式を共通APIから強制しません。

## シェーダーモジュール

共通 API は `IGraphicDevice.CreateShader(ShaderArtifact)` と `IGraphicsShader` です。`Caps.ShaderTarget` は `SpirV`。Slang の SPIR-V を Silk.NET.Vulkan の `vkCreateShaderModule` に渡し、失敗した Result を例外にします。`Dispose()` は `vkDestroyShaderModule` を呼びます。entry／stage と pipeline の互換性は pipeline 作成時に検証します。

artifactのopaque binaryからbackendのtarget codeとmetadataを取得します。同じoffline binaryを全backendへ渡せます。必要targetを含まないonline binaryは`NotSupportedException`で拒否します。shaderと、それを使用するpipeline・commandの生存期間は利用者が管理し、deviceより先に解放します。shader 解放で GPU 完了待機や暗黙の同期は行いません。artifact は GPU module を所有せず、reflection も native API に直接渡しません。pipelineとshader実行命令は別のAPIで扱います。

## CommandBuffer

Vulkan 1.3のdynamic renderingとsynchronization2を必要機能として実装します。古いrender passやlegacy barrierへのfallbackは設けません。one-shot command bufferごとにtransient command poolとprimary VkCommandBufferを確保し、BeginCommandBufferからEndCommandBufferまで記録します。render passはCmdBeginRendering／CmdEndRenderingを使用し、compute scopeは共通APIの記録範囲として検証します。

barrierはMemoryBarrier2／BufferMemoryBarrier2／ImageMemoryBarrier2をCmdPipelineBarrier2へ渡します。stage・access、image layout、選択subresourceを明示的に変換し、queue familyは同一queueなのでIgnoredです。CopyBuffer・CopyImage・CopyBufferToImage・CopyImageToBufferを使用します。非圧縮colorのtexel sizeは4 byteで、GetTextureCopyLayoutはoffset alignmentとrow alignmentに4を返します。Capsのrow alignment 1に加え、formatのtexel block制約を反映した値です。nativeのBufferRowLengthは指定row byte数を4で割った値、BufferImageHeightはRowsPerImageです。

Submitは専用VkFenceを確保してQueueSubmitし、Statusはそのfenceを非blockingに確認します。WaitAsyncはデバイスごとに一つの専用workerがvkWaitForFences（無期限待機）で得た結果を共有し、1 msタイマーやThreadPool workerのblockingを使用しません。workerは最初のSubmitで起動し、待機の呼出順ではなくSubmit順にfenceを待ちます。callerのキャンセルはそのcallerだけを取り消し、native待機・他のcaller・fenceの寿命は維持します。commandの完了状態は従来どおりStatus／WaitAsyncで明示的に確認します。GPU全体のidle待機、CPUデータのreadback、resourceの自動解放を挿入しません。提出失敗時のout-of-memoryは未提出として扱い、device lossはFaultedにして再提出を拒否します。fenceとcommand poolはGPU使用終了後に明示的にDisposeします。

共通API、one-shot状態遷移、pass順序、明示的なupload／readbackの手順は [GRAPHICS-0007](../../../docs/adr/graphics/GRAPHICS-0007-command-buffers-and-submission.md) を参照してください。command、submissionとdeviceの解放順は利用者が管理します。記録したresourceの解放、map／unmapとGPUアクセスの同期は利用者の責任です。submissionのnative完了通知とfence解放には内部lockを使用しますが、resourceの並列操作を自動同期したり、GPU完了を暗黙に待機したりはしません。

## Pipeline

graphics programはshaderの組・topology分類・compile optionを保持し、draw時に描画状態とpassの実attachment formatからnative pipelineを解決します。完全なnative PSOを生成するため、program内でvariantをcacheし、等価なkeyの再利用で生成を繰り返しません。keyにviewport／scissor／blend constant／stencil reference、texture instance、clear値は含めません。variantはprogram Disposeまで保持します。

カラー attachment／render state の上限は `Caps.MaxColorAttachments = min(physical maxColorAttachments, 8)` です。9 個以上は公開の `BeginRenderPass`／`SetRenderState` で native 記録前に拒否します。8 未満の device 上限を引き上げることも、上限超過への fallback も行いません。ValidationDevice は同じ Caps を公開し、attachment 数を unwrap 前に検査します。

render state key は固定 15 個の uint lane と事前計算した BCL `HashCode` を持つ unmanaged 値です。bool・enum・mask を範囲検査付きで詰め、bias constant／float bit は全幅で保持します。未使用 target lane はゼロ、比較は lane 単位で行い、struct padding や hash 単独を identity にしません。target／format の順序と個数、depth format の有無、texture／sampler descriptor 数を区別します。無効化された blend／depth／stencil の指定値も区別し、有限 float の signed zero を維持します。完全な descriptor snapshot と native variant の所有期間は変えません。将来 enum や attachment 上限を増やす場合は encoding・guard・テストを一緒に更新してください。

compute programは作成時にnative pipelineを生成します。programのshader参照とnative variantを保持します。program・shader・commandの有効期間と解放順は利用者が管理し、保持カウンターによる解放拒否やSubmit時の生存再走査は行いません。並列呼び出しの保証、lock、atomic counter、Slang sourceの再compileは追加しません。

reflectionでstage・location・型、vertex pulling入力、workgroup各軸と積を検証します。root-dataとresource helperのABIをartifactから検証し、通常のresource globalを直接受け取るprogramは拒否します。single-sample color/depth/stencil、direct/indexed/indirect draw、direct/indirect compute dispatchを提供します。MSAA・resolve・multi-draw・count bufferは別の拡張です。

Vulkanはdynamic rendering対応のGraphicsPipelineCreateInfoとroot uniformとnative descriptor arrayのPipelineLayoutを使用します。attachment formatはPipelineRenderingCreateInfo、topology・blend・coverageは完全なnative pipelineへ固定します。viewport・scissor・blend constants・stencil referenceはdynamic stateです。WebGPUと同じ画面座標へ揃えるためviewportのheightを負にし、front faceを対応させます。per-attachment blendに必要なIndependentBlendもdevice生成時に必須として有効化し、fallbackは設けません。

CreateGraphicsPipelines／CreateComputePipelinesが失敗したときは、返された部分的なnative objectを回収してcacheへ登録しません。sample mask 0も正確に渡します。optimization hintは保持しますが、partial graphics programをこの実装では使用せず、両hintともdriverの通常のpipeline生成へ渡します。

これらの完全なnative pipelineはcacheが必要な生成単位です。dynamic stateはcommandを記録するだけで、一時state objectを生成しません。そのため今回新たに比較対象となる軽量なstate objectはありません。partial programや独立した軽量objectを導入する際は、毎draw生成・状態変更時生成・cacheのCPU時間と保持memoryを同条件で比較し、結果をこのREADMEへ記録します。今回の実装で性能計測済みとは扱いません。

共通契約は [GRAPHICS-0008](../../../docs/adr/graphics/GRAPHICS-0008-pipeline-programs-and-render-state.md)、共通画素検証は [PipelineExercise](../../../samples/Lumyte.Graphics.Shared/PipelineExercise.cs) を参照してください。

### Graphics PSO cacheの無効化

`VulkanDevice.Create(cacheGraphicsPipelines: false)` で、状態が同じdrawでも毎回 `vkCreateGraphicsPipelines` を呼ぶ比較用経路を選べます。既定値は `true` です。これはライブラリのvariant再利用を無効にする設定で、driver内部のcacheを無効にするものではありません。`VkPipelineCache` はどちらの経路も渡していません。

生成したPSOは記録済みcommandやGPUが参照するため、draw直後には破棄せずprogramの `Dispose` まで保持します。利用者はGPU完了後にprogramを解放してください。無効時はdraw数に比例してnative PSOの保持数と生成費用が増えます。compute pipelineはprogram生成時の一個を使う契約を維持します。

共通APIの同じ画素検証をcache有効・無効の両方で既存CIへ流します。これは描画の正しさの比較で、実GPUの性能比較結果を示すものではありません。

### PSO生成費用の比較方法

`dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/native.md#workflow vulkan pipeline-benchmark` で共通APIの同一workloadを比較します。各試行は独立したdeviceとprogramを生成し、8×8の単一attachmentに初回drawと同じ状態の200 drawを記録します。8 roundで有効・無効の順を交互に入れ替え、最初の2 roundをwarmupとして除外します。

測定項目は初回drawのCPU時間、200 draw記録のCPU時間、submitから完了までのwall-clock時間、GPU完了後のprogram破棄時間です。device／shader／resource作成と状態設定は測定対象に含めません。完了時間はGPU timestampではなくCPU schedulingを含みます。PSO cache無効時のnative保持数は201個、有効時は1個です。毎drawで状態を再設定する費用や異なるstate variantのworkloadはこの測定に含めません。

既存Linux x64 CIのlavapipeで測定し、raw JSONLをtest-results artifactに保存します。software VulkanのCPU費用を比較するための結果であり、hardware GPUや実シーンのFPSへ一般化しません。median・最小・最大を報告し、速度比は200 draw記録のmedianから計算します。

## Shader dataと構造体引数

[ADR-GRAPHICS-0009](../../../docs/adr/graphics/GRAPHICS-0009-shader-argument-binding.md)に従い、AutomaticでGPU storage、Uploadでstagingを作ります。map済みstagingのCopyFromが値をpackし、利用者がcommandのCopyBufferとbarrierを明示します。shader dataへのraw byte aliasとShaderWriteは提供しません。

GPU storageはshader data作成時に確保します。stagingへ値を書き込む時に参照先の既存GPU buffer device addressを解決し、明示copyでGPUへ転送します。先にbufferを確保・登録できるため循環参照をpackできます。draw／dispatchは転送済みCPU metadataから依存を収集し、shader dataを再転送しません。

Upload stagingは明示mapでCPU書き込みを行い、Automatic storageへVkCmdCopyBufferで転送します。shader dataのbarrierは同じallocationのbyte rangeへVkBufferMemoryBarrier2を記録します。root値だけはcommand所有のhost-visible coherent backingで渡します。stagingとGPU storageの有効期間・copy前後の依存は利用者が管理します。

SPIR-Vだけを含むonline artifactも、このbackendの型schemaとhelper ABIが揃っていれば使用できます。WGSL targetがないことだけを理由に拒否しません。

## 構造体引数とnative参照

Vulkan 1.2のBufferDeviceAddress、RuntimeDescriptorArray、DescriptorBindingPartiallyBound、ShaderSampledImageArrayNonUniformIndexingとShaderInt64を有効化します。shader用途のraw bufferはShaderDeviceAddress usageとDeviceAddress allocation flagを持ちます。buffer helperは64-bit addressを直接参照し、portableな有限binding用のremapやswitchを使いません。

textureとsamplerは種類別の論理slotをnative descriptor array indexとして使用します。到達slotの最大値に対応したarray layoutとroot uniformを使い、PSOをcacheします。物理arrayの上限を超えるslotは拒否します。drawごとにdescriptorを設定しますが、shader data bytesは確保済みGPU bufferのまま使います。commandはroot backingとdescriptor poolを保持し、Submit時の登録identity・staging revisionの再検証は行いません。参照の有効期間と、copy記録後からGPU完了までのstaging内容の維持は利用者が保証します。

Slang側は`#include "lumyte.slang"`と、`GpuBufferRef<T>`／`GpuRWBufferRef<T>`／GpuTextureRef／GpuSamplerRefを使います。Load／StoreとLumyteSampleGradが対応helperです。最初のsampling helperはfilterableな2D float textureと非comparison samplerを扱い、利用者はschemaの用途に合う参照を渡します。source generatorの導入は[Generators](../Lumyte.Graphics.Generators/README.md)を参照してください。compile時の型schema・buffer参照先型・helper ABI versionはopaque artifactに格納します。

shader dataのstrideと配置はC# unmanaged structのTransferSizeと実際のfield offsetが正本です。pointee reflectionはDebug照合と参照access kindにのみ使用し、数値を再配置しません。physical addressからのshader load/storeはscalar wordsを使い、float3のalignment補正を必要としません。root uniformはuint4 wire lanesをinterpretし、allocation/binding capacityだけを16-byteへ切り上げます。C# wire sizeとoffsetは変更しません。

共有の型配置・参照追跡処理は [Lumyte.Graphics.Shared](../Lumyte.Graphics.Shared/README.md) ライブラリを参照します。バックエンド実装用の契約は Graphics.Abstractions にあり、ソースのリンクコンパイルは使用しません。native完了workerからのloss通知を安全に配送するための内部bridgeと回帰テストに限りInternalsVisibleToを使用します。

## Depth／Stencil、Indexed／Indirect実行

`RenderPassDesc.DepthStencilAttachment`へ単一mip・単一layerのD2 viewを指定します。colorは省略でき、depth-only passではfragment shaderのないprogramを使えます。depth/stencilのload/storeは独立で、利用者が`DepthStencilAttachment`へのbarrierを記録します。Depth32Floatはdepthのみ、Depth24Stencil8はdepthと8bit stencilです。今回のdepth textureはRenderAttachment用途に限定し、sampling/copyは生成時に拒否します。

`SetIndexBuffer`はushort／uintのsliceを受け取り、`DrawIndexed`のfirstIndexはsliceからの相対offsetです。stripは`StripIndexFormat`を一致させ、最大index値でprimitive restartします。indexの値はCPUで走査しません。

`DrawIndirect`／`DrawIndexedIndirect`／`DispatchIndirect`はそれぞれ16／20／12byteの1要素sliceをGPU命令として実行します。Indirect usage、4byte alignment、device、記録時の非mapped条件を検査します。Submit時に命令bufferの寿命やmappingを再走査せず、利用者が有効期間を保証します。命令内容はCPUで読み出さず、portable drawのFirstInstance=0、index範囲、workgroup limitsは利用者が守ります。GPU生成後の`ShaderWrite`から`IndirectRead`へのbarrier、転送とsubmitも利用者が明示します。命令bufferの参照とshader root引数は独立で、引数からの資源収集はdirect実行と同じです。

`VkImage`ではD32_SFLOAT／D24_UNORM_S8_UINTとDepthStencilAttachment usageを使い、image/view/barrierのaspectにdepthと必要なstencilを設定します。D24_UNORM_S8_UINTの対応はimage format propertiesで検証し、不対応なら生成を拒否します。dynamic renderingのdepth/stencil attachment、pipelineのdepth/stencil state・format、CmdBindIndexBuffer／CmdDrawIndexed／CmdDrawIndirect／CmdDrawIndexedIndirect／CmdDispatchIndirectを使用します。depth formatはキャッシュキーへ含め、キャッシュ無効時も同じ状態から生成します。IndexInput、DrawIndirect、DepthStencilをvertex input、draw indirect、early/late fragment testsへ変換し、対応するaccessをsynchronization2 barrierへ渡します。

Slangの`SV_VertexID`はSPIR-VでVertexIndexからBaseVertexを引きます。vertex pullingでbaseVertex適用後のindexを使う場合は`SV_VulkanVertexID`を指定します。firstInstance適用後は`SV_VulkanInstanceID`です。これらのSlang semanticはWGSL targetでも対応します。SV_VertexID等が要求するDrawParameters capabilityのため、deviceではVulkan 1.1のshaderDrawParametersを検証・有効化します。

## 追加カラー形式

`R8Unorm`, `Rg8Unorm`, `R16Float`, `Rg16Float`, `Rgba16Float`, `Rgb10A2Unorm`をサンプリング・カラーattachment・コピーへ対応付けます。コピーは形式ごとのtexelサイズを使い、オフセットは4 byteとtexelサイズの両方に整列させます。

ネイティブの形式とusage対応を生成時に問い合わせ、非対応は拒否します。

## Surface・Swapchain・Present

Device生成とSurface生成は別々です。platformのinstance extensionは生成時に指定しておきます。

```csharp
using var device = VulkanDevice.Create(new VulkanDeviceDesc
{
    EnablePresentation = true,
    InstanceExtensions = platformInstanceExtensions,
});
using var surface = device.CreateSurface(createSurface);
```

`Create`はSurfaceを作成せず、callbackも受け取りません。`CreateSurface`へ`Func<Instance, SurfaceKHR>`を渡します。
callbackは渡されたinstanceに属する新しいnative surfaceを作成し、返却時にその所有権をGraphicsへ移します。実ウインドウのハンドル取得やplatform別のsurface生成は別PRの連携側が担当します。
追加targetは`device.CreateSurface(createSurface)`へ渡します。同じinstanceで有効化済みのplatform extensionと、既存general queueによるpresent対応が必要です。
`Create()`のheadless経路にはWSI拡張を要求しません。

提示経路ではVK_KHR_surface、VK_KHR_get_surface_capabilities2、VK_EXT_surface_maintenance1、VK_KHR_swapchain、VK_EXT_swapchain_maintenance1とswapchainMaintenance1 featureを要求します。
Device生成時にはgraphics／compute queue familyを選び、Surface生成時にそのqueueのpresent対応を確認します。非対応ならNotSupportedExceptionです。別queue familyへのownership transferやadapterの再選択は行いません。
形式はsurfaceが返すnonlinear-sRGB color spaceの組み合わせを公開します。HDR color spaceの選択は別の契約です。
画像数はnative limits内でバックエンドが選び、複数frameの取得を共通の単一frame制約で制限しません。

`device.CreateSemaphore()`はnativeの未signal binary VkSemaphoreを生成します。
取得はtimeout 0のAcquireNextImageです。`AcquireNextFrameAsync(signalSemaphore)`に利用側が渡したsemaphoreだけをsignalします。
nullならsemaphoreは使わずacquire fenceだけを使用し、利用側がFrame.WaitForReleaseAsyncで取得完了を待ってから画像を使用します。
`Queue.Submit(QueueSubmitDesc)`のWaitSemaphoresとstageをVkSubmitInfoのwait／pWaitDstStageMaskへ、SignalSemaphoresをsignalへ直接渡します。
`frame.Present(waitSemaphores)`は指定されたwaitだけをQueuePresentKHRへ渡します。取得waitや描画完了signalを自動追加しません。
Present layoutへのbarrier、semaphoreを再signalしてよい時点、frame／semaphoreの保持と待機は利用側が管理します。
提示に使用したsemaphoreの再利用にはGPUのsubmission fenceだけでなく、present fenceによる提示処理の終了を確認します。
empty commandのwait／signal-only SubmitもVkQueueSubmitへ発行でき、CPUでGPU完了を待たず依存する提出を連続して行えます。
acquire fenceとswapchain maintenance1のpresent fenceは`WaitForReleaseAsync`で取得・提示完了を明示的に待つために使います。
FrameはGPU submissionを追跡しないため、利用者が`submission.WaitAsync()`等でGPU使用の完了を別途確認します。Disposeは完了を照会せず、DeviceWaitIdle／QueueWaitIdleや自動submitも行いません。
semaphoreのsignal／wait履歴や使用中状態は保持せず、指定されたnative handleとstageをそのまま変換して渡します。再利用と解放時点は利用者が保証します。
未提示の画像はGPU使用完了後にReleaseSwapchainImagesEXTで返却します。
利用者が古いswapchainのleaseを解放してから再構成します。作成失敗でoldSwapchainがretireされた場合は取得結果をOutdatedとして再構成を要求します。

Native WSIはビルドとハンドル受け取り口の検証を行い、実ウインドウの提示検証はハンドル取得を実装する後続PRで行います。

## 複数ウインドウ

`device.CreateSurfaces(IReadOnlyList<Func<Instance, SurfaceKHR>> factories)`で複数targetを生成済みDeviceへ接続します。
空リストとnull callbackは呼び出し前に拒否します。各callbackは同じVkInstanceに属する新しいSurfaceKHRを返してください。既存handleの再登録は禁止です。
各Surfaceについて選択済みphysical deviceとgeneral queueのpresent互換性を確認し、非対応ならNotSupportedExceptionです。
結果は入力順です。途中で失敗すると今回生成したSurfaceだけを解放し、Deviceと既存Surfaceは保持します。
`device.CreateSurface(callback)`で単独追加も可能です。必要なplatform extensionは`VulkanDeviceDesc.InstanceExtensions`へ生成時に指定します。

Swapchain、image acquire／present fence、借用画像の寿命、Outdatedとresizeはtargetごとに管理し、他targetのFrameが生きていても独立して操作できます。
各Presentは別々に呼び、利用側がbinary semaphoreのsignal／waitを一回ずつ割り当てます。複数targetを一つのSubmitへまとめる場合は必要なwait／signalをすべて明示します。
一つのSurfaceを閉じても共有Deviceと他のSurfaceは残り、DeviceWaitIdle／QueueWaitIdleを挿入しません。

実行時検証の共通方針は[GRAPHICS-0014](../../../docs/adr/graphics/GRAPHICS-0014-caller-managed-resource-validation.md)を参照してください。resourceの保持数、commandからの依存resource走査、subresourceの状態表は検証目的で維持しません。binding生成とshader dataの明示copyに必要な参照収集・metadata伝播は行います。

## デバイスロスト

submissionのnative待機中はfenceを保持し、Statusが先に完了を観測してDisposeされてもnative待機のreturn後に解放します。Device.Disposeは未完了fenceがあれば拒否し、完了済みfenceのhost側待機retirementとworker終了を確認してからnative deviceを解放します。GPU仕事を暗黙に完了まで待つ経路は追加しません。native待機からのDeviceLost通知は状態を即座に記録し、subscriberの実行をThreadPoolへ配送してworker自身へのjoinを防ぎます。

VK_ERROR_DEVICE_LOSTをdevice・子資源・submission・presentationから共通状態へ接続します。Pending submissionはFailed、commandはFaultedとなり、WaitAsyncはGraphicsDeviceLostExceptionを返します。loss後のWaitForRetirementAsyncは明示的にvkDeviceWaitIdleを呼び、Success／ErrorDeviceLostを破棄安全性の確認として扱います。Engineがその後に子資源とdeviceを明示的にDisposeします。backendの子資源操作とDisposeはdevice状態を検証しません。

Status／Lossは診断と上位の制御に使い、backend APIの操作可否を検証しません。loss後はEngineがGPU jobとmappedアクセスを停止してください。新deviceへの生成物の読み替えは行いません。Native並列アクセスの同期は利用側の責任です。

## 任意のmanaged検証

このraw backendはValidationEnabledがfalseで、診断engine、nullable tracker、検証切替APIを持ちません。[Lumyte.Graphics.Validation](../Lumyte.Graphics.Validation/README.md)のValidationDevice(IGraphicDevice backend)で包み、すべての子資源をwrapperから生成してください。Debug／Releaseで同じ明示的な選択です。native backendはValidationプロジェクトを参照しません。Direct3D12のnative debug layerは独立した設定です。

raw側にはdriver API、host spanの範囲・overflow・mapping安全性、参照ABIと実際のwire容量・完了状態、root／program状態、artifact容量、およびnative失敗時の所有権に必要な検査を残します。選択table全体の有限descriptor／registration／remap生成も機能上必要であり、binding可能とGPU使用済みは同義ではありません。寿命・同期は利用者が管理します。

wrapperはbuffer、texture／view、sampler、table／GpuRef、shader／pipeline、command／encoder、queue／submission／semaphore、surface／swapchain／frameを同じdomainで扱います。backend固有factoryで作るsurfaceだけは、新規・同一backendのものをWrapSurfaceで借用します。rawの子資源や別domainは混在できません。raw参照やreflectionを使った迂回は診断対象外です。

検証層のqueue／presentationはnative前に照合し、成功後だけ状態を公開します。不透明なSubmit例外は部分発行の可能性があるため元例外と候補operandを保持してqueueを隔離し、健全queueの回復は公開しません。解放には明示的なbackend device-loss retirementが必要です。キャンセルは完了ではなく、frameのWaitForReleaseAsyncもsubmission完了ではありません。Windows D3D12のnative失敗時のfence owner保持は、この任意診断とは独立した必須の正しさです。

## Descriptor Set の共有と寿命

Device 内の allocator が descriptor 数ごとに最大 32 Set の pool page を共有します。
完全に空になった page は即時破棄し、idle cache は保持しません。
allocation/free は allocator 内で同期し、pool 枯渇・断片化時は新しい page に移ります。
ArgumentTable 自体の並行変更をサポートするものではありません。

ArgumentTable は最新の sampled descriptor 世代内で互換 layout shape から immutable Set へ対応付けます。
固定された登録内容には実際には一つの canonical shape だけが対応し、過去世代の cache は蓄積しません。
cache は texture/sampler 登録だけを保持します。table は全登録の immutable snapshot を変更まで再利用し、
各 command が実際に参照した異なる snapshot を保持します。buffer 更新・release は全登録 snapshot だけを無効化し、
sampled 登録の更新・release は snapshot と layout metadata の両方を無効化します。
layout 数は登録件数ではなく最大 occupied slot + 1（空なら 1）を変更後に一度だけ求め、hole と最高 slot の削除を扱います。
Draw/Dispatch が世代を seal し、その後の最初の texture/sampler 更新・release が一度だけ世代を分岐します。
次の実行までの複数変更をまとめ、Set は次の Draw/Dispatch で遅延生成します。
buffer/root の変更だけでは descriptor 世代を変えず、pass・command・frame を越えて再利用します。
layout key は native handle ではなく、固定の binding 型・stage/partially-bound flags を持つ texture/sampler 数です。
同じ shape の pipeline 再生成でも native handle の再利用と衝突しません。

各 command は実行時の異なる Set を一回だけ retain し、登録 snapshot は別の identity 集合で保持します。
同じ Set の buffer-only 更新は以前の正確な範囲を含む全 snapshot を保持し、A/B/A は Set A を再 retain しません。
集合の拡張は両方の所有権を公開する前に行い、確保失敗で片方の retain だけが残ることを防ぎます。
Draw/Dispatch は table と sampled 資源の破棄を再利用 hit でも毎回検査します。

各 pass の encoder は実際に発行した native pipeline と descriptor Set/layout を追跡します。
同じ program・native pipeline は再 bind せず、同じ Set かつ同じ native pipeline-layout の場合だけ descriptor bind を省きます。
program 変更は同形 layout でも保守的に再 bind し、render-state の native pipeline variant 変更だけなら descriptor を保持します。
graphics/compute と pass/command の追跡は独立し、SetArguments の push constants は省略しません。
検査・binding 準備の失敗は emitted-state を公開しません。void driver command の失敗には rollback を保証しません。
古い世代を上書きせず、table の変更・Dispose は cache 所有権だけを外します。
未送信 command は Dispose、送信済み command は既存の caller-managed GPU 完了後の Dispose によって所有権を返します。
待機は自動挿入せず、完了前の raw command/resource Dispose を安全化しません。
明示的に Dispose された sampled 資源は cache hit でも拒否します。
Device.Dispose は native device より先に全 pool を破棄し、その後の lease 返却は native 呼出しを行いません。
登録辞書の managed allocation 失敗は世代を変更しませんが、更新成功後の native free 失敗には rollback／再試行を保証しません。
その場合も古い cache を外し、recorded command の所有権は保ち、残った pool は Device.Dispose で解放します。

## Mesh／Task program

`CreateMeshPipeline` は Mesh と任意の Task／Fragment module を借用します。`VK_EXT_mesh_shader` の feature と property を問い合わせ、軸別 local size／dispatch count、積、payload、shared memory、output の制限を公開します。共通 metadata の stage・payload・root schema・varying ABI 検証に加え、native output component 数と vertex／primitive allocation granularity による丸め後の storage を検査します。Point 出力、strip state と異なる list topology は拒否します。

Mesh variant は従来の blend、depth/stencil、attachment format と dynamic state を共有し、vertex input／input assembly state を指定しません。`DrawMeshTasks` は Task ありなら Task、なければ Mesh の正の group count を検査して `vkCmdDrawMeshTasksEXT` を記録します。通常描画と Mesh 命令の program 種別不一致は native 前に拒否します。descriptor visibility、push constants、barrier と queue semaphore wait stage は有効化した Task／Mesh を含みます。現行 AllGraphics／AllCommands のみ利用可能 stage へ展開し、その他の未対応明示 bit は拒否します。

program ごとの native variant cache が program kind、全 shader と出力 topology を分離します。shader と参照資源は借用のままで、GPU 完了までの保持・同期・解放は利用者が管理します。暗黙の compile、submit、wait は追加しません。

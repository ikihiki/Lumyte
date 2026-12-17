# Graphics：共有するGPU契約

このページはバックエンドの実装者向けです。共通の検証コードと型定義をこの文書からコンパイルし、各実行例から呼び出します。

使い方から読む場合：[図形を描く](drawing2d/shapes.md) ／ [GPU 描画の流れ](gpu.md) ／ [WebGPU の対応機能](browser.md)

## 手元での実行と検証

## AdvancedCommandExercise

## 実行環境と操作

Native と Browser のサンプルが ProjectReference で参照する共有ライブラリです。`Lumyte.Graphics.Abstractions` のみを参照し、`CapsDisplay.Describe(IGraphicDevice)` で Caps を検証・表示し、`BufferExercise.RunAsync(IGraphicDevice)` で buffer の共通契約を検証します。

デバイスの生成・解放は各サンプルの起動部分が担当します。このプロジェクトは `Lumyte.slnx` に登録し、単独でもビルドできます。

`TextureExercise.Run(IGraphicDevice)` は同じ共通APIだけでtextureの確保、4形式、mip・layerとcube viewの範囲・正規化、不正入力、解放順序を確認します。画素の転送や描画はcommand APIの対象です。

SamplerExercise.Runは共通APIだけでfilter／address／comparison、LOD 0、anisotropy、入力範囲を確認します。実際のsampling結果はshader／binding／描画の後続検証で扱います。

ArgumentTableExercise.Runは共通APIで種類別slot、buffer要素参照、登録の置き換え、用途・範囲を検証します。CheckForeignDeviceは別deviceのresourceを登録できないことを確認します。shaderやGPU bindingの生成は行いません。

### 共通カタログ

`GraphicsExercises.RunAsync(device, name, report)` が個別の exercise または `suite` を実行します。Vulkan / wgpu / Direct3D 12 / Browser の host はこの一覧を共有します。device の生成・window / canvas・オンライン compiler は host 側の責務です。

### シェーダー

`Shaders/increment.slang` をビルド時に WGSL と SPIR-V へ変換し、反射情報・entry・stage・compiler version・行列layoutと一つのbinaryにpackし、このDLLに埋め込みます。利用側はtargetを選ばず同じbinaryを渡します。生成 code はコミットせず、実行時に外部ファイルを読みません。オンライン検証用の Slang source も DLL に埋め込みます。

`ShaderExercise.Run(IGraphicDevice)` は共通 API だけで成果物をロードし、全targetの収録・コンパイルmetadata・module作成を確認します。`RunOnlineAsync` は bootstrap から渡された `IShaderCompiler` を使用します。module の作成検証であり、compute dispatch は行いません。このプロジェクトは引き続き Abstractions のみ参照します。

### GPU command検証

`CommandExercise.RunAsync(IGraphicDevice)` は共通APIだけでupload → buffer部分コピー → readback、mip／layerとrow paddingを指定したtexture往復・texture間コピー、render passのclear／storeを検証します。GPU完了後にmapし、コピーした全texelのbytesを照合します。padding部分の内容は検証対象にしません。compute passの開始・終了、pass内操作の拒否、二重submitの拒否とキャンセル後の再待機も確認します。

NativeのGPUテストとBrowserの既存Wasm検証が同じ処理を呼びます。backend固有deviceの生成はそれぞれのbootstrapで行います。

二つのSubmitでuploadとreadbackを分け、後のSubmitの完了だけを待って先のCommandBufferを破棄する経路も確認します。その後で先のSubmissionを照会・待機してもCommandBufferはDisposedのままで、readbackの値が一致することを検証します。

### Pipeline検証

`PipelineExercise.RunAsync(IGraphicDevice)` は同じgraphics programをRGBA／BGRAと複数描画状態で使い、readbackの全画素を検証します。blend、write mask 0、sample mask 0、setter失敗後の状態維持、元list変更後のsnapshot、未設定／終了後のdraw拒否を確認します。compute programのdispatchとstage／device不一致の拒否も共通APIで確認します。

fullscreen vertex・color fragment・empty computeのSlang sourceを全targetへoffline compileし、metadataと一つのbinaryとしてDLLに埋め込みます。生成WGSL／SPIR-Vはコミットしません。native GPUテストと既存Browser CIから同じ検証を呼びます。空のcompute shaderはdispatch・完了経路の検証であり、storage bufferへの書き込み検証はbinding接続時に追加します。

ShaderBindingExerciseは生成codecと共通APIだけを使います。root matrix、循環したshader data参照、異なるstagingからの明示copyを挟んだdispatch、5枚のtextureでsamplerを共有するdraw、20個のtextureとmaterialの全画素readbackを検証します。native GPU testsとBrowser sampleから同じexerciseを呼び出します。

shader dataの追加検証では、float3だけの構造体、uintとfloat3を並べた構造体、入れ子構造体の要素0・1をreadbackしてmember offsetとstrideを照合します。別allocationを結ぶ循環参照、pipeline生成時の型のstage間不一致の拒否、互換な循環型とraw buffer型の利用も確認します。bufferの別々の登録範囲からGetElementで選んだ値を読み、Capsが許す場合はstorage binding上限を超えるallocation内の小さな範囲も検証します。この追加allocationは256 MiB以下に制限します。

`AdvancedCommandExercise.RunAsync`は共通APIのみでdepth遮蔽、depth-only passからのload、stencil mask、16/32bit indexのsliceとsigned baseVertex、indirect draw/indexed draw、GPU生成dispatchを検証します。Slang shaderは全targetをoffline compileしてDLLへ埋め込み、WGSLをコミットしません。

AdvancedCommandExerciseのvertex pullingはSlangの`SV_VulkanVertexID`でbaseVertex適用後のindexを受け取ります。このsemanticはWGSL／SPIR-V両targetで同じ用途に使えます。

`SurfaceExercise.RunAsync(device, surface)`は外部から渡されたsurfaceへ共通APIだけで描画し、pixel readback、明示的なsubmit／Present、提出完了とlease解放の明示的な待機、discard、resizeを確認します。
ウインドウやcanvasの生成・取得はこのライブラリに含めません。BrowserのテストbootstrapがOffscreenCanvas contextを提供します。

`SemaphoreExercise.RunAsync`は利用側のsignal／waitチェーン、待機stage、semaphore-only Submit、完了を待った後の再利用を共通APIで検証します。
SurfaceExerciseも取得signal、Submit wait／signal、Present waitを利用側から明示し、自動同期に依存しません。

`MultiSurfaceExercise.RunAsync(device, first, second)`は二つの外部Surfaceを共通APIだけで操作します。
同時取得、異なる色の全画素readback、一括／独立Submit、Presentのsignal消費、片方だけのresizeとclose、残るtargetの継続描画を確認します。
このexerciseはfirst Surfaceを解放し、second Surfaceは呼び出し側の所有のまま返します。ウインドウやcontextの生成・取得は含めません。

resource・登録参照の寿命、shader ABIの整合、texture状態と同期は利用者が管理します。共有exerciseは有効なresourceをGPU完了まで保持し、実際の描画・copy結果を検証します。破棄済みresourceのsubmitや未signalのwaitなど、管理責任に反する操作は発行しません。

## 実行コード

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks depth, stencil and indexed/indirect execution through common APIs.</summary>
public static class AdvancedCommandExercise
{
    /// <summary>Verifies exact pixels and GPU-generated dispatch output.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>The report after completion and explicit readback.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        using IGraphicsShader vertex = Load(device, "advanced-vertex");
        using IGraphicsShader fragment = Load(device, "color-fragment");
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        using IGraphicsPipeline depthOnly = device.CreateGraphicsPipeline(new() { VertexShader = vertex });
        await CheckDepthAsync(device, pipeline, depthOnly, TextureFormat.Depth32Float);
        await CheckDepthAsync(device, pipeline, depthOnly, TextureFormat.Depth24Stencil8);
        await CheckStencilAsync(device, pipeline);
        await CheckIndicesAsync(device, pipeline);
        await CheckIndirectAsync(device, pipeline);
        await CheckGpuDispatchAsync(device);
        return "Advanced command checks passed: depth occlusion, depth-only load, stencil mask, 16/32-bit indexed ranges, signed baseVertex, indirect draw/indexed draw and GPU-generated dispatch.";
    }

    private static IGraphicsShader Load(IGraphicDevice device, string name) => device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(AdvancedCommandExercise).Assembly, "Lumyte.Shaders." + name + ".lshader"));

    private static GraphicsRenderStateDesc State(DepthStencilStateDesc? depth = null, ColorWriteMask mask = ColorWriteMask.All) => new()
    {
        ColorTargets = [new() { WriteMask = mask }],
        DepthStencil = depth ?? new(),
    };

    private static void Setup(IRenderEncoder render, IGraphicsPipeline pipeline, GraphicsRenderStateDesc state)
    {
        render.SetPipeline(pipeline);
        render.SetRenderState(state);
        render.SetViewport(new(0, 0, 8, 8, 0, 1));
        render.SetScissor(new(0, 0, 8, 8));
        render.SetBlendConstant(new(0, 0, 0, 0));
        render.SetStencilReference(0);
    }

    private static void Draw(IRenderEncoder render, Vector4 color, float depth)
    {
        var arguments = new AdvancedDrawArguments(color, depth);
        render.SetArguments(in arguments);
        render.Draw(3);
    }

    private static void Transition(IGraphicsCommandBuffer commands, IGraphicsTexture texture, TextureState before, TextureState after, BarrierScope source, BarrierScope destination)
        => commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = before, AfterState = after, Before = source, After = destination });

    private static IGraphicsTexture Color(IGraphicDevice device) => device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });

    private static IGraphicsTexture Depth(IGraphicDevice device, TextureFormat format) => device.CreateTexture(new() { Width = 8, Height = 8, Format = format, Usage = TextureUsage.RenderAttachment });

    private static void ColorBarrier(IGraphicsCommandBuffer commands, IGraphicsTexture color) => Transition(commands, color, TextureState.Undefined, TextureState.ColorAttachment, default, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));

    private static void DepthBarrier(IGraphicsCommandBuffer commands, IGraphicsTexture depth) => Transition(commands, depth, TextureState.Undefined, TextureState.DepthStencilAttachment, default, new(PipelineStage.DepthStencil, ResourceAccess.DepthStencilRead | ResourceAccess.DepthStencilWrite));

    private static RenderPassDesc Pass(IGraphicsTextureView color, IGraphicsTextureView? depth = null, AttachmentLoadOp depthLoad = AttachmentLoadOp.Clear) => new()
    {
        ColorAttachments = [new() { View = color, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(0, 0, 1, 1) }],
        DepthStencilAttachment = depth == null ? null : new() { View = depth, DepthLoadOp = depthLoad },
    };

    private static async Task CheckDepthAsync(IGraphicDevice device, IGraphicsPipeline pipeline, IGraphicsPipeline depthOnly, TextureFormat format)
    {
        using IGraphicsTexture color = Color(device);
        using IGraphicsTexture depth = Depth(device, format);
        using IGraphicsTextureView colorView = color.CreateView();
        using IGraphicsTextureView depthView = depth.CreateView();
        var depthState = new DepthStencilStateDesc { DepthTestEnable = true, DepthWriteEnable = true, DepthCompare = CompareFunction.Less };
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            ColorBarrier(commands, color);
            DepthBarrier(commands, depth);
            IRenderEncoder render = commands.BeginRenderPass(Pass(colorView, depthView));
            Setup(render, pipeline, State(depthState));
            Draw(render, new(1, 0, 0, 1), 0.25f);
            Draw(render, new(0, 1, 0, 1), 0.75f);
            render.End();
            await ReadPixelsAsync(device, commands, color, _ => new(1, 0, 0, 1));
        }

        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            ColorBarrier(commands, color);
            DepthBarrier(commands, depth);
            IRenderEncoder render = commands.BeginRenderPass(new() { DepthStencilAttachment = new() { View = depthView } });
            Setup(render, depthOnly, new() { ColorTargets = [], DepthStencil = depthState });
            Draw(render, Vector4.One, 0.25f);
            render.End();
            var scope = new BarrierScope(PipelineStage.DepthStencil, ResourceAccess.DepthStencilRead | ResourceAccess.DepthStencilWrite);
            Transition(commands, depth, TextureState.DepthStencilAttachment, TextureState.DepthStencilAttachment, scope, scope);
            render = commands.BeginRenderPass(Pass(colorView, depthView, AttachmentLoadOp.Load));
            Setup(render, pipeline, State(depthState));
            Draw(render, new(1, 0, 0, 1), 0.75f);
            render.End();
            await ReadPixelsAsync(device, commands, color, _ => new(0, 0, 1, 1));
        }

        using IGraphicsCommandBuffer invalid = device.CreateCommandBuffer(new());
        Expect<ArgumentException>(() => invalid.BeginRenderPass(new()));
        Expect<ArgumentException>(() => invalid.BeginRenderPass(new() { ColorAttachments = [new() { View = depthView, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] }));
        Expect<ArgumentException>(() => invalid.BeginRenderPass(new() { DepthStencilAttachment = new() { View = colorView } }));
        Expect<ArgumentException>(() => invalid.BeginRenderPass(new() { DepthStencilAttachment = new() { View = depthView, DepthClearValue = float.NaN } }));
        Expect<NotSupportedException>(() => device.GetTextureCopyLayout(TextureFormat.Depth32Float));
        Expect<NotSupportedException>(() => device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Depth32Float, Usage = TextureUsage.Sampled }));
    }

    private static async Task CheckStencilAsync(IGraphicDevice device, IGraphicsPipeline pipeline)
    {
        using IGraphicsTexture color = Color(device);
        using IGraphicsTexture depth = Depth(device, TextureFormat.Depth24Stencil8);
        using IGraphicsTextureView colorView = color.CreateView();
        using IGraphicsTextureView depthView = depth.CreateView();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        ColorBarrier(commands, color);
        DepthBarrier(commands, depth);
        IRenderEncoder render = commands.BeginRenderPass(Pass(colorView, depthView));
        var replace = new StencilFaceDesc { Compare = CompareFunction.Always, Pass = StencilOperation.Replace };
        var stencil = new DepthStencilStateDesc { StencilTestEnable = true, Front = replace, Back = replace };
        Setup(render, pipeline, State(stencil, ColorWriteMask.None));
        render.SetStencilReference(7);
        render.SetScissor(new(0, 0, 4, 8));
        Draw(render, Vector4.One, 0.5f);
        var equal = new StencilFaceDesc { Compare = CompareFunction.Equal };
        render.SetRenderState(State(stencil with { Front = equal, Back = equal, StencilWriteMask = 0 }));
        render.SetScissor(new(0, 0, 8, 8));
        Draw(render, new(1, 0, 0, 1), 0.5f);
        render.End();
        await ReadPixelsAsync(device, commands, color, x => x < 4 ? new(1, 0, 0, 1) : new(0, 0, 1, 1));
    }

    private static async Task CheckIndicesAsync(IGraphicDevice device, IGraphicsPipeline pipeline)
    {
        // The selected range excludes sentinel indices; baseVertex turns 2,3,4 into 0,1,2.
        using IGraphicsBuffer<ushort> indices16 = device.CreateBuffer<ushort>(new() { Count = 6, Usage = BufferUsage.CopyDestination | BufferUsage.Index });
        using IGraphicsBuffer<uint> indices32 = device.CreateBuffer<uint>(new() { Count = 6, Usage = BufferUsage.CopyDestination | BufferUsage.Index });
        using IGraphicsBuffer<ushort> upload16 = await UploadAsync<ushort>(device, [999, 999, 2, 3, 4, 999]);
        using IGraphicsBuffer<uint> upload32 = await UploadAsync<uint>(device, [999, 999, 2, 3, 4, 999]);
        using IGraphicsTexture color = Color(device);
        using IGraphicsTextureView colorView = color.CreateView();
        for (int format = 0; format < 2; format++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            if (format == 0)
            {
                commands.CopyBuffer(upload16.SliceElements(0, 6), indices16.SliceElements(0, 6));
                commands.Barrier(new BufferBarrierDesc<ushort> { Buffer = indices16.SliceElements(0, 6), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.IndexInput, ResourceAccess.IndexRead) });
            }
            else
            {
                commands.CopyBuffer(upload32.SliceElements(0, 6), indices32.SliceElements(0, 6));
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = indices32.SliceElements(0, 6), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.IndexInput, ResourceAccess.IndexRead) });
            }

            ColorBarrier(commands, color);
            IRenderEncoder render = commands.BeginRenderPass(Pass(colorView));
            Setup(render, pipeline, State());
            var root = new AdvancedDrawArguments(new(1, 0, 0, 1), 0.5f);
            render.SetArguments(in root);
            Expect<ArgumentException>(() => render.DrawIndexed(3));
            if (format == 0)
            {
                render.SetIndexBuffer(indices16.SliceElements(1, 4));
            }
            else
            {
                render.SetIndexBuffer(indices32.SliceElements(1, 4));
            }

            Expect<ArgumentException>(() => render.DrawIndexed(4, firstIndex: 1));
            render.DrawIndexed(0);
            render.DrawIndexed(3, firstIndex: 1, baseVertex: -2);
            IndexFormat indexFormat = format == 0 ? IndexFormat.Uint16 : IndexFormat.Uint32;
            render.SetRenderState(State() with { Topology = PrimitiveTopology.TriangleStrip, StripIndexFormat = indexFormat });
            render.DrawIndexed(3, firstIndex: 1, baseVertex: -2);
            render.End();
            await ReadPixelsAsync(device, commands, color, _ => new(1, 0, 0, 1));
        }
    }

    private static async Task CheckIndirectAsync(IGraphicDevice device, IGraphicsPipeline pipeline)
    {
        using IGraphicsBuffer<DrawIndirectArguments> draw = device.CreateBuffer<DrawIndirectArguments>(new() { Count = 2, Usage = BufferUsage.CopyDestination | BufferUsage.Indirect });
        using IGraphicsBuffer<DrawIndexedIndirectArguments> indexed = device.CreateBuffer<DrawIndexedIndirectArguments>(new() { Count = 2, Usage = BufferUsage.CopyDestination | BufferUsage.Indirect });
        using IGraphicsBuffer<uint> indices = device.CreateBuffer<uint>(new() { Count = 6, Usage = BufferUsage.CopyDestination | BufferUsage.Index });
        using IGraphicsBuffer<DrawIndirectArguments> drawUpload = await UploadAsync<DrawIndirectArguments>(device, [default, new() { VertexCount = 3, InstanceCount = 1 }]);
        using IGraphicsBuffer<DrawIndexedIndirectArguments> indexedUpload = await UploadAsync<DrawIndexedIndirectArguments>(device, [default, new() { IndexCount = 3, InstanceCount = 1, BaseVertex = -2 }]);
        using IGraphicsBuffer<uint> indexUpload = await UploadAsync<uint>(device, [999, 999, 2, 3, 4, 999]);
        using IGraphicsTexture color = Color(device);
        using IGraphicsTextureView view = color.CreateView();
        for (int mode = 0; mode < 3; mode++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.CopyBuffer(drawUpload.SliceElements(0, 2), draw.SliceElements(0, 2));
            commands.CopyBuffer(indexedUpload.SliceElements(0, 2), indexed.SliceElements(0, 2));
            commands.CopyBuffer(indexUpload.SliceElements(0, 6), indices.SliceElements(0, 6));
            commands.Barrier(new BufferBarrierDesc<DrawIndirectArguments> { Buffer = draw.SliceElements(0, 2), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.DrawIndirect, ResourceAccess.IndirectRead) });
            commands.Barrier(new BufferBarrierDesc<DrawIndexedIndirectArguments> { Buffer = indexed.SliceElements(0, 2), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.DrawIndirect, ResourceAccess.IndirectRead) });
            commands.Barrier(new BufferBarrierDesc<uint> { Buffer = indices.SliceElements(0, 6), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.IndexInput, ResourceAccess.IndexRead) });
            ColorBarrier(commands, color);
            IRenderEncoder render = commands.BeginRenderPass(Pass(view));
            Setup(render, pipeline, State());
            var root = new AdvancedDrawArguments(new(1, 0, 0, 1), 0.5f);
            render.SetArguments(in root);
            Expect<ArgumentException>(() => render.DrawIndirect(draw.SliceElements(0, 2)));
            Expect<InvalidOperationException>(() => render.DrawIndexedIndirect(indexed.SliceElements(1, 1)));
            if (mode == 0)
            {
                render.DrawIndirect(draw.SliceElements(1, 1));
            }
            else if (mode == 1)
            {
                render.SetIndexBuffer(indices.SliceElements(2, 3));
                render.DrawIndexedIndirect(indexed.SliceElements(1, 1));
            }
            else
            {
                render.DrawIndirect(draw.SliceElements(0, 1));
            }

            render.End();
            await ReadPixelsAsync(device, commands, color, _ => mode == 2 ? new(0, 0, 1, 1) : new(1, 0, 0, 1));
        }
    }

    private static async Task CheckGpuDispatchAsync(IGraphicDevice device)
    {
        using IGraphicsShader generate = Load(device, "indirect-generate");
        using IGraphicsShader execute = Load(device, "indirect-execute");
        using IGraphicsComputePipeline generator = device.CreateComputePipeline(new() { ComputeShader = generate });
        using IGraphicsComputePipeline consumer = device.CreateComputePipeline(new() { ComputeShader = execute });
        using IGraphicsBuffer<DispatchIndirectArguments> command = device.CreateBuffer<DispatchIndirectArguments>(new() { Count = 1, Usage = BufferUsage.ShaderWrite | BufferUsage.Indirect });
        using IGraphicsBuffer<uint> output = device.CreateBuffer<uint>(new() { Count = 3, Usage = BufferUsage.ShaderWrite | BufferUsage.CopySource });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = 3, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IArgumentTable table = device.CreateArgumentTable(new() { TextureCapacity = 1, SamplerCapacity = 1, BufferCapacity = 2 });
        using IArgumentTable executorTable = device.CreateArgumentTable(new() { TextureCapacity = 1, SamplerCapacity = 1, BufferCapacity = 1 });
        var execution = new IndirectExecuteArguments(executorTable.WriteBuffer(0, output.SliceElements(0, 3), ShaderBufferAccess.ReadWrite));
        var root = new IndirectComputeArguments(table.WriteBuffer(0, command.SliceElements(0, 1), ShaderBufferAccess.ReadWrite), table.WriteBuffer(1, output.SliceElements(0, 3), ShaderBufferAccess.ReadWrite));
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        IComputeEncoder compute = commands.BeginComputePass(new());
        compute.SetPipeline(generator);
        compute.SetArgumentTable(table);
        compute.SetArguments(in root);
        compute.Dispatch(1);
        compute.End();
        commands.Barrier(new BufferBarrierDesc<DispatchIndirectArguments> { Buffer = command.SliceElements(0, 1), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.DrawIndirect, ResourceAccess.IndirectRead) });
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = output.SliceElements(0, 3), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite) });
        compute = commands.BeginComputePass(new());
        compute.SetPipeline(consumer);
        compute.SetArgumentTable(executorTable);
        compute.SetArguments(in execution);
        compute.DispatchIndirect(command.SliceElements(0, 1));
        compute.End();
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = output.SliceElements(0, 3), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(output.SliceElements(0, 3), readback.SliceElements(0, 3));
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = readback.SliceElements(0, 3), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        uint[] values = new uint[3];
        readback.CopyTo(values);
        readback.Unmap();
        Require(values.SequenceEqual(new uint[] { 10, 20, 30 }), "GPU-generated indirect dispatch did not execute three workgroups.");
    }

    private static async Task<IGraphicsBuffer<T>> UploadAsync<T>(IGraphicDevice device, T[] values)
        where T : unmanaged
    {
        IGraphicsBuffer<T> buffer = device.CreateBuffer<T>(new() { Count = (ulong)values.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        await buffer.MapAsync();
        buffer.CopyFrom(values);
        buffer.Unmap();
        return buffer;
    }

    private static async Task ReadPixelsAsync(IGraphicDevice device, IGraphicsCommandBuffer commands, IGraphicsTexture color, Func<uint, Vector4> expected)
    {
        uint pitch = Math.Max(32, device.GetTextureCopyLayout(color.Format).BytesPerRowAlignment);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * 8, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        Transition(commands, color, TextureState.ColorAttachment, TextureState.CopySource, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), new(PipelineStage.Copy, ResourceAccess.CopyRead));
        commands.CopyTextureToBuffer(new() { Texture = color, Width = 8, Height = 8 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = 8 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] bytes = new byte[checked((int)readback.Count)];
        readback.CopyTo(bytes);
        readback.Unmap();
        for (uint y = 0; y < 8; y++)
        {
            for (uint x = 0; x < 8; x++)
            {
                Vector4 value = expected(x);
                uint offset = (y * pitch) + (x * 4);
                Require(bytes[offset] == (byte)(value.X * 255) && bytes[offset + 1] == (byte)(value.Y * 255) && bytes[offset + 2] == (byte)(value.Z * 255) && bytes[offset + 3] == (byte)(value.W * 255), "Depth/stencil or indexed/indirect execution changed a pixel.");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
```

## AdvancedDrawArguments

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Supplies procedural vertex color and depth.</summary>
/// <param name="Color">The output color.</param>
/// <param name="Depth">The normalized vertex depth.</param>
public readonly partial record struct AdvancedDrawArguments(Vector4 Color, float Depth) : IShaderArguments;
```

## ArgumentTableExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises logical registration, opaque element references and caller-owned resources.</summary>
public static class ArgumentTableExercise
{
    /// <summary>Checks slots, usages, references, replacement and typed ranges through common APIs.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>A report after all registration checks succeed.</returns>
    public static string Run(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        Expect<ArgumentNullException>(() => device.CreateArgumentTable(null!));
        Expect<ArgumentException>(() => device.CreateArgumentTable(new()));
        using IArgumentTable table = device.CreateArgumentTable(new() { TextureCapacity = 2, SamplerCapacity = 2, BufferCapacity = 2 });
        Require(table.TextureCapacity == 2 && table.SamplerCapacity == 2 && table.BufferCapacity == 2, "Logical capacities changed.");
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsSampler sampler = device.CreateSampler(new());
        using IGraphicsBuffer<uint> buffer = device.CreateBuffer(new BufferDesc<uint> { Count = 16, Usage = BufferUsage.ShaderRead });
        IGpuRef<IGraphicsTextureView> image = table.WriteTexture(0, view);
        IGpuRef<IGraphicsSampler> sampling = table.WriteSampler(0, sampler);
        IGpuRef<uint> range = table.WriteBuffer(0, buffer.SliceElements(3, 5));
        IGpuRef<uint> element = range.GetElement(4);
        Require(image.Count == 1 && sampling.Count == 1 && range.Count == 5 && element.Count == 1, "Logical element counts are incorrect.");
        Require(element.GetElement(0).Count == 1, "An element reference changed its range.");
        Expect<ArgumentOutOfRangeException>(() => range.GetElement(5));
        Expect<ArgumentOutOfRangeException>(() => range.GetElement(ulong.MaxValue));
        Expect<ArgumentOutOfRangeException>(() => element.GetElement(1));
        Expect<ArgumentOutOfRangeException>(() => image.GetElement(1));
        Expect<ArgumentOutOfRangeException>(() => table.WriteTexture(2, view));
        Expect<ArgumentOutOfRangeException>(() => table.WriteSampler(uint.MaxValue, sampler));
        Expect<ArgumentOutOfRangeException>(() => table.WriteBuffer(2, buffer.SliceElements(0, 1)));
        Expect<ArgumentOutOfRangeException>(() => table.ReleaseTexture(2));
        Expect<ArgumentOutOfRangeException>(() => table.ReleaseSampler(2));
        Expect<ArgumentOutOfRangeException>(() => table.ReleaseBuffer(2));
        table.ReleaseTexture(1);
        table.ReleaseTexture(1);
        Expect<ArgumentException>(() => table.WriteBuffer<uint>(1, default));
        using IGraphicsBuffer<uint> staging = device.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        Expect<ArgumentException>(() => table.WriteBuffer(1, staging.SliceElements(0, 1)));
        using IGraphicsTexture target = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment });
        using IGraphicsTextureView attachment = target.CreateView();
        Expect<ArgumentException>(() => table.WriteTexture(1, attachment));
        Expect<ArgumentException>(() => table.WriteSampler(1, new UnregisteredSampler()));
        Expect<ArgumentNullException>(() => table.WriteTexture(1, null!));
        Expect<ArgumentNullException>(() => table.WriteSampler(1, null!));

        using IArgumentTable other = device.CreateArgumentTable(new() { TextureCapacity = 1 });
        IGpuRef<IGraphicsTextureView> independent = other.WriteTexture(0, view);
        IGpuRef<IGraphicsTextureView> replacement = table.WriteTexture(0, view);
        Require(independent.GetElement(0).Count == 1 && replacement.GetElement(0).Count == 1, "Tables or resource slot namespaces were confused.");
        table.ReleaseTexture(0);
        other.Dispose();
        other.Dispose();
        view.Dispose();

        // Usage is a resource capability; each registration chooses its own storage view.
        Expect<ArgumentException>(() => table.WriteBuffer(1, buffer.SliceElements(0, 1), ShaderBufferAccess.ReadWrite));
        Expect<ArgumentOutOfRangeException>(() => table.WriteBuffer(1, buffer.SliceElements(0, 1), (ShaderBufferAccess)99));
        using IGraphicsBuffer<uint> writableOnly = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderWrite });
        Expect<ArgumentException>(() => table.WriteBuffer(1, writableOnly.SliceElements(0, 4)));
        IGpuRef<uint> writeOnlyView = table.WriteBuffer(1, writableOnly.SliceElements(0, 4), ShaderBufferAccess.ReadWrite);
        Require(((IShaderReference)writeOnlyView.GetElement(1)).BufferAccess == ShaderBufferAccess.ReadWrite, "Writable element lost registration access.");
        using IGraphicsBuffer<uint> shared = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite });
        IGpuRef<uint> readView = table.WriteBuffer(0, shared.SliceElements(0, 4));
        IGpuRef<uint> writeView = table.WriteBuffer(1, shared.SliceElements(0, 4), ShaderBufferAccess.ReadWrite);
        Require(((IShaderReference)readView).BufferAccess == ShaderBufferAccess.ReadOnly && ((IShaderReference)writeView).BufferAccess == ShaderBufferAccess.ReadWrite, "Aliased registrations shared access state.");
        Require(((IShaderReference)readView.GetElement(2)).BufferAccess == ShaderBufferAccess.ReadOnly && ((IShaderReference)writeView.GetElement(2)).BufferAccess == ShaderBufferAccess.ReadWrite, "Element references lost registration identity.");
        IGpuRef<uint> replaced = table.WriteBuffer(0, shared.SliceElements(0, 4), ShaderBufferAccess.ReadWrite);
        Require(!ReferenceEquals(readView, replaced) && ((IShaderReference)readView).BufferAccess == ShaderBufferAccess.ReadOnly && ((IShaderReference)replaced).BufferAccess == ShaderBufferAccess.ReadWrite, "Replacement mutated the previous registration metadata.");

        // Old references are inspected as immutable CPU metadata only, never executed after replacement.
        table.ReleaseBuffer(1);

        using IGraphicsBuffer<ushort> words = device.CreateBuffer(new BufferDesc<ushort> { Count = 8, Usage = BufferUsage.ShaderRead });
        IGpuRef<ushort> differentlyTyped = table.WriteBuffer(0, words.SliceElements(1, 3));
        Require(differentlyTyped.GetElement(2).Count == 1 && sampling.GetElement(0).Count == 1, "Replacement invalidated a different resource kind.");
        buffer.Dispose();
        table.ReleaseBuffer(0);
        IGpuRef<ushort> fresh = table.WriteBuffer(0, words.SliceElements(2, 2));
        Require(fresh.Count == 2, "New registration has an incorrect range.");
        table.Dispose();
        table.Dispose();
        Expect<ObjectDisposedException>(() => table.ReleaseSampler(0));
        Expect<ObjectDisposedException>(() => table.WriteSampler(0, sampler));
        words.Dispose();
        sampler.Dispose();
        Require(range.Count == 5, "Replacement changed immutable range metadata.");
        return "Argument table checks passed: independent slots, typed element references, replacement and resource-independent slot namespaces.";
    }

    /// <summary>Checks that resources created by another device cannot enter the target table.</summary>
    /// <param name="device">The device owning the registration table.</param>
    /// <param name="foreign">A different backend device.</param>
    public static void CheckForeignDevice(IGraphicDevice device, IGraphicDevice foreign)
    {
        using IArgumentTable table = device.CreateArgumentTable(new() { TextureCapacity = 1, SamplerCapacity = 1, BufferCapacity = 1 });
        using IGraphicsTexture texture = foreign.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsSampler sampler = foreign.CreateSampler(new());
        using IGraphicsBuffer<uint> buffer = foreign.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.ShaderRead });
        Expect<ArgumentException>(() => table.WriteTexture(0, view));
        Expect<ArgumentException>(() => table.WriteSampler(0, sampler));
        Expect<ArgumentException>(() => table.WriteBuffer(0, buffer.SliceElements(0, 1)));

        using IArgumentTable foreignTable = foreign.CreateArgumentTable(new() { BufferCapacity = 1 });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        IComputeEncoder compute = commands.BeginComputePass(new());
        Expect<ArgumentException>(() => compute.SetArgumentTable(foreignTable));
        compute.SetArgumentTable(table);
        compute.End();
        commands.Finish();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private sealed class UnregisteredSampler : IGraphicsSampler
    {
        public SamplerDesc Desc { get; } = new();

        public void Dispose()
        {
        }
    }
}
```

## BindingCameraArguments

<!-- lumyte:declarations -->
```csharp
using System.Numerics;

namespace Lumyte.Graphics.Samples;

/// <summary>Defines numeric root values without an argument table.</summary>
/// <param name="ViewProjection">The row-major matrix payload.</param>
public readonly record struct BindingCameraArguments(Matrix4x4 ViewProjection);
```

## BindingComputeArguments

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Defines application root values for compute checks.</summary>
public partial record struct BindingComputeArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="BindingComputeArguments"/> structure.</summary>
    /// <param name="camera">The row-major camera matrix.</param>
    /// <param name="factor">The integer payload.</param>
    /// <param name="node">The first linked data element.</param>
    /// <param name="output">The writable raw output range.</param>
    public BindingComputeArguments(Matrix4x4 camera, uint factor, IGpuRef<BindingNode> node, IGpuRef<uint> output)
    {
        _data = new()
        {
            Camera = camera,
            Factor = factor,
        };

        Node = node;
        Output = output;
    }

    /// <summary>Gets or sets the shader Camera value.</summary>
    public partial Matrix4x4 Camera { get; set; }

    /// <summary>Gets or sets the shader Factor value.</summary>
    public partial uint Factor { get; set; }

    /// <summary>Gets or sets the shader Node value.</summary>
    public IGpuRef<BindingNode> Node { get; set; }

    /// <summary>Gets or sets the shader Output value.</summary>
    public IGpuRef<uint> Output { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public Matrix4x4 Camera;
        public uint Factor;
        public ShaderReferenceSlot Node;
        public ShaderReferenceSlot Output;
    }
}
```

## BindingDrawArguments

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Defines application root values selecting a logical material range.</summary>
public partial record struct BindingDrawArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="BindingDrawArguments"/> structure.</summary>
    /// <param name="materials">The logical material range.</param>
    /// <param name="count">The number of materials drawn by the shader.</param>
    public BindingDrawArguments(IGpuRef<BindingMaterial> materials, uint count)
    {
        _data = new()
        {
            Count = count,
        };

        Materials = materials;
    }

    /// <summary>Gets or sets the shader Materials value.</summary>
    public IGpuRef<BindingMaterial> Materials { get; set; }

    /// <summary>Gets or sets the shader Count value.</summary>
    public partial uint Count { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Materials;
        public uint Count;
    }
}
```

## BindingLayoutArguments

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Selects shader data arrays with independently checked layouts.</summary>
public partial record struct BindingLayoutArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="BindingLayoutArguments"/> structure.</summary>
    /// <param name="vectors">The three-component vector array.</param>
    /// <param name="packed">The scalar and vector array.</param>
    /// <param name="nested">The nested structure array.</param>
    /// <param name="output">The writable output values.</param>
    public BindingLayoutArguments(IGpuRef<BindingVector> vectors, IGpuRef<BindingPackedVector> packed, IGpuRef<BindingNestedVector> nested, IGpuRef<uint> output)
    {
        _data = default;
        Vectors = vectors;
        Packed = packed;
        Nested = nested;
        Output = output;
    }

    /// <summary>Gets or sets the shader Vectors value.</summary>
    public IGpuRef<BindingVector> Vectors { get; set; }

    /// <summary>Gets or sets the shader Packed value.</summary>
    public IGpuRef<BindingPackedVector> Packed { get; set; }

    /// <summary>Gets or sets the shader Nested value.</summary>
    public IGpuRef<BindingNestedVector> Nested { get; set; }

    /// <summary>Gets or sets the shader Output value.</summary>
    public IGpuRef<uint> Output { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Vectors;
        public ShaderReferenceSlot Packed;
        public ShaderReferenceSlot Nested;
        public ShaderReferenceSlot Output;
    }
}
```

## BindingMaterial

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Defines application-owned material values and independent resource references.</summary>
public partial record struct BindingMaterial : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="BindingMaterial"/> structure.</summary>
    /// <param name="color">The material multiplier.</param>
    /// <param name="texture">The sampled texture.</param>
    /// <param name="sampler">The independently registered sampler.</param>
    public BindingMaterial(Vector4 color, IGpuRef<IGraphicsTextureView> texture, IGpuRef<IGraphicsSampler> sampler)
    {
        _data = new()
        {
            Color = color,
        };

        Texture = texture;
        Sampler = sampler;
    }

    /// <summary>Gets or sets the shader Color value.</summary>
    public partial Vector4 Color { get; set; }

    /// <summary>Gets or sets the shader Texture value.</summary>
    public IGpuRef<IGraphicsTextureView> Texture { get; set; }

    /// <summary>Gets or sets the shader Sampler value.</summary>
    public IGpuRef<IGraphicsSampler> Sampler { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public Vector4 Color;
        public ShaderReferenceSlot Texture;
        public ShaderReferenceSlot Sampler;
    }
}
```

## BindingNestedVector

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Graphics.Samples;

/// <summary>Checks the layout of a nested vector followed by a scalar.</summary>
/// <param name="Child">The nested shader value.</param>
/// <param name="Tail">The trailing scalar.</param>
public readonly record struct BindingNestedVector(BindingVector Child, uint Tail);
```

## BindingNode

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Defines application-owned linked shader data for dependency traversal checks.</summary>
public partial record struct BindingNode : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="BindingNode"/> structure.</summary>
    /// <param name="value">The numeric payload.</param>
    /// <param name="next">The next logical element, which may form a cycle.</param>
    public BindingNode(uint value, IGpuRef<BindingNode> next)
    {
        _data = new()
        {
            Value = value,
        };

        Next = next;
    }

    /// <summary>Gets or sets the shader Value value.</summary>
    public partial uint Value { get; set; }

    /// <summary>Gets or sets the shader Next value.</summary>
    public IGpuRef<BindingNode> Next { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public uint Value;
        public ShaderReferenceSlot Next;
    }
}
```

## BindingPackedVector

<!-- lumyte:declarations -->
```csharp
using System.Numerics;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks scalar and vector member offsets in shader data.</summary>
/// <param name="Id">The scalar prefix.</param>
/// <param name="Color">The vector payload.</param>
public readonly record struct BindingPackedVector(uint Id, Vector3 Color);
```

## BindingRangeArguments

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Selects elements from independently registered buffer ranges.</summary>
public partial record struct BindingRangeArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="BindingRangeArguments"/> structure.</summary>
    /// <param name="first">The first selected element.</param>
    /// <param name="second">The second selected element.</param>
    /// <param name="output">The writable result.</param>
    public BindingRangeArguments(IGpuRef<uint> first, IGpuRef<uint> second, IGpuRef<uint> output)
    {
        _data = default;
        First = first;
        Second = second;
        Output = output;
    }

    /// <summary>Gets or sets the shader First value.</summary>
    public IGpuRef<uint> First { get; set; }

    /// <summary>Gets or sets the shader Second value.</summary>
    public IGpuRef<uint> Second { get; set; }

    /// <summary>Gets or sets the shader Output value.</summary>
    public IGpuRef<uint> Output { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot First;
        public ShaderReferenceSlot Second;
        public ShaderReferenceSlot Output;
    }
}
```

## BindingRegressionExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks shader ABI layout, transitive references and registered ranges through common APIs.</summary>
internal static class BindingRegressionExercise
{
    internal static async Task RunAsync(IGraphicDevice device)
    {
        Console.WriteLine("Shader binding regression: cross-stage schema validation.");
        CheckIncompatibleStages(device);
        CheckCompatibleCyclicStages(device);
        Console.WriteLine("Shader binding regression: vector and nested layouts.");
        await CheckLayoutsAsync(device);
        Console.WriteLine("Shader binding regression: separate-buffer cycles.");
        await CheckSeparateCyclesAsync(device);
        ulong alignment = checked(Math.Max(4, device.Caps.StorageBufferOffsetAlignment) * 4UL);
        ulong minimumSize = checked((alignment * 3) + 16);
        Console.WriteLine($"Shader binding regression: registered ranges in {minimumSize} bytes.");
        await CheckRangesAsync(device, minimumSize, alignment);

        // Exercise a small registration inside an allocation that cannot be bound in full.
        // Keep the allocation bounded on adapters whose storage binding limit is very large.
        ulong bindingLimit = device.Caps.MaxStorageBufferBindingSize;
        const ulong AllocationBudget = 256UL * 1024 * 1024;
        if (bindingLimit >= minimumSize && bindingLimit < AllocationBudget && bindingLimit < device.Caps.MaxBufferSize)
        {
            ulong allocationSize = checked(((bindingLimit / 4) + 1) * 4);
            if (allocationSize <= device.Caps.MaxBufferSize)
            {
                Console.WriteLine($"Shader binding regression: registered ranges in {allocationSize} bytes (binding limit {bindingLimit}).");
                await CheckRangesAsync(device, allocationSize, alignment);
            }
        }

        Console.WriteLine("Shader binding regressions completed.");
    }

    internal static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private static ShaderArtifact Artifact(string name) => ShaderArtifact.LoadEmbedded(typeof(BindingRegressionExercise).Assembly, "Lumyte.Shaders." + name + ".lshader");

    private static void CheckIncompatibleStages(IGraphicDevice device)
    {
        if (!device.ValidationEnabled)
        {
            return;
        }

        using IGraphicsShader vertex = device.CreateShader(Artifact("binding-mismatch-vertex"));
        using IGraphicsShader fragment = device.CreateShader(Artifact("binding-mismatch-fragment"));
        try
        {
            using IGraphicsPipeline unexpected = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        }
        catch (ArgumentException)
        {
            return;
        }

        throw new InvalidOperationException("Matching root schemas concealed incompatible material layouts behind an intermediate GPU reference.");
    }

    private static void CheckCompatibleCyclicStages(IGraphicDevice device)
    {
        using IGraphicsShader vertex = device.CreateShader(Artifact("binding-cycle-vertex"));
        using IGraphicsShader fragment = device.CreateShader(Artifact("binding-cycle-fragment"));
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
    }

    private static async Task CheckLayoutsAsync(IGraphicDevice device)
    {
        ShaderArtifact artifact = Artifact("binding-layout");
        using IGraphicsShader shader = device.CreateShader(artifact);
        using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });
        using IGraphicsBuffer<BindingVector> vectors = device.CreateShaderDataBuffer<BindingVector>(artifact, 2);
        using IGraphicsBuffer<BindingPackedVector> packed = device.CreateShaderDataBuffer<BindingPackedVector>(artifact, 2);
        using IGraphicsBuffer<BindingNestedVector> nested = device.CreateShaderDataBuffer<BindingNestedVector>(artifact, 2);
        using IGraphicsBuffer<BindingVector> vectorStaging = device.CreateShaderDataBuffer<BindingVector>(artifact, 2, MemoryPreference.Upload);
        using IGraphicsBuffer<BindingPackedVector> packedStaging = device.CreateShaderDataBuffer<BindingPackedVector>(artifact, 2, MemoryPreference.Upload);
        using IGraphicsBuffer<BindingNestedVector> nestedStaging = device.CreateShaderDataBuffer<BindingNestedVector>(artifact, 2, MemoryPreference.Upload);
        await WriteAsync(vectorStaging, [new(new(11, 12, 13)), new(new(21, 22, 23))]);
        await WriteAsync(packedStaging, [new(31, new(32, 33, 34)), new(41, new(42, 43, 44))]);
        await WriteAsync(nestedStaging, [new(new(new(51, 52, 53)), 54), new(new(new(61, 62, 63)), 64)]);
        using IGraphicsBuffer<uint> output = device.CreateBuffer<uint>(new() { Count = 22, Usage = BufferUsage.ShaderWrite | BufferUsage.CopySource });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = 22, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 4 });
        var arguments = new BindingLayoutArguments(
            table.WriteBuffer(0, vectors.SliceElements(0, 2)),
            table.WriteBuffer(1, packed.SliceElements(0, 2)),
            table.WriteBuffer(2, nested.SliceElements(0, 2)),
            table.WriteBuffer(3, output.SliceElements(0, output.Count), ShaderBufferAccess.ReadWrite));
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        RecordUpload(commands, vectorStaging, vectors);
        RecordUpload(commands, packedStaging, packed);
        RecordUpload(commands, nestedStaging, nested);
        IComputeEncoder compute = commands.BeginComputePass(new());
        compute.SetPipeline(pipeline);
        Expect<InvalidOperationException>(() => compute.Dispatch(1));
        compute.SetArguments(in arguments);
        using IArgumentTable outside = device.CreateArgumentTable(new() { BufferCapacity = 4 });
        using IGraphicsBuffer<DispatchIndirectArguments> indirect = device.CreateBuffer<DispatchIndirectArguments>(new() { Count = 1, Usage = BufferUsage.Indirect });
        compute.SetArgumentTable(outside);
        Expect<ArgumentException>(() => compute.Dispatch(1));
        Expect<ArgumentException>(() => compute.DispatchIndirect(indirect.SliceElements(0, 1)));
        outside.Dispose();
        Expect<ObjectDisposedException>(() => compute.SetArgumentTable(outside));
        Expect<ArgumentNullException>(() => compute.SetArgumentTable(null!));
        compute.SetArgumentTable(table);
        compute.Dispatch(1);
        compute.End();
        uint[] values = await ReadOutputAsync(device, commands, output, readback);
        uint[] expected = [11, 12, 13, 21, 22, 23, 31, 32, 33, 34, 41, 42, 43, 44, 51, 52, 53, 54, 61, 62, 63, 64];
        Require(values.AsSpan().SequenceEqual(expected), "Shader data vector, scalar/vector or nested member offsets and array strides do not match shader loads.");
    }

    private static async Task CheckSeparateCyclesAsync(IGraphicDevice device)
    {
        ShaderArtifact artifact = Artifact("binding-compute");
        using IGraphicsShader shader = device.CreateShader(artifact);
        using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });

        // Multiplying an element stride by the required byte alignment gives an aligned, nonzero registration.
        ulong elementOffset = device.Caps.StorageBufferOffsetAlignment;
        using IGraphicsShaderDataBuffer<BindingNode> first = device.CreateShaderDataBuffer<BindingNode>(artifact, elementOffset + 1);
        using IGraphicsShaderDataBuffer<BindingNode> second = device.CreateShaderDataBuffer<BindingNode>(artifact, elementOffset + 1);
        using IGraphicsShaderDataBuffer<BindingNode> firstStaging = device.CreateShaderDataBuffer<BindingNode>(artifact, 1, MemoryPreference.Upload);
        using IGraphicsShaderDataBuffer<BindingNode> secondStaging = device.CreateShaderDataBuffer<BindingNode>(artifact, 1, MemoryPreference.Upload);
        using IGraphicsBuffer<uint> output = device.CreateBuffer<uint>(new() { Count = 1, Usage = BufferUsage.ShaderWrite | BufferUsage.CopySource });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = 1, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 3 });
        IGpuRef<BindingNode> a = table.WriteBuffer(0, first.SliceElements(elementOffset, 1));
        IGpuRef<BindingNode> b = table.WriteBuffer(1, second.SliceElements(elementOffset, 1));
        IGpuRef<uint> result = table.WriteBuffer(2, output.SliceElements(0, 1), ShaderBufferAccess.ReadWrite);
        await WriteAsync(firstStaging, [new(3, b)]);
        await WriteAsync(secondStaging, [new(7, a)]);
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        RecordUpload(commands, firstStaging, first, elementOffset);
        RecordUpload(commands, secondStaging, second, elementOffset);
        IComputeEncoder compute = commands.BeginComputePass(new());
        compute.SetPipeline(pipeline);
        compute.SetArgumentTable(table);
        var arguments = new BindingComputeArguments(default, 0, a, result);
        compute.SetArguments(in arguments);
        compute.Dispatch(1);
        compute.End();
        uint[] values = await ReadOutputAsync(device, commands, output, readback);
        Require(values[0] == 13, "A reference stored in shader data did not follow the cycle across separate buffer allocations.");

        // Opaque GPU bytes are not traversed on the CPU; reject mixed tables at root transfer.
        using IArgumentTable outside = device.CreateArgumentTable(new() { BufferCapacity = 1 });
        IGpuRef<BindingNode> foreign = outside.WriteBuffer(0, second.SliceElements(elementOffset, 1));
        await WriteAsync(firstStaging, [new(3, foreign)]);
        using IGraphicsCommandBuffer rejected = device.CreateCommandBuffer(new());
        RecordUpload(rejected, firstStaging, first, elementOffset);
        IComputeEncoder invalid = rejected.BeginComputePass(new());
        invalid.SetPipeline(pipeline);
        invalid.SetArgumentTable(table);
        var mixedArguments = new BindingComputeArguments(default, 0, foreign, result);
        Expect<ArgumentException>(() => invalid.SetArguments(in mixedArguments));
        invalid.End();
        rejected.Finish();
    }

    private static async Task CheckRangesAsync(IGraphicDevice device, ulong allocationSize, ulong alignment)
    {
        using IGraphicsShader shader = device.CreateShader(Artifact("binding-ranges"));
        using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });
        using IGraphicsBuffer<uint> storage = device.CreateBuffer<uint>(new() { Count = allocationSize / 4, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead });
        using IGraphicsBuffer<uint> staging = device.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        using IGraphicsBuffer<uint> output = device.CreateBuffer<uint>(new() { Count = 1, Usage = BufferUsage.ShaderWrite | BufferUsage.CopySource });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = 1, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        await staging.MapAsync();
        staging.CopyFrom([11, 13, 17, 19, 23, 29, 31, 37]);
        staging.Unmap();
        ulong firstOffset = alignment / 4;
        ulong secondOffset = alignment / 2;
        using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 3 });
        IGpuRef<uint> first = table.WriteBuffer(0, storage.SliceElements(firstOffset, 4));
        IGpuRef<uint> second = table.WriteBuffer(1, storage.SliceElements(secondOffset, 4));
        var arguments = new BindingRangeArguments(first.GetElement(1), second.GetElement(2), table.WriteBuffer(2, output.SliceElements(0, 1), ShaderBufferAccess.ReadWrite));
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = staging.SliceElements(0, 8), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(staging.SliceElements(0, 4), storage.SliceElements(firstOffset, 4));
        commands.CopyBuffer(staging.SliceElements(4, 4), storage.SliceElements(secondOffset, 4));
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = storage.SliceElements(firstOffset, 4), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = storage.SliceElements(secondOffset, 4), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
        IComputeEncoder compute = commands.BeginComputePass(new());
        compute.SetPipeline(pipeline);
        compute.SetArgumentTable(table);
        compute.SetArguments(in arguments);
        compute.Dispatch(1);
        compute.End();
        uint[] values = await ReadOutputAsync(device, commands, output, readback);
        Require(values[0] == 44, "Separate registered ranges or their selected element offsets did not resolve within the backing allocation.");
    }

    private static async Task WriteAsync<T>(IGraphicsBuffer<T> staging, T[] values)
        where T : unmanaged
    {
        await staging.MapAsync();
        staging.CopyFrom(values);
        staging.Unmap();
    }

    private static void RecordUpload<T>(IGraphicsCommandBuffer commands, IGraphicsBuffer<T> staging, IGraphicsBuffer<T> gpu, ulong destinationOffset = 0)
        where T : unmanaged
    {
        commands.Barrier(new BufferBarrierDesc<T> { Buffer = staging.SliceElements(0, staging.Count), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(staging.SliceElements(0, staging.Count), gpu.SliceElements(destinationOffset, staging.Count));
        commands.Barrier(new BufferBarrierDesc<T> { Buffer = gpu.SliceElements(destinationOffset, staging.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
    }

    private static async Task WriteAsync<T>(IGraphicsShaderDataBuffer<T> staging, T[] values)
        where T : struct, IShaderArguments
    {
        await staging.MapAsync();
        staging.CopyFrom(values);
        staging.Unmap();
    }

    private static void RecordUpload<T>(IGraphicsCommandBuffer commands, IGraphicsShaderDataBuffer<T> staging, IGraphicsShaderDataBuffer<T> gpu, ulong destinationOffset = 0)
        where T : struct, IShaderArguments
    {
        commands.Barrier(new ShaderDataBufferBarrierDesc<T> { Buffer = staging.SliceElements(0, staging.Count), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(staging.SliceElements(0, staging.Count), gpu.SliceElements(destinationOffset, staging.Count));
        commands.Barrier(new ShaderDataBufferBarrierDesc<T> { Buffer = gpu.SliceElements(destinationOffset, staging.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
    }

    private static async Task<uint[]> ReadOutputAsync(IGraphicDevice device, IGraphicsCommandBuffer commands, IGraphicsBuffer<uint> output, IGraphicsBuffer<uint> readback)
    {
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = output.SliceElements(0, output.Count), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(output.SliceElements(0, output.Count), readback.SliceElements(0, readback.Count));
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        Console.WriteLine("Shader binding regression: submitted; waiting for GPU.");
        await submission.WaitAsync();
        Console.WriteLine("Shader binding regression: GPU complete; mapping readback.");
        await readback.MapAsync();
        uint[] values = new uint[checked((int)readback.Count)];
        readback.CopyTo(values);
        readback.Unmap();
        Console.WriteLine("Shader binding regression: readback completed.");
        return values;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
```

## BindingVector

<!-- lumyte:declarations -->
```csharp
using System.Numerics;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks the element stride of a three-component shader value.</summary>
/// <param name="Value">The vector payload.</param>
public readonly record struct BindingVector(Vector3 Value);
```

## BufferExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises buffer allocation and explicit CPU access through the common API.</summary>
public static class BufferExercise
{
    /// <summary>Checks typed layouts, mapping, CPU copies, range failures and resource lifetime.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>A report after all checks pass.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        BufferLayout<uint> words = device.GetBufferLayout<uint>();
        Require(words.ElementSizeInBytes == 4 && words.GetSizeInBytes(3) == 12, "UInt32 layout is incorrect.");
        BufferLayout<Triple> triples = device.GetBufferLayout<Triple>();
        Require(triples.ElementStrideInBytes == 12 && triples.GetSizeInBytes(3) == 36, "Struct layout was padded.");
        BufferLayout<byte> bytes = device.GetBufferLayout<byte>();
        Require(bytes.CopyCountAlignment == bytes.CopySizeAlignmentInBytes, "Byte copy alignment is incorrect.");
        Require((words.CopyCountAlignment * words.ElementStrideInBytes) % words.CopySizeAlignmentInBytes == 0, "Element copy alignment is incorrect.");
        Expect<OverflowException>(() => words.GetSizeInBytes(ulong.MaxValue));
        Expect<ArgumentException>(() => device.CreateBuffer(new BufferDesc<uint> { Count = 0, Usage = BufferUsage.CopySource }));

        using IGraphicsBuffer<uint> upload = device.CreateBuffer(new BufferDesc<uint> { Count = 16, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        Require(upload.Count == 16 && upload.SizeInBytes == 64, "Allocation size was changed.");
        uint[] source = [11, 22, 33, 44];
        Expect<InvalidOperationException>(() => upload.CopyFrom(source));
        Expect<ArgumentOutOfRangeException>(() => upload.SliceElements(16, 1));
        Expect<ArgumentOutOfRangeException>(() => upload.SliceElements(ulong.MaxValue, 1));
        Expect<ArgumentException>(() => default(BufferSlice<uint>).CopyFrom(source));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await ExpectAsync<OperationCanceledException>(() => upload.MapAsync(cancellation.Token));
        Require(!upload.IsMapped, "A canceled request retained a mapping.");
        await upload.MapAsync();
        Require(upload.IsMapped, "Mapping did not complete.");
        upload.CopyFrom(source);
        BufferSlice<uint> slice = upload.SliceElements(3, 2);
        Require(slice.OffsetInBytes == 12 && slice.SizeInBytes == 8, "Slice byte range is incorrect.");
        slice.CopyFrom(source.AsSpan(0, 2));
        Expect<ArgumentException>(() => slice.CopyFrom(source));
        Expect<InvalidOperationException>(() => slice.CopyTo(source));
        await ExpectAsync<InvalidOperationException>(() => upload.MapAsync());
        upload.Unmap();
        Expect<InvalidOperationException>(() => upload.CopyFrom(source));
        await upload.MapAsync();
        upload.CopyFrom([]);
        upload.Unmap();

        using IGraphicsBuffer<byte> byteUpload = device.CreateBuffer(new BufferDesc<byte> { Count = 8, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        await byteUpload.MapAsync();
        byteUpload.SliceElements(1, 3).CopyFrom([1, 2, 3]);
        byteUpload.Unmap();

        using IGraphicsBuffer<Triple> storage = device.CreateBuffer(new BufferDesc<Triple> { Count = 3, Usage = BufferUsage.ShaderRead });
        Require(storage.SizeInBytes == 36 && storage.Count == 3, "Raw struct allocation was rounded.");
        await ExpectAsync<InvalidOperationException>(() => storage.MapAsync());

        using IGraphicsBuffer<uint> readback = device.CreateBuffer(new BufferDesc<uint> { Count = 8, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        uint[] destination = Enumerable.Repeat(0xAABBCCDDU, 10).ToArray();
        Expect<InvalidOperationException>(() => readback.CopyTo(destination));
        await readback.MapAsync();
        readback.SliceElements(1, 3).CopyTo(destination);
        Require(destination.Skip(3).All(value => value == 0xAABBCCDDU), "Readback changed bytes outside its destination range.");
        Expect<ArgumentException>(() => readback.CopyTo(destination.AsSpan(0, 1)));
        Expect<InvalidOperationException>(() => readback.CopyFrom(source));
        readback.Unmap();

        BufferSlice<uint> stale = upload.SliceElements(0, 1);
        upload.Dispose();
        upload.Dispose();
        Expect<ObjectDisposedException>(() => stale.CopyFrom([1]));
        Expect<ObjectDisposedException>(() => upload.SliceElements(0, 1));
        return "Buffer checks passed: typed sizes, explicit mapping, CPU copies, ranges and lifetime.";
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private static async Task ExpectAsync<TException>(Func<ValueTask> action)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private readonly record struct Triple(uint X, uint Y, uint Z);
}
```

## CapsDisplay

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Displays device capabilities using only the common graphics API.</summary>
public static class CapsDisplay
{
    /// <summary>Checks the capability snapshot and formats its values.</summary>
    /// <param name="device">The device to inspect.</param>
    /// <returns>The formatted capability values.</returns>
    public static string Describe(IGraphicDevice device)
    {
        DeviceCaps caps = device.Caps;
        if (!ReferenceEquals(caps, device.Caps))
        {
            throw new InvalidOperationException("Caps must return the same snapshot.");
        }

        if (caps.MaxBufferSize == 0 || caps.MaxTextureDimension2D == 0 || caps.MaxTextureArrayLayers == 0 || caps.MaxComputeInvocationsPerWorkgroup == 0)
        {
            throw new InvalidOperationException("A graphics and compute device must report usable limits.");
        }

        return $"ShaderTarget: {caps.ShaderTarget}\n" +
            $"Features: {caps.Features}\n" +
            $"MaxBufferSize: {caps.MaxBufferSize} bytes\n" +
            $"MaxStorageBufferBindingSize: {caps.MaxStorageBufferBindingSize} bytes\n" +
            $"MaxTextureDimension2D: {caps.MaxTextureDimension2D} texels\n" +
            $"MaxTextureArrayLayers: {caps.MaxTextureArrayLayers} layers\n" +
            $"MaxColorAttachments: {caps.MaxColorAttachments}\n" +
            $"MaxSampledTexturesPerStage: {caps.MaxSampledTexturesPerStage}\n" +
            $"MaxSamplersPerStage: {caps.MaxSamplersPerStage}\n" +
            $"MaxSamplerAnisotropy: {caps.MaxSamplerAnisotropy}\n" +
            $"MaxUniformBuffersPerStage: {caps.MaxUniformBuffersPerStage}\n" +
            $"MaxStorageBuffersPerStage: {caps.MaxStorageBuffersPerStage}\n" +
            $"MaxComputeInvocationsPerWorkgroup: {caps.MaxComputeInvocationsPerWorkgroup}\n" +
            $"CopyBufferOffsetAlignment: {caps.CopyBufferOffsetAlignment} bytes\n" +
            $"CopyBufferSizeAlignment: {caps.CopyBufferSizeAlignment} bytes\n" +
            $"CopyBytesPerRowAlignment: {caps.CopyBytesPerRowAlignment} bytes\n" +
            $"StorageBufferOffsetAlignment: {caps.StorageBufferOffsetAlignment} bytes";
    }
}
```

## CommandExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises GPU copies, explicit dependencies and pass scopes through common APIs.</summary>
public static class CommandExercise
{
    private static readonly BarrierScope _hostWrite = new(PipelineStage.Host, ResourceAccess.HostWrite);
    private static readonly BarrierScope _hostRead = new(PipelineStage.Host, ResourceAccess.HostRead);
    private static readonly BarrierScope _copyRead = new(PipelineStage.Copy, ResourceAccess.CopyRead);
    private static readonly BarrierScope _copyWrite = new(PipelineStage.Copy, ResourceAccess.CopyWrite);
    private static readonly BarrierScope _colorWrite = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);

    /// <summary>Verifies upload, partial copies, padded layered texture copies, clear and command lifetime.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>The report after exact GPU readback and rejection checks succeed.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        await CheckBuffersAsync(device);
        await CheckQueueCompletionDisposalAsync(device);
        foreach (TextureFormat format in Enum.GetValues<TextureFormat>())
        {
            if (format is not (TextureFormat.Depth32Float or TextureFormat.Depth24Stencil8))
            {
                await CheckTexturesAsync(device, format);
                await CheckClearAsync(device, format);
            }
        }

        return "Command checks passed: GPU buffer copy, padded mip/layer copies, clear, pass scope, submission and caller-managed completion.";
    }

    private static async Task CheckBuffersAsync(IGraphicDevice device)
    {
        uint[] values = [11, 22, 33, 44, 55, 66, 77, 88];
        using IGraphicsBuffer<uint> upload = device.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        using IGraphicsBuffer<uint> gpu = device.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        Expect<InvalidOperationException>(() => device.Queue.Submit([commands]));
        Expect<ArgumentException>(() => device.Queue.Submit([]));
        await upload.MapAsync();
        upload.CopyFrom(values);
        Expect<InvalidOperationException>(() => commands.CopyBuffer(upload.SliceElements(0, 8), gpu.SliceElements(0, 8)));
        upload.Unmap();
        Expect<ArgumentException>(() => commands.Barrier(new MemoryBarrierDesc { Before = new(PipelineStage.Host, ResourceAccess.CopyRead), After = _copyRead }));
        Expect<ArgumentException>(() => commands.Barrier(new BufferBarrierDesc<uint> { Buffer = upload.SliceElements(0, 8), Before = _copyRead, After = _copyWrite }));
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = upload.SliceElements(0, 8), Before = _hostWrite, After = _copyRead });
        Expect<ArgumentException>(() => commands.CopyBuffer(upload.SliceElements(0, 8), readback.SliceElements(0, 4)));
        Expect<ArgumentException>(() => commands.CopyBuffer(gpu.SliceElements(0, 4), gpu.SliceElements(4, 4)));
        commands.CopyBuffer(upload.SliceElements(0, 8), gpu.SliceElements(0, 8));
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = gpu.SliceElements(0, 8), Before = _copyWrite, After = _copyRead });
        commands.CopyBuffer(gpu.SliceElements(2, 4), readback.SliceElements(0, 4));
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = readback.SliceElements(0, 4), Before = _copyWrite, After = _hostRead });
        IComputeEncoder compute = commands.BeginComputePass(new());
        Expect<InvalidOperationException>(commands.Finish);
        Expect<InvalidOperationException>(() => commands.CopyBuffer(upload.SliceElements(0, 8), gpu.SliceElements(0, 8)));
        compute.End();
        Expect<InvalidOperationException>(compute.End);
        commands.Finish();
        Require(commands.State == CommandBufferState.Executable, "Finish did not finalize recording.");
        Expect<InvalidOperationException>(commands.Finish);
        var submitted = new List<IGraphicsCommandBuffer> { commands };
        using IGraphicsSubmission submission = device.Queue.Submit(submitted);
        submitted.Clear();

        // Completion is acknowledged by Status or WaitAsync; observing Pending cannot freeze GPU progress.
        Require(commands.State == CommandBufferState.Submitted, "Submit did not mark the commands as submitted.");
        Expect<InvalidOperationException>(() => device.Queue.Submit([commands]));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try
        {
            await submission.WaitAsync(canceled.Token);
            throw new InvalidOperationException("A canceled wait was accepted.");
        }
        catch (OperationCanceledException)
        {
            // Waiting is canceled without canceling the GPU submission.
        }

        await submission.WaitAsync();
        Require(submission.Status == SubmissionStatus.Completed && commands.State == CommandBufferState.Completed, "Submission did not complete.");
        await readback.MapAsync();
        uint[] actual = new uint[4];
        readback.CopyTo(actual);
        readback.Unmap();
        Require(actual.AsSpan().SequenceEqual(values.AsSpan(2, 4)), "Partial buffer GPU copy changed the bytes.");
    }

    private static async Task CheckQueueCompletionDisposalAsync(IGraphicDevice device)
    {
        uint[] expected = [13, 29, 47, 71];
        using IGraphicsBuffer<uint> upload = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        using IGraphicsBuffer<uint> gpu = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        await upload.MapAsync();
        upload.CopyFrom(expected);
        upload.Unmap();

        using IGraphicsCommandBuffer first = device.CreateCommandBuffer(new());
        first.Barrier(new BufferBarrierDesc<uint> { Buffer = upload.SliceElements(0, 4), Before = _hostWrite, After = _copyRead });
        first.CopyBuffer(upload.SliceElements(0, 4), gpu.SliceElements(0, 4));
        first.Finish();
        using IGraphicsSubmission firstSubmission = device.Queue.Submit([first]);

        using IGraphicsCommandBuffer second = device.CreateCommandBuffer(new());
        second.Barrier(new BufferBarrierDesc<uint> { Buffer = gpu.SliceElements(0, 4), Before = _copyWrite, After = _copyRead });
        second.CopyBuffer(gpu.SliceElements(0, 4), readback.SliceElements(0, 4));
        second.Barrier(new BufferBarrierDesc<uint> { Buffer = readback.SliceElements(0, 4), Before = _copyWrite, After = _hostRead });
        second.Finish();
        using IGraphicsSubmission secondSubmission = device.Queue.Submit([second]);
        await secondSubmission.WaitAsync();

        // The later submission's completion also establishes completion of the earlier queue work.
        // The caller can release its command buffer without first querying its own submission.
        first.Dispose();
        Require(first.State == CommandBufferState.Disposed, "A command buffer could not be released after later queue work completed.");
        Require(firstSubmission.Status == SubmissionStatus.Completed, "Earlier queue work did not complete before the later submission.");
        Require(first.State == CommandBufferState.Disposed, "A completion query changed the disposed command state.");
        await firstSubmission.WaitAsync();
        first.Dispose();
        Require(first.State == CommandBufferState.Disposed, "Waiting for completion revived a disposed command buffer.");

        await readback.MapAsync();
        uint[] actual = new uint[4];
        readback.CopyTo(actual);
        readback.Unmap();
        Require(actual.AsSpan().SequenceEqual(expected), "Dependent submissions did not preserve the uploaded values.");
    }

    private static async Task CheckTexturesAsync(IGraphicDevice device, TextureFormat format)
    {
        TextureCopyLayout constraints = device.GetTextureCopyLayout(format);
        uint rowBytes = 3 * constraints.BytesPerTexel;
        uint pitch = checked(((rowBytes + constraints.BytesPerRowAlignment - 1) / constraints.BytesPerRowAlignment) * constraints.BytesPerRowAlignment);
        uint rows = 3;
        while (((ulong)rows * pitch) % constraints.BufferOffsetAlignmentInBytes != 0)
        {
            rows++;
        }

        uint offset = checked((uint)constraints.BufferOffsetAlignmentInBytes);
        uint bytes = checked(offset + (pitch * rows * 2));
        byte[] expected = new byte[bytes];
        for (uint layer = 0; layer < 2; layer++)
        {
            for (uint y = 0; y < 2; y++)
            {
                for (uint x = 0; x < rowBytes; x++)
                {
                    expected[offset + (layer * rows * pitch) + (y * pitch) + x] = checked((byte)(1 + (layer * 50) + (y * rowBytes) + x));
                }
            }
        }

        using IGraphicsBuffer<byte> upload = device.CreateBuffer<byte>(new() { Count = bytes, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = bytes, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        var desc = new TextureDesc { Width = 8, Height = 8, MipLevels = 2, ArrayLayers = 3, Format = format, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination };
        using IGraphicsTexture source = device.CreateTexture(desc);
        using IGraphicsTexture destination = device.CreateTexture(desc);
        var sourceRegion = new TextureCopyRegion { Texture = source, MipLevel = 1, OriginX = 1, OriginY = 1, Width = 3, Height = 2, BaseArrayLayer = 1, ArrayLayerCount = 2 };
        TextureCopyRegion destinationRegion = sourceRegion with { Texture = destination, OriginX = 0, OriginY = 0 };
        var sourceLayout = new BufferTextureCopyLayout { Buffer = upload.SliceElements(offset, bytes - offset), BytesPerRow = pitch, RowsPerImage = rows };
        BufferTextureCopyLayout destinationLayout = sourceLayout with { Buffer = readback.SliceElements(offset, bytes - offset) };
        await upload.MapAsync();
        upload.CopyFrom(expected);
        upload.Unmap();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        Expect<ArgumentException>(() => commands.Barrier(new TextureBarrierDesc { Texture = source, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.Present, Before = default, After = default }));
        Transition(commands, source, new(1, 1, 1, 2), TextureState.Undefined, TextureState.CopyDestination, default, _copyWrite);
        Transition(commands, destination, new(1, 1, 1, 2), TextureState.Undefined, TextureState.CopyDestination, default, _copyWrite);
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = upload.SliceElements(0, bytes), Before = _hostWrite, After = _copyRead });
        Expect<ArgumentException>(() => commands.CopyBufferToTexture(sourceLayout with { BytesPerRow = 1 }, sourceRegion));
        if (format == TextureFormat.Rgba16Float)
        {
            Expect<ArgumentException>(() => commands.CopyBufferToTexture(sourceLayout with { Buffer = upload.SliceElements(4, bytes - 4) }, sourceRegion));
            Expect<ArgumentException>(() => commands.CopyBufferToTexture(sourceLayout with { BytesPerRow = pitch + 4 }, sourceRegion));
        }

        commands.CopyBufferToTexture(sourceLayout, sourceRegion);
        Transition(commands, source, new(1, 1, 1, 2), TextureState.CopyDestination, TextureState.CopySource, _copyWrite, _copyRead);
        commands.CopyTexture(sourceRegion, destinationRegion);
        Transition(commands, destination, new(1, 1, 1, 2), TextureState.CopyDestination, TextureState.CopySource, _copyWrite, _copyRead);
        commands.CopyTextureToBuffer(destinationRegion, destinationLayout);
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, bytes), Before = _copyWrite, After = _hostRead });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] actual = new byte[bytes];
        readback.CopyTo(actual);
        readback.Unmap();
        for (uint layer = 0; layer < 2; layer++)
        {
            for (uint y = 0; y < 2; y++)
            {
                int start = checked((int)(offset + (layer * rows * pitch) + (y * pitch)));
                Require(actual.AsSpan(start, checked((int)rowBytes)).SequenceEqual(expected.AsSpan(start, checked((int)rowBytes))), "Layered partial texture GPU copy changed the texels.");
            }
        }
    }

    private static async Task CheckClearAsync(IGraphicDevice device, TextureFormat format)
    {
        TextureCopyLayout layout = device.GetTextureCopyLayout(format);
        uint pitch = Math.Max(layout.BytesPerRowAlignment, 4 * layout.BytesPerTexel);
        byte[] pixel = format switch
        {
            TextureFormat.R8Unorm => [255],
            TextureFormat.Rg8Unorm => [255, 0],
            TextureFormat.R16Float => [0, 60],
            TextureFormat.Rg16Float => [0, 60, 0, 0],
            TextureFormat.Rgba16Float => [0, 60, 0, 0, 0, 0, 0, 60],
            TextureFormat.Rgb10A2Unorm => [255, 3, 0, 192],
            TextureFormat.Bgra8Unorm or TextureFormat.Bgra8Srgb => [0, 0, 255, 255],
            _ => [255, 0, 0, 255],
        };
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 3, Format = format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * 3, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        Transition(commands, texture, new(0, 1, 0, 1), TextureState.Undefined, TextureState.ColorAttachment, default, _colorWrite);
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(1, 0, 0, 1) }] });
        Expect<InvalidOperationException>(() => commands.Barrier(new MemoryBarrierDesc { Before = _colorWrite, After = _copyRead }));
        render.End();
        Expect<InvalidOperationException>(render.End);
        Transition(commands, texture, new(0, 1, 0, 1), TextureState.ColorAttachment, TextureState.CopySource, _colorWrite, _copyRead);
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = 4, Height = 3 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = 3 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = _copyWrite, After = _hostRead });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] actual = new byte[checked((int)readback.Count)];
        readback.CopyTo(actual);
        readback.Unmap();
        for (uint y = 0; y < 3; y++)
        {
            for (uint x = 0; x < 4; x++)
            {
                uint index = (y * pitch) + (x * layout.BytesPerTexel);
                Require(actual.AsSpan(checked((int)index), pixel.Length).SequenceEqual(pixel), "Render pass clear/store did not preserve the exact red pixels.");
            }
        }
    }

    private static void Transition(IGraphicsCommandBuffer commands, IGraphicsTexture texture, TextureSubresourceRange range, TextureState before, TextureState after, BarrierScope beforeScope, BarrierScope afterScope) =>
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = range, BeforeState = before, AfterState = after, Before = beforeScope, After = afterScope });

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
```

## GraphicsExercises

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Backend-independent catalog of GPU exercises shared by native and browser hosts.</summary>
public static class GraphicsExercises
{
    /// <summary>Gets the focused exercises, in suite execution order.</summary>
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly(new[] { "buffers", "textures", "samplers", "arguments", "shaders", "commands", "pipelines", "bindings", "advanced", "semaphores", "render-graph" });

    /// <summary>Runs one exercise or the complete contract suite.</summary>
    /// <param name="device">Device owned by the calling host.</param>
    /// <param name="name">Exercise name, caps, or suite.</param>
    /// <param name="report">Receives individual results as they complete.</param>
    /// <returns>Completion of all selected exercises.</returns>
    public static async Task RunAsync(IGraphicDevice device, string name, Action<string> report)
    {
        if (name == "suite")
        {
            foreach (string exercise in Names)
            {
                await RunAsync(device, exercise, report);
            }

            return;
        }

        string result = name switch
        {
            "caps" => CapsDisplay.Describe(device),
            "buffers" => await BufferExercise.RunAsync(device),
            "textures" => TextureExercise.Run(device),
            "samplers" => SamplerExercise.Run(device),
            "arguments" => ArgumentTableExercise.Run(device),
            "shaders" => ShaderExercise.Run(device),
            "commands" => await CommandExercise.RunAsync(device),
            "pipelines" => await PipelineExercise.RunAsync(device),
            "bindings" => await ShaderBindingExercise.RunAsync(device),
            "advanced" => await AdvancedCommandExercise.RunAsync(device),
            "semaphores" => await SemaphoreExercise.RunAsync(device),
            "render-graph" => await RenderGraphExercise.RunAsync(device),
            _ => throw new ArgumentException($"Unknown graphics exercise: {name}", nameof(name)),
        };
        report(result);
    }
}
```

## IndirectComputeArguments

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Supplies the command and output storage for GPU-generated dispatch.</summary>
public partial record struct IndirectComputeArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="IndirectComputeArguments"/> structure.</summary>
    /// <param name="command">The writable dispatch command.</param>
    /// <param name="output">The writable execution result.</param>
    public IndirectComputeArguments(IGpuRef<DispatchIndirectArguments> command, IGpuRef<uint> output)
    {
        _data = default;
        Command = command;
        Output = output;
    }

    /// <summary>Gets or sets the shader Command value.</summary>
    public IGpuRef<DispatchIndirectArguments> Command { get; set; }

    /// <summary>Gets or sets the shader Output value.</summary>
    public IGpuRef<uint> Output { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Command;
        public ShaderReferenceSlot Output;
    }
}
```

## IndirectExecuteArguments

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Supplies writable results for the indirect compute consumer.</summary>
public partial record struct IndirectExecuteArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="IndirectExecuteArguments"/> structure.</summary>
    /// <param name="output">The writable execution result.</param>
    public IndirectExecuteArguments(IGpuRef<uint> output)
    {
        _data = default;
        Output = output;
    }

    /// <summary>Gets or sets the shader Output value.</summary>
    public IGpuRef<uint> Output { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Output;
    }
}
```

## MultiSurfaceExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks independent presentation targets sharing one device exclusively through common APIs.</summary>
public static class MultiSurfaceExercise
{
    /// <summary>Draws to two targets, then closes the first while continuing to use the second.</summary>
    /// <param name="device">The shared device and queue.</param>
    /// <param name="first">The owned first surface; this test disposes it after releasing its swapchain.</param>
    /// <param name="second">The caller-owned second surface, which remains valid on return.</param>
    /// <returns>The multi-target verification report.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device, IGraphicsSurface first, IGraphicsSurface second)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (ReferenceEquals(first, second))
        {
            throw new ArgumentException("Supply two independent presentation targets.");
        }

        SwapchainDesc firstDesc = Configuration(first, 8, 6);
        SwapchainDesc secondDesc = Configuration(second, 5, 9);
        using IGraphicsSwapchain firstSwapchain = first.CreateSwapchain(firstDesc);
        using IGraphicsSwapchain secondSwapchain = second.CreateSwapchain(secondDesc);
        Console.WriteLine("Multiple surfaces: acquiring both targets before submission.");
        using (RecordedFrame a = await RecordAsync(device, firstSwapchain, new(1, 0, 0, 1)))
        {
            using RecordedFrame b = await RecordAsync(device, secondSwapchain, new(0, 1, 0, 1));
            Require(!ReferenceEquals(a.Frame.Texture, b.Frame.Texture), "Independent targets shared one acquired image.");
            using IGraphicsSubmission submission = device.Queue.Submit(new QueueSubmitDesc
            {
                CommandBuffers = [a.Commands, b.Commands],
                WaitSemaphores = [a.Wait, b.Wait],
                SignalSemaphores = [a.Rendered, b.Rendered],
            });
            Present(b);
            Present(a);
            await a.Frame.WaitForReleaseAsync();
            await b.Frame.WaitForReleaseAsync();
            await submission.WaitAsync();
            await a.CheckPixelsAsync();
            await b.CheckPixelsAsync();
        }

        Console.WriteLine("Multiple surfaces: resizing the first while the second image remains acquired.");
        using (RecordedFrame b = await RecordAsync(device, secondSwapchain, new(0, 0, 1, 1)))
        {
            SwapchainDesc resized = Configuration(first, 11, 4);
            firstSwapchain.Reconfigure(resized);
            Require(secondSwapchain.Configuration == secondDesc && b.Frame.Status == SurfaceFrameStatus.Acquired, "Resizing one target changed the other target.");
            using RecordedFrame a = await RecordAsync(device, firstSwapchain, new(1, 1, 1, 1));
            using IGraphicsSubmission submittedA = Submit(device, a);
            Present(a);
            using IGraphicsSubmission submittedB = Submit(device, b);
            Present(b);
            await a.Frame.WaitForReleaseAsync();
            await b.Frame.WaitForReleaseAsync();
            await submittedA.WaitAsync();
            await submittedB.WaitAsync();
            await a.CheckPixelsAsync();
            await b.CheckPixelsAsync();
        }

        Console.WriteLine("Multiple surfaces: closing the first while the second image remains acquired.");
        using (RecordedFrame b = await RecordAsync(device, secondSwapchain, new(1, 0, 0, 1)))
        {
            firstSwapchain.Dispose();
            first.Dispose();
            Expect<ObjectDisposedException>(() => first.GetCapabilities());
            Require(b.Frame.Status == SurfaceFrameStatus.Acquired && secondSwapchain.Configuration == secondDesc, "Closing one target invalidated the other target.");
            using IGraphicsSubmission submission = Submit(device, b);
            Present(b);
            await b.Frame.WaitForReleaseAsync();
            await submission.WaitAsync();
            await b.CheckPixelsAsync();
        }

        secondSwapchain.Reconfigure(Configuration(second, 7, 3));
        using (RecordedFrame b = await RecordAsync(device, secondSwapchain, new(0, 1, 0, 1)))
        {
            using IGraphicsSubmission submission = Submit(device, b);
            Present(b);
            await b.Frame.WaitForReleaseAsync();
            await submission.WaitAsync();
            await b.CheckPixelsAsync();
        }

        return "Multiple surface checks passed: simultaneous acquisition, distinct pixel results, shared and independent submissions, separate presentation signals, independent resize/close and surviving-target rendering.";
    }

    private static SwapchainDesc Configuration(IGraphicsSurface surface, uint width, uint height)
    {
        SurfaceCapabilities caps = surface.GetCapabilities();
        return new()
        {
            Width = caps.CurrentWidth ?? width,
            Height = caps.CurrentHeight ?? height,
            Format = caps.Formats.Contains(TextureFormat.Rgba8Unorm) ? TextureFormat.Rgba8Unorm : TextureFormat.Bgra8Unorm,
            Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource,
        };
    }

    private static async Task<RecordedFrame> RecordAsync(IGraphicDevice device, IGraphicsSwapchain swapchain, ClearColor clear)
    {
        IGraphicsSemaphore acquired = device.CreateSemaphore();
        IGraphicsSemaphore rendered = device.CreateSemaphore();
        SurfaceAcquireResult result = await swapchain.AcquireNextFrameAsync(acquired);
        IGraphicsSurfaceFrame frame = result.Frame ?? throw new InvalidOperationException($"Presentation target acquisition failed: {result.Status}.");
        IGraphicsTexture texture = frame.Texture;
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = checked((((texture.Width * 4) + alignment - 1) / alignment) * alignment);
        IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = checked(pitch * texture.Height), Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        IGraphicsTextureView view = texture.CreateView();
        IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = clear }] });
        render.End();
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = texture.Width, Height = texture.Height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = texture.Height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopySource, AfterState = TextureState.Present, Before = copy, After = default });
        commands.Finish();
        byte[] pixel = [checked((byte)(clear.Red * 255)), checked((byte)(clear.Green * 255)), checked((byte)(clear.Blue * 255)), checked((byte)(clear.Alpha * 255))];
        if (texture.Format == TextureFormat.Bgra8Unorm)
        {
            (pixel[0], pixel[2]) = (pixel[2], pixel[0]);
        }

        return new(frame, acquired, rendered, readback, view, commands, pitch, pixel);
    }

    private static IGraphicsSubmission Submit(IGraphicDevice device, RecordedFrame frame) => device.Queue.Submit(new QueueSubmitDesc
    {
        CommandBuffers = [frame.Commands],
        WaitSemaphores = [frame.Wait],
        SignalSemaphores = [frame.Rendered],
    });

    private static void Present(RecordedFrame frame) => Require(frame.Frame.Present([frame.Rendered]) is SurfaceStatus.Success or SurfaceStatus.Suboptimal, "Presentation failed for one target.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private sealed class RecordedFrame(IGraphicsSurfaceFrame frame, IGraphicsSemaphore acquired, IGraphicsSemaphore rendered, IGraphicsBuffer<byte> readback, IGraphicsTextureView view, IGraphicsCommandBuffer commands, uint pitch, byte[] pixel) : IDisposable
    {
        public IGraphicsSurfaceFrame Frame => frame;

        public IGraphicsSemaphore Rendered => rendered;

        public SemaphoreWaitDesc Wait { get; } = new() { Semaphore = acquired, Stages = PipelineStage.AllCommands };

        public IGraphicsCommandBuffer Commands => commands;

        public async Task CheckPixelsAsync()
        {
            await readback.MapAsync();
            byte[] bytes = new byte[checked((int)readback.Count)];
            readback.CopyTo(bytes);
            readback.Unmap();
            for (uint y = 0; y < frame.Texture.Height; y++)
            {
                for (uint x = 0; x < frame.Texture.Width; x++)
                {
                    Require(bytes.AsSpan(checked((int)((y * pitch) + (x * 4))), 4).SequenceEqual(pixel), "One presentation target read back another target's color or incorrect pixels.");
                }
            }
        }

        public void Dispose()
        {
            view.Dispose();
            commands.Dispose();
            frame.Dispose();
            readback.Dispose();
            acquired.Dispose();
            rendered.Dispose();
        }
    }
}
```

## PipelineBenchmark

<!-- lumyte:declarations -->
```csharp
using System.Diagnostics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Measures identical pipeline workloads using only common graphics APIs.</summary>
public static class PipelineBenchmark
{
    /// <summary>Measures first-use and repeated draw recording separately from submission completion.</summary>
    /// <param name="device">The backend device configured by the caller.</param>
    /// <param name="drawCount">The number of repeated draws.</param>
    /// <returns>CPU wall-clock timings in milliseconds.</returns>
    public static async Task<PipelineBenchmarkResult> RunAsync(IGraphicDevice device, int drawCount = 200)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(drawCount);
        using IGraphicsShader vertex = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PipelineBenchmark).Assembly, "Lumyte.Shaders.fullscreen-vertex.lshader"));
        using IGraphicsShader fragment = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PipelineBenchmark).Assembly, "Lumyte.Shaders.color-fragment.lshader"));
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
        render.SetPipeline(pipeline);
        render.SetRenderState(GraphicsRenderStateDesc.ForColorTargets(1));
        render.SetDynamicState(new(0, 0, 8, 8, 0, 1), new(0, 0, 8, 8));
        long start = Stopwatch.GetTimestamp();
        render.Draw(3);
        double firstDraw = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        start = Stopwatch.GetTimestamp();
        for (int i = 0; i < drawCount; i++)
        {
            render.Draw(3);
        }

        double repeatedDraws = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        render.End();
        commands.Finish();
        start = Stopwatch.GetTimestamp();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        double completion = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        start = Stopwatch.GetTimestamp();
        pipeline.Dispose();
        double destruction = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return new(drawCount, firstDraw, repeatedDraws, completion, destruction);
    }
}
```

## PipelineBenchmarkResult

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Graphics.Samples;

/// <summary>CPU wall-clock timings for the pipeline comparison workload.</summary>
/// <param name="DrawCount">The repeated draw count, excluding the first draw.</param>
/// <param name="FirstDrawMilliseconds">First draw recording including first pipeline creation.</param>
/// <param name="RepeatedDrawsMilliseconds">Repeated recording including pipeline resolution or creation.</param>
/// <param name="CompletionMilliseconds">Submission through GPU completion, including CPU scheduling.</param>
/// <param name="DestructionMilliseconds">Program disposal including native pipeline destruction.</param>
public sealed record PipelineBenchmarkResult(int DrawCount, double FirstDrawMilliseconds, double RepeatedDrawsMilliseconds, double CompletionMilliseconds, double DestructionMilliseconds);
```

## PipelineExercise

<!-- lumyte:declarations -->
```csharp
using System.Buffers.Binary;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises pipeline reuse and exact draw state solely through common APIs.</summary>
public static class PipelineExercise
{
    /// <summary>Draws with one program across formats and blend states, then dispatches compute.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>The report after GPU readback and explicit completion pass.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        using IGraphicsShader vertex = Load(device, "fullscreen-vertex");
        using IGraphicsShader fragment = Load(device, "color-fragment");
        using IGraphicsShader compute = Load(device, "empty-compute");
        Expect<ArgumentException>(() => device.CreateGraphicsPipeline(new() { VertexShader = fragment }));
        Expect<ArgumentException>(() => device.CreateComputePipeline(new() { ComputeShader = vertex }));
        using IGraphicsShader bound = Load(device, "increment");
        Expect<NotSupportedException>(() => device.CreateComputePipeline(new() { ComputeShader = bound }));
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        using IGraphicsPipeline alphaPipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment, AlphaToCoverageEnable = true });
        await RejectUnsupportedStateAsync(device, alphaPipeline);
        foreach (TextureFormat format in new[] { TextureFormat.Rgba8Unorm, TextureFormat.Bgra8Unorm })
        {
            // Repeating equivalent new state snapshots also exercises variant reuse.
            for (int repeat = 0; repeat < 2; repeat++)
            {
                await DrawAsync(device, pipeline, format, false, ColorWriteMask.All, uint.MaxValue);
                await DrawAsync(device, pipeline, format, true, ColorWriteMask.All, uint.MaxValue);
                await DrawAsync(device, pipeline, format, false, ColorWriteMask.None, uint.MaxValue);
                await DrawAsync(device, pipeline, format, false, ColorWriteMask.All, 0);
                await DrawAsync(device, pipeline, format, false, ColorWriteMask.All, uint.MaxValue, CullMode.Back);
                await DrawAsync(device, pipeline, format, false, ColorWriteMask.All, uint.MaxValue, CullMode.Front);
                await DrawAsync(device, pipeline, format, false, ColorWriteMask.All, uint.MaxValue, CullMode.None, 4);
            }
        }

        foreach (TextureFormat format in new[] { TextureFormat.R8Unorm, TextureFormat.Rg8Unorm, TextureFormat.R16Float, TextureFormat.Rg16Float, TextureFormat.Rgba16Float, TextureFormat.Rgb10A2Unorm })
        {
            await DrawAsync(device, pipeline, format, false, ColorWriteMask.All, uint.MaxValue);
            await DrawAsync(device, pipeline, format, false, ColorWriteMask.All, uint.MaxValue);
        }

        using IGraphicsComputePipeline computePipeline = device.CreateComputePipeline(new() { ComputeShader = compute });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        IComputeEncoder encoder = commands.BeginComputePass(new());
        Expect<InvalidOperationException>(() => encoder.Dispatch(1));
        encoder.SetPipeline(computePipeline);
        Expect<ArgumentOutOfRangeException>(() => encoder.Dispatch(0));
        Expect<ArgumentOutOfRangeException>(() => encoder.Dispatch(uint.MaxValue));
        encoder.Dispatch(2, 3, 1);
        encoder.End();
        Expect<InvalidOperationException>(() => encoder.SetPipeline(computePipeline));
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        Require(commands.State == CommandBufferState.Completed, "Compute program did not complete.");
        pipeline.Dispose();
        pipeline.Dispose();
        computePipeline.Dispose();
        vertex.Dispose();
        fragment.Dispose();
        compute.Dispose();
        return "Pipeline checks passed: program reuse, RGBA/BGRA, blend, exact zero masks, immutable state, draw and compute dispatch.";
    }

    /// <summary>Rejects foreign-device modules before pipeline creation.</summary>
    /// <param name="device">The target device.</param>
    /// <param name="foreign">The independent device.</param>
    public static void CheckForeignDevice(IGraphicDevice device, IGraphicDevice foreign)
    {
        using IGraphicsShader shader = Load(foreign, "fullscreen-vertex");
        Expect<ArgumentException>(() => device.CreateGraphicsPipeline(new() { VertexShader = shader }));
    }

    private static async Task RejectUnsupportedStateAsync(IGraphicDevice device, IGraphicsPipeline alphaPipeline)
    {
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
        var state = new GraphicsRenderStateDesc { ColorTargets = [new()] };
        Expect<NotSupportedException>(() => render.SetRenderState(state with { Rasterization = new() { DepthClipEnable = false } }));
        if ((device.Caps.Features & GraphicsFeatures.DepthBiasClamp) == 0)
        {
            Expect<NotSupportedException>(() => render.SetRenderState(state with { Rasterization = new() { DepthBiasClamp = 0.5f } }));
        }

        render.SetRenderState(state);
        render.SetPipeline(alphaPipeline);
        render.SetViewport(new(0, 0, 1, 1, 0, 1));
        render.SetScissor(new(0, 0, 1, 1));
        render.SetBlendConstant(new(0, 0, 0, 0));
        render.SetStencilReference(0);
        Expect<NotSupportedException>(() => render.Draw(3));
        render.End();
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
    }

    private static IGraphicsShader Load(IGraphicDevice device, string name) => device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PipelineExercise).Assembly, "Lumyte.Shaders." + name + ".lshader"));

    private static async Task DrawAsync(IGraphicDevice device, IGraphicsPipeline pipeline, TextureFormat format, bool blend, ColorWriteMask mask, uint sampleMask, CullMode cull = CullMode.None, uint scissorWidth = 8)
    {
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 8, Height = 8, Format = format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = texture.CreateView();
        TextureCopyLayout layout = device.GetTextureCopyLayout(format);
        uint pitch = Math.Max(8 * layout.BytesPerTexel, layout.BytesPerRowAlignment);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * 8, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var write = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = write });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(0, 0, 1, 1) }] });
        Expect<InvalidOperationException>(() => render.Draw(3));
        render.SetPipeline(pipeline);
        var color = new ColorBlendStateDesc { BlendEnable = blend, WriteMask = mask, Color = new() { Source = BlendFactor.SourceAlpha, Destination = BlendFactor.OneMinusSourceAlpha } };
        var colors = new List<ColorBlendStateDesc> { color };
        var state = new GraphicsRenderStateDesc { ColorTargets = colors, SampleMask = sampleMask, Rasterization = new() { Cull = cull } };
        render.SetRenderState(state);
        colors[0] = color with { WriteMask = ColorWriteMask.None };
        render.SetViewport(new(0, 0, 8, 8, 0, 1));
        render.SetScissor(new(0, 0, scissorWidth, 8));
        render.SetBlendConstant(new(0, 0, 0, 0));
        render.SetStencilReference(0);
        Expect<ArgumentException>(() => render.SetViewport(new(0, 0, float.NaN, 8, 0, 1)));
        Expect<ArgumentException>(() => render.SetScissor(new(7, 0, 2, 8)));
        Expect<ArgumentException>(() => render.SetRenderState(state with { Topology = (PrimitiveTopology)99 }));
        render.SetPipeline(pipeline);
        render.Draw(0);
        render.Draw(3);
        render.End();
        Expect<InvalidOperationException>(() => render.Draw(3));
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = write, After = copy });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = 8, Height = 8 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = 8 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] bytes = new byte[checked((int)readback.Count)];
        readback.CopyTo(bytes);
        readback.Unmap();
        byte[]? exact = format switch
        {
            TextureFormat.R8Unorm => [255],
            TextureFormat.Rg8Unorm => [255, 0],
            TextureFormat.R16Float => [0, 60],
            TextureFormat.Rg16Float => [0, 60, 0, 0],
            TextureFormat.Rgba16Float => [0, 60, 0, 0, 0, 0, 0, 56],
            TextureFormat.Rgb10A2Unorm => [255, 3, 0, 128],
            _ => null,
        };

        for (uint y = 0; y < 8; y++)
        {
            for (uint x = 0; x < 8; x++)
            {
                if (exact != null)
                {
                    int index = checked((int)((y * pitch) + (x * layout.BytesPerTexel)));
                    if (format == TextureFormat.Rgb10A2Unorm)
                    {
                        // Alpha 0.5 lies halfway between the two middle UNORM2 values.
                        // Float-to-UNORM conversion tolerance permits either neighbor; RGB remains exact.
                        uint packed = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(index, 4));
                        Require(packed is 0x400003ff or 0x800003ff, $"{format} draw changed pixel ({x}, {y}): actual {packed:X8}.");
                        continue;
                    }

                    Require(bytes.AsSpan(index, exact.Length).SequenceEqual(exact), $"{format} draw changed pixel ({x}, {y}): expected {Convert.ToHexString(exact)}, actual {Convert.ToHexString(bytes.AsSpan(index, exact.Length))}.");
                    continue;
                }

                bool skipped = mask == ColorWriteMask.None || sampleMask == 0 || cull == CullMode.Front || x >= scissorWidth;
                int red = skipped ? 0 : blend ? 128 : 255;
                int blue = skipped ? 255 : blend ? 128 : 0;
                int alpha = skipped ? 255 : 128;
                uint offset = (y * pitch) + (x * 4);
                int first = format == TextureFormat.Bgra8Unorm ? blue : red;
                int third = format == TextureFormat.Bgra8Unorm ? red : blue;
                Require(Math.Abs(bytes[offset] - first) <= 1 && bytes[offset + 1] == 0 && Math.Abs(bytes[offset + 2] - third) <= 1 && Math.Abs(bytes[offset + 3] - alpha) <= 1, "Pipeline draw, blend or exact zero mask changed a pixel.");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
```

## RenderGraphExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.RenderGraph;
using Graph = Lumyte.Graphics.RenderGraph.RenderGraph;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks graph-generated dependencies with exact GPU readback on every backend.</summary>
public static class RenderGraphExercise
{
    private static readonly BarrierScope _copyRead = new(PipelineStage.Copy, ResourceAccess.CopyRead);
    private static readonly BarrierScope _copyWrite = new(PipelineStage.Copy, ResourceAccess.CopyWrite);
    private static readonly BarrierScope _hostRead = new(PipelineStage.Host, ResourceAccess.HostRead);

    /// <summary>Verifies temporary resources, partial writes, owned views, culling and final host synchronization.</summary>
    /// <param name="device">The common backend device.</param>
    /// <returns>The report after exact readback succeeds.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        await CheckBuffersAsync(device);
        await CheckTexturesAsync(device);
        await CheckTextureLayersAsync(device);
        return "Render graph checks passed: temporary buffers/textures, owned views, culling, automatic barriers and exact GPU readback.";
    }

    private static async Task CheckBuffersAsync(IGraphicDevice device)
    {
        uint[] expected = [11, 22, 33, 44, 55, 66, 77, 88];
        using IGraphicsBuffer<uint> upload = device.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        await upload.MapAsync();
        upload.CopyFrom(expected);
        upload.Unmap();
        var graph = new Graph(device);
        RenderGraphBuffer<uint> source = graph.ImportBuffer(upload, new(PipelineStage.Host, ResourceAccess.HostWrite), "upload");
        RenderGraphBuffer<uint> temporary = graph.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination }, "temporary");
        RenderGraphBuffer<uint> result = graph.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback }, "readback");
        graph.AddPass("upload-first-half", context => context.Commands.CopyBuffer(context.GetBuffer(source).SliceElements(0, 4), context.GetBuffer(temporary).SliceElements(0, 4)))
            .UseBuffer(source, _copyRead).UseBuffer(temporary, _copyWrite);
        graph.AddPass("upload-second-half", context => context.Commands.CopyBuffer(context.GetBuffer(source).SliceElements(4, 4), context.GetBuffer(temporary).SliceElements(4, 4)))
            .UseBuffer(source, _copyRead).UseBuffer(temporary, _copyWrite);
        graph.AddPass("readback", context => context.Commands.CopyBuffer(context.GetBuffer(temporary).SliceElements(0, 8), context.GetBuffer(result).SliceElements(0, 8)))
            .UseBuffer(temporary, _copyRead).UseBuffer(result, _copyWrite);
        graph.ExportBuffer(result, _hostRead);
        using GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
        using var execution = new GraphicsPipelineBuilder(device, "buffer-readback");
        GraphicsPipelineTemplateInstance instance = execution.Invoke(template);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Require(plan.PassNames.SequenceEqual(["upload-first-half", "upload-second-half", "readback"]), "A partial buffer producer was culled.");
        await plan.ExecuteAsync();
        IGraphicsBuffer<uint> readback = plan.GetBuffer(instance.Buffer(result));
        await readback.MapAsync();
        uint[] actual = new uint[8];
        readback.CopyTo(actual);
        readback.Unmap();
        Require(actual.AsSpan().SequenceEqual(expected), "Graph buffer readback lost values from a partial write.");
    }

    private static async Task CheckTextureLayersAsync(IGraphicDevice device)
    {
        TextureCopyLayout layout = device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm);
        uint pitch = Math.Max(layout.BytesPerRowAlignment, 16);
        uint rows = 3;
        while (((ulong)rows * pitch) % layout.BufferOffsetAlignmentInBytes != 0)
        {
            rows++;
        }

        var graph = new Graph(device);
        RenderGraphTexture color = graph.CreateTexture(new() { Width = 4, Height = 3, ArrayLayers = 2, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource }, "color-layers");
        RenderGraphBuffer<byte> result = graph.CreateBuffer<byte>(new() { Count = pitch * rows * 2, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback }, "readback");
        for (uint layer = 0; layer < 2; layer++)
        {
            uint selectedLayer = layer;
            graph.AddPass($"clear-layer-{selectedLayer}", context =>
            {
                IGraphicsTextureView view = context.CreateTextureView(color, new() { BaseArrayLayer = selectedLayer, ArrayLayerCount = 1 });
                ClearColor clear = selectedLayer == 0 ? new(1, 0, 0, 1) : new(0, 1, 0, 1);
                IRenderEncoder render = context.Commands.BeginRenderPass(new()
                {
                    ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = clear }],
                });
                render.End();
            }).UseTexture(color, new TextureViewDesc { BaseArrayLayer = selectedLayer, ArrayLayerCount = 1 }, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
        }

        graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
            new() { Texture = context.GetTexture(color), Width = 4, Height = 3, ArrayLayerCount = 2 },
            new() { Buffer = context.GetBuffer(result).SliceElements(0, pitch * rows * 2), BytesPerRow = pitch, RowsPerImage = rows }))
            .UseTexture(color, TextureState.CopySource, _copyRead).UseBuffer(result, _copyWrite);
        graph.ExportBuffer(result, _hostRead);
        using GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
        using var execution = new GraphicsPipelineBuilder(device, "texture-readback");
        GraphicsPipelineTemplateInstance instance = execution.Invoke(template);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Require(plan.PassNames.SequenceEqual(["clear-layer-0", "clear-layer-1", "readback"]), "A texture layer producer was culled.");
        await plan.ExecuteAsync();
        IGraphicsBuffer<byte> readback = plan.GetBuffer(instance.Buffer(result));
        await readback.MapAsync();
        byte[] actual = new byte[checked((int)readback.Count)];
        readback.CopyTo(actual);
        readback.Unmap();
        for (uint layer = 0; layer < 2; layer++)
        {
            byte[] pixel = layer == 0 ? [255, 0, 0, 255] : [0, 255, 0, 255];
            for (uint y = 0; y < 3; y++)
            {
                for (uint x = 0; x < 4; x++)
                {
                    int offset = checked((int)((((layer * rows) + y) * pitch) + (x * 4)));
                    Require(actual.AsSpan(offset, 4).SequenceEqual(pixel), "Graph texture readback lost texels from a layer write.");
                }
            }
        }
    }

    private static async Task CheckTexturesAsync(IGraphicDevice device)
    {
        TextureCopyLayout layout = device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm);
        uint pitch = Math.Max(layout.BytesPerRowAlignment, 16);
        var graph = new Graph(device);
        RenderGraphTexture color = graph.CreateTexture(new() { Width = 4, Height = 3, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource }, "color");
        RenderGraphTexture copied = graph.CreateTexture(new() { Width = 4, Height = 3, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.CopySource }, "copied");
        RenderGraphTexture unused = graph.CreateTexture(new() { Width = 4, Height = 3, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination }, "unused");
        RenderGraphBuffer<byte> result = graph.CreateBuffer<byte>(new() { Count = pitch * 3, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback }, "readback");
        graph.AddPass("clear", context =>
        {
            IRenderEncoder render = context.Commands.BeginRenderPass(new()
            {
                ColorAttachments = [new() { View = context.CreateTextureView(color), LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(1, 0, 0, 1) }],
            });
            render.End();
        }).UseTexture(color, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
        graph.AddPass("dead", _ => throw new InvalidOperationException("Culled pass was executed."))
            .UseTexture(unused, TextureState.CopyDestination, _copyWrite);
        graph.AddPass("copy", context => context.Commands.CopyTexture(
            new() { Texture = context.GetTexture(color), Width = 4, Height = 3 },
            new() { Texture = context.GetTexture(copied), Width = 4, Height = 3 }))
            .UseTexture(color, TextureState.CopySource, _copyRead).UseTexture(copied, TextureState.CopyDestination, _copyWrite);
        graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
            new() { Texture = context.GetTexture(copied), Width = 4, Height = 3 },
            new() { Buffer = context.GetBuffer(result).SliceElements(0, pitch * 3), BytesPerRow = pitch, RowsPerImage = 3 }))
            .UseTexture(copied, TextureState.CopySource, _copyRead).UseBuffer(result, _copyWrite);
        graph.ExportBuffer(result, _hostRead);
        using GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
        using var execution = new GraphicsPipelineBuilder(device, "texture-readback");
        GraphicsPipelineTemplateInstance instance = execution.Invoke(template);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Require(plan.CulledPassNames.SequenceEqual(["dead"]), "Unused graph branch was not culled.");
        await plan.ExecuteAsync();
        IGraphicsBuffer<byte> readback = plan.GetBuffer(instance.Buffer(result));
        await readback.MapAsync();
        byte[] actual = new byte[checked((int)readback.Count)];
        readback.CopyTo(actual);
        readback.Unmap();
        byte[] pixel = [255, 0, 0, 255];
        for (uint y = 0; y < 3; y++)
        {
            for (uint x = 0; x < 4; x++)
            {
                Require(actual.AsSpan(checked((int)((y * pitch) + (x * 4))), 4).SequenceEqual(pixel), "Graph texture readback changed the texels.");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
```

## SamplerExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises sampler allocation and state through the common API only.</summary>
public static class SamplerExercise
{
    /// <summary>Checks exact sampling state, invalid inputs, capabilities and ownership.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>A report after all allocation checks succeed.</returns>
    public static string Run(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var desc = new SamplerDesc();
        Require(device.Caps.MaxSamplerAnisotropy >= 1, "Sampler anisotropy limit is invalid.");
        using IGraphicsSampler sampler = device.CreateSampler(desc);
        Require(sampler.Desc == desc, "Sampler state was changed.");
        using IGraphicsSampler baseMip = device.CreateSampler(desc with { LodMinClamp = 0, LodMaxClamp = 0 });
        Require(baseMip.Desc.LodMaxClamp == 0, "Zero LOD clamp was replaced by a default.");
        using IGraphicsSampler range = device.CreateSampler(desc with { LodMinClamp = 2, LodMaxClamp = 5 });
        Require(range.Desc.LodMinClamp == 2 && range.Desc.LodMaxClamp == 5, "LOD range was changed.");
        foreach (AddressMode address in Enum.GetValues<AddressMode>())
        {
            using IGraphicsSampler addressed = device.CreateSampler(desc with { AddressU = address, AddressV = address, AddressW = address });
            Require(addressed.Desc.AddressU == address && addressed.Desc.AddressV == address && addressed.Desc.AddressW == address, "Address mode was changed.");
        }

        foreach (FilterMode filter in Enum.GetValues<FilterMode>())
        {
            using IGraphicsSampler filtered = device.CreateSampler(desc with { MinFilter = filter, MagFilter = filter, MipmapFilter = filter });
            Require(filtered.Desc.MinFilter == filter && filtered.Desc.MagFilter == filter && filtered.Desc.MipmapFilter == filter, "Filter state was changed.");
        }

        using IGraphicsSampler mixed = device.CreateSampler(desc with { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest });
        Require(mixed.Desc.MinFilter != mixed.Desc.MagFilter && mixed.Desc.MipmapFilter == FilterMode.Nearest, "Independent filters were coupled.");
        foreach (CompareFunction compare in Enum.GetValues<CompareFunction>())
        {
            using IGraphicsSampler comparison = device.CreateSampler(desc with { Compare = compare });
            Require(comparison.Desc.Compare == compare, "Comparison state was changed.");
        }

        Expect<ArgumentNullException>(() => device.CreateSampler(null!));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { MinFilter = (FilterMode)99 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { MagFilter = (FilterMode)99 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { MipmapFilter = (FilterMode)99 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { AddressU = (AddressMode)99 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { AddressV = (AddressMode)99 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { AddressW = (AddressMode)99 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { Compare = (CompareFunction)99 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { LodMinClamp = -1 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { LodMaxClamp = -1 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { LodMinClamp = 4, LodMaxClamp = 3 }));
        foreach (float nonFinite in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Expect<ArgumentException>(() => device.CreateSampler(desc with { LodMinClamp = nonFinite }));
            Expect<ArgumentException>(() => device.CreateSampler(desc with { LodMaxClamp = nonFinite }));
        }

        Expect<ArgumentException>(() => device.CreateSampler(desc with { MaxAnisotropy = 0 }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { MaxAnisotropy = 2, MinFilter = FilterMode.Nearest }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { MaxAnisotropy = 2, MagFilter = FilterMode.Nearest }));
        Expect<ArgumentException>(() => device.CreateSampler(desc with { MaxAnisotropy = 2, MipmapFilter = FilterMode.Nearest }));
        Expect<NotSupportedException>(() => device.CreateSampler(desc with { MaxAnisotropy = ushort.MaxValue }));
        if (device.Caps.MaxSamplerAnisotropy > 1)
        {
            using IGraphicsSampler anisotropic = device.CreateSampler(desc with { MaxAnisotropy = device.Caps.MaxSamplerAnisotropy });
            Require(anisotropic.Desc.MaxAnisotropy == device.Caps.MaxSamplerAnisotropy, "Anisotropy was corrected implicitly.");
        }
        else
        {
            Expect<NotSupportedException>(() => device.CreateSampler(desc with { MaxAnisotropy = 2 }));
        }

        sampler.Dispose();
        sampler.Dispose();
        return "Sampler checks passed: filters, addressing, LOD, comparison, anisotropy and lifetime.";
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
```

## SemaphoreExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks caller-selected binary GPU waits and signals exclusively through common APIs.</summary>
public static class SemaphoreExercise
{
    /// <summary>Issues semaphore-only queue work and waits for completion without a CPU wait between dependent submissions.</summary>
    /// <param name="device">The existing device.</param>
    /// <returns>The verification report.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        using IGraphicsSemaphore first = device.CreateSemaphore();
        using IGraphicsSemaphore second = device.CreateSemaphore();
        using IGraphicsSubmission signaled = device.Queue.Submit(new QueueSubmitDesc { SignalSemaphores = [first] });
        using IGraphicsSubmission forwarded = device.Queue.Submit(new QueueSubmitDesc
        {
            WaitSemaphores = [new() { Semaphore = first, Stages = PipelineStage.AllCommands }],
            SignalSemaphores = [second],
        });
        using IGraphicsSubmission consumed = device.Queue.Submit(new QueueSubmitDesc { WaitSemaphores = [new() { Semaphore = second, Stages = PipelineStage.Copy }] });
        await consumed.WaitAsync();
        await forwarded.WaitAsync();
        await signaled.WaitAsync();
        using IGraphicsSubmission reusedSignal = device.Queue.Submit(new QueueSubmitDesc { SignalSemaphores = [first] });
        using IGraphicsSubmission reusedWait = device.Queue.Submit(new QueueSubmitDesc { WaitSemaphores = [new() { Semaphore = first, Stages = PipelineStage.AllCommands }] });
        await reusedWait.WaitAsync();
        await reusedSignal.WaitAsync();
        first.Dispose();
        first.Dispose();
        return "Semaphore checks passed: explicit signal/wait chains, semaphore-only submissions, stages, explicit reuse and completion.";
    }
}
```

## ShaderBindingExercise

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises generated arguments, cyclic CPU dependencies and GPU binding through common APIs.</summary>
public static class ShaderBindingExercise
{
    /// <summary>Checks matrix root values, per-dispatch snapshots and independently registered textures.</summary>
    /// <param name="device">The backend device created by the sample bootstrap.</param>
    /// <returns>The report after GPU readback matches expected values.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        Console.WriteLine("Shader binding: compute and partial staging copies.");
        await ComputeAsync(device);
        Console.WriteLine("Shader binding: twenty-texture draw.");
        await DrawAsync(device);
        Console.WriteLine("Shader binding: camera root arguments.");
        await CameraAsync(device);
        Console.WriteLine("Shader binding: layout and range regressions.");
        await BindingRegressionExercise.RunAsync(device);
        return "Shader binding checks passed: matrix root, cyclic dependencies, explicit staging transfers, twenty distinct textures, shader layouts and registered buffer ranges.";
    }

    /// <summary>Checks the same CPU-set data contract with a backend-only online artifact.</summary>
    /// <param name="device">The already created device.</param>
    /// <param name="compiler">The online compiler selected by the application bootstrap.</param>
    /// <returns>The asynchronous verification.</returns>
    public static async Task RunOnlineAsync(IGraphicDevice device, IShaderCompiler compiler)
    {
        using Stream source = typeof(ShaderBindingExercise).Assembly.GetManifestResourceStream("Lumyte.Shaders.binding-compute.slang")!;
        using var reader = new StreamReader(source);
        ShaderArtifact artifact = await compiler.CompileAsync(new() { Source = await reader.ReadToEndAsync(), Stage = ShaderStage.Compute, Target = device.Caps.ShaderTarget });
        await ComputeAsync(device, artifact);
    }

    private static ShaderArtifact Artifact(string name) => ShaderArtifact.LoadEmbedded(typeof(ShaderBindingExercise).Assembly, "Lumyte.Shaders." + name + ".lshader");

    private static async Task ComputeAsync(IGraphicDevice device, ShaderArtifact? sourceArtifact = null)
    {
        ShaderArtifact artifact = sourceArtifact ?? Artifact("binding-compute");
        using IGraphicsShader shader = device.CreateShader(artifact);
        using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });
        using IGraphicsShader emptyShader = device.CreateShader(Artifact("empty-compute"));
        using IGraphicsComputePipeline emptyPipeline = device.CreateComputePipeline(new() { ComputeShader = emptyShader });
        using IGraphicsShaderDataBuffer<BindingNode> nodes = device.CreateShaderDataBuffer<BindingNode>(artifact, 2);
        using IGraphicsBuffer<uint> output = device.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.ShaderWrite | BufferUsage.CopySource });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 2 });
        IGpuRef<BindingNode> node = table.WriteBuffer(0, nodes.SliceElements(0, 2));
        IGpuRef<uint> results = table.WriteBuffer(1, output.SliceElements(0, 8), ShaderBufferAccess.ReadWrite);
        using IGraphicsShaderDataBuffer<BindingNode> staging = device.CreateShaderDataBuffer<BindingNode>(artifact, 2, MemoryPreference.Upload);
        using IGraphicsShaderDataBuffer<BindingNode> changed = device.CreateShaderDataBuffer<BindingNode>(artifact, 1, MemoryPreference.Upload);
        await staging.MapAsync();
        staging.CopyFrom([new(3, node.GetElement(1)), new(7, node.GetElement(0))]);
        staging.Unmap();
        await changed.MapAsync();
        changed.CopyFrom([new(9, node.GetElement(1))]);
        changed.Unmap();
        Require(nodes.Count == 2 && nodes.SizeInBytes == nodes.ShaderElementStrideInBytes * 2, "Shader data count or size changed.");
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        RecordUpload(commands, staging, nodes);
        IComputeEncoder compute = commands.BeginComputePass(new());
        compute.SetPipeline(pipeline);
        compute.SetArgumentTable(table);
        var first = new BindingComputeArguments(Matrix4x4.CreateScale(3), 20, node.GetElement(0), results.GetElement(3));
        compute.SetArguments(in first);
        compute.Dispatch(1);
        compute.SetPipeline(emptyPipeline);
        compute.Dispatch(1);
        compute.End();
        commands.Barrier(new ShaderDataBufferBarrierDesc<BindingNode> { Buffer = nodes.SliceElements(0, 1), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderRead), After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
        RecordUpload(commands, changed, nodes, 1);
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = output.SliceElements(0, 8), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite) });
        compute = commands.BeginComputePass(new());
        compute.SetPipeline(pipeline);
        compute.SetArgumentTable(table);
        BindingComputeArguments second = new(first.Camera, first.Factor, first.Node, results.GetElement(4));
        compute.SetArguments(in second);
        compute.Dispatch(1);
        compute.End();
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = output.SliceElements(0, 8), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(output.SliceElements(0, 8), readback.SliceElements(0, 8));
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = readback.SliceElements(0, 8), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        uint[] values = new uint[8];
        readback.CopyTo(values);
        readback.Unmap();
        Require(values[3] == 36 && values[4] == 48, "Root matrix, recursive references or explicit staging copies are incorrect.");
    }

    private static async Task DrawAsync(IGraphicDevice device)
    {
        const int Count = 20;
        const uint Width = Count * 4;
        ShaderArtifact artifact = Artifact("binding-fragment");
        using IGraphicsShader vertex = device.CreateShader(Artifact("fullscreen-vertex"));
        using IGraphicsShader fragment = device.CreateShader(artifact);
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        using IGraphicsShaderDataBuffer<BindingMaterial> materials = device.CreateShaderDataBuffer<BindingMaterial>(artifact, Count);
        using IGraphicsShaderDataBuffer<BindingMaterial> staging = device.CreateShaderDataBuffer<BindingMaterial>(artifact, Count, MemoryPreference.Upload);
        using IGraphicsSampler sampler = device.CreateSampler(new());
        using IGraphicsTexture target = device.CreateTexture(new() { Width = Width, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView targetView = target.CreateView();
        uint alignment = device.GetTextureCopyLayout(target.Format).BytesPerRowAlignment;
        uint pitch = checked((((Width * 4) + alignment - 1) / alignment) * alignment);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        var textures = new List<IGraphicsTexture>();
        var views = new List<IGraphicsTextureView>();
        using IArgumentTable table = device.CreateArgumentTable(new() { TextureCapacity = Count, SamplerCapacity = 1, BufferCapacity = 2 });
        try
        {
            IGpuRef<IGraphicsSampler> samplerRef = table.WriteSampler(0, sampler);
            var values = new BindingMaterial[Count];
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            var colorWrite = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
            for (int i = 0; i < Count; i++)
            {
                IGraphicsTexture texture = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled });
                textures.Add(texture);
                IGraphicsTextureView view = texture.CreateView();
                views.Add(view);
                values[i] = new(Vector4.One, table.WriteTexture((uint)i, view), samplerRef);
                commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, Before = default, AfterState = TextureState.ColorAttachment, After = colorWrite });
                IRenderEncoder clear = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new((i + 1) / 255f, (Count - i) / 255f, (i * 7) / 255f, 1) }] });
                clear.End();
                commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Sampled, Before = colorWrite, After = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead) });
            }

            await staging.MapAsync();
            staging.CopyFrom(values);
            staging.Unmap();
            RecordUpload(commands, staging, materials, Count, PipelineStage.FragmentShader);
            IGpuRef<BindingMaterial> materialRef = table.WriteBuffer(0, materials.SliceElements(0, Count));
            commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, Before = default, AfterState = TextureState.ColorAttachment, After = colorWrite });
            IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = targetView, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
            try
            {
                render.SetPipeline(pipeline);
                render.SetArgumentTable(table);
                render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
                render.SetViewport(new(0, 0, Width, 4, 0, 1));
                render.SetBlendConstant(new(0, 0, 0, 0));
                render.SetStencilReference(0);

                // One draw reaches five independent textures sharing one sampler, exceeding the old four-pair limit.
                var rangeArguments = new BindingDrawArguments(table.WriteBuffer(1, materials.SliceElements(0, 5)), 5);
                render.SetArguments(in rangeArguments);
                render.SetScissor(new(0, 0, 20, 4));
                using IArgumentTable outside = device.CreateArgumentTable(new() { BufferCapacity = 2 });
                using IGraphicsBuffer<DrawIndirectArguments> indirect = device.CreateBuffer<DrawIndirectArguments>(new() { Count = 1, Usage = BufferUsage.Indirect });
                render.SetArgumentTable(outside);
                BindingRegressionExercise.Expect<ArgumentException>(() => render.Draw(3));
                BindingRegressionExercise.Expect<ArgumentException>(() => render.DrawIndirect(indirect.SliceElements(0, 1)));
                outside.Dispose();
                BindingRegressionExercise.Expect<ObjectDisposedException>(() => render.SetArgumentTable(outside));
                BindingRegressionExercise.Expect<ArgumentNullException>(() => render.SetArgumentTable(null!));
                render.SetArgumentTable(table);
                if (device.Caps.MaxSampledTexturesPerStage < Count)
                {
                    // The whole selected table is bound, even when roots reach fewer entries.
                    BindingRegressionExercise.Expect<NotSupportedException>(() => render.Draw(3));
                    BindingRegressionExercise.Expect<NotSupportedException>(() => render.DrawIndirect(indirect.SliceElements(0, 1)));
                    for (uint slot = 5; slot < Count; slot++)
                    {
                        table.ReleaseTexture(slot);
                    }
                }

                render.Draw(3);
                for (int i = 5; i < Count; i++)
                {
                    // Explicitly partition the table instead of relying on backend dependency discovery.
                    if (device.Caps.MaxSampledTexturesPerStage < Count)
                    {
                        if (i == 5)
                        {
                            for (uint slot = 0; slot < 5; slot++)
                            {
                                table.ReleaseTexture(slot);
                            }
                        }
                        else
                        {
                            table.ReleaseTexture((uint)i - 1);
                        }

                        table.WriteTexture((uint)i, views[i]);
                    }

                    var arguments = new BindingDrawArguments(materialRef.GetElement((ulong)i), 1);
                    render.SetArguments(in arguments);
                    render.SetScissor(new((uint)i * 4, 0, 4, 4));
                    render.Draw(3);
                }
            }
            finally
            {
                render.End();
            }

            commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = colorWrite, After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyTextureToBuffer(new() { Texture = target, Width = Width, Height = 4 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = 4 });
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            await readback.MapAsync();
            byte[] bytes = new byte[checked((int)readback.Count)];
            readback.CopyTo(bytes);
            readback.Unmap();
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int index = x / 4;
                    int offset = checked(((int)pitch * y) + (x * 4));
                    Require(bytes[offset] == index + 1 && bytes[offset + 1] == Count - index && bytes[offset + 2] == index * 7 && bytes[offset + 3] == 255, "Twenty-texture readback differs from the material colors.");
                }
            }
        }
        finally
        {
            table.Dispose();
            foreach (IGraphicsTextureView view in views)
            {
                view.Dispose();
            }

            foreach (IGraphicsTexture texture in textures)
            {
                texture.Dispose();
            }
        }
    }

    private static async Task CameraAsync(IGraphicDevice device)
    {
        using IGraphicsShader vertex = device.CreateShader(Artifact("fullscreen-vertex"));
        using IGraphicsShader fragment = device.CreateShader(Artifact("binding-camera"));
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        using IGraphicsShader emptyFragment = device.CreateShader(Artifact("color-fragment"));
        using IGraphicsPipeline emptyPipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = emptyFragment });
        using IGraphicsTexture target = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        uint pitch = Math.Max(4, device.GetTextureCopyLayout(target.Format).BytesPerRowAlignment);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var write = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = write });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
        render.SetPipeline(pipeline);
        var arguments = new BindingCameraArguments(Matrix4x4.CreateScale(0.25f, 0.5f, 0.75f));
        render.SetArguments(in arguments);
        render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
        render.SetViewport(new(0, 0, 1, 1, 0, 1));
        render.SetScissor(new(0, 0, 1, 1));
        render.SetBlendConstant(new(0, 0, 0, 0));
        render.SetStencilReference(0);
        render.Draw(3);
        render.SetPipeline(emptyPipeline);
        render.Draw(3);
        render.SetPipeline(pipeline);
        render.Draw(3);
        render.End();
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = write, After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = 1, Height = 1 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = 1 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] bytes = new byte[checked((int)readback.Count)];
        readback.CopyTo(bytes);
        readback.Unmap();
        Require(Math.Abs(bytes[0] - 64) <= 1 && Math.Abs(bytes[1] - 128) <= 1 && Math.Abs(bytes[2] - 191) <= 1 && bytes[3] == 255, "Numeric root arguments require an unnecessary table or have an incorrect matrix layout.");
    }

    private static void RecordUpload<T>(IGraphicsCommandBuffer commands, IGraphicsShaderDataBuffer<T> staging, IGraphicsShaderDataBuffer<T> gpu, ulong? count = null, PipelineStage stage = PipelineStage.ComputeShader)
        where T : struct, IShaderArguments
    {
        ulong length = count ?? staging.Count;
        commands.Barrier(new ShaderDataBufferBarrierDesc<T> { Buffer = staging.SliceElements(0, length), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(staging.SliceElements(0, length), gpu.SliceElements(0, length));
        commands.Barrier(new ShaderDataBufferBarrierDesc<T> { Buffer = gpu.SliceElements(0, length), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(stage, ResourceAccess.ShaderRead) });
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
```

## ShaderExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises embedded Slang artifacts and modules using only common APIs.</summary>
public static class ShaderExercise
{
    /// <summary>Loads the device target from this DLL and checks module metadata.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>A report after the shader checks succeed.</returns>
    public static string Run(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var artifact = ShaderArtifact.LoadEmbedded(typeof(ShaderExercise).Assembly, "Lumyte.Shaders.increment.lshader");
        CheckModule(device, artifact);
        foreach (ShaderTarget target in Enum.GetValues<ShaderTarget>())
        {
            ShaderTargetData data = artifact.GetTarget(target);
            if (data.Stage != ShaderStage.Compute || data.EntryPoint != "main" || string.IsNullOrWhiteSpace(data.CompilerVersion) || data.MatrixLayout != "row-major")
            {
                throw new InvalidOperationException("Missing offline compilation metadata.");
            }
        }

        return "Shader checks passed: all-target binary, embedded metadata and module creation.";
    }

    /// <summary>Compiles the same Slang source online and creates a device module.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <param name="compiler">The host compiler supplied by the bootstrap.</param>
    /// <returns>A report after online compilation and module creation succeed.</returns>
    public static async Task<string> RunOnlineAsync(IGraphicDevice device, IShaderCompiler compiler)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(compiler);
        using Stream source = typeof(ShaderExercise).Assembly.GetManifestResourceStream("Lumyte.Shaders.increment.slang") ?? throw new InvalidOperationException("Missing Slang source resource.");
        using var reader = new StreamReader(source);
        var desc = new ShaderCompilationDesc { Source = await reader.ReadToEndAsync(), Target = device.Caps.ShaderTarget };
        ShaderArtifact artifact = await compiler.CompileAsync(desc);
        CheckModule(device, artifact);
        return "Online shader checks passed: Slang compilation and module creation.";
    }

    private static void CheckModule(IGraphicDevice device, ShaderArtifact artifact)
    {
        using IGraphicsShader shader = device.CreateShader(artifact);
        if (!ReferenceEquals(shader.Artifact, artifact) || artifact.GetTarget(device.Caps.ShaderTarget).Code.Length == 0)
        {
            throw new InvalidOperationException("Shader artifact was not retained.");
        }

        shader.Dispose();
        shader.Dispose();
    }
}
```

## SurfaceExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises externally supplied presentation targets solely through common graphics APIs.</summary>
public static class SurfaceExercise
{
    /// <summary>Checks exact configuration, borrowed images, explicit submission, presentation and readback.</summary>
    /// <param name="device">The device selected for this surface.</param>
    /// <param name="surface">The already supplied graphics connection; no window or canvas is created here.</param>
    /// <returns>The verification report.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device, IGraphicsSurface surface)
    {
        SurfaceCapabilities caps = surface.GetCapabilities();
        TextureFormat format = caps.Formats.Contains(TextureFormat.Rgba8Unorm) ? TextureFormat.Rgba8Unorm : TextureFormat.Bgra8Unorm;
        var desc = new SwapchainDesc
        {
            Width = caps.CurrentWidth ?? 8,
            Height = caps.CurrentHeight ?? 6,
            Format = format,
            Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource,
        };
        using IGraphicsSwapchain swapchain = surface.CreateSwapchain(desc);
        Console.WriteLine("Surface: configured; drawing frames.");
        for (int i = 0; i < 3; i++)
        {
            await DrawFrameAsync(device, swapchain);
        }

        Console.WriteLine("Surface: checking unsubmitted frames.");
        SurfaceAcquireResult discarded = await swapchain.AcquireNextFrameAsync();
        Require(discarded.Frame != null, "Discard test could not acquire an image.");
        await discarded.Frame!.WaitForReleaseAsync();
        discarded.Frame.Dispose();
        Require(discarded.Frame.Status == SurfaceFrameStatus.Disposed, "An unsubmitted frame was not released.");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            await swapchain.AcquireNextFrameAsync(cancellationToken: cancellation.Token);
            throw new InvalidOperationException("Acquisition ignored cancellation.");
        }
        catch (OperationCanceledException)
        {
        }

        SwapchainDesc resized = desc with { Width = caps.CurrentWidth ?? 12, Height = caps.CurrentHeight ?? 4 };
        swapchain.Reconfigure(resized);
        Require(swapchain.Configuration == resized, "Swapchain dimensions were implicitly changed.");
        await DrawFrameAsync(device, swapchain);
        swapchain.Dispose();
        swapchain.Dispose();
        Expect<ObjectDisposedException>(() => swapchain.Reconfigure(desc));
        return "Surface checks passed: exact configuration, borrowed images, caller-selected acquisition/submit/present semaphores, discard, resize and pixel readback.";
    }

    private static async Task DrawFrameAsync(IGraphicDevice device, IGraphicsSwapchain swapchain)
    {
        using IGraphicsSemaphore acquiredSignal = device.CreateSemaphore();
        using IGraphicsSemaphore renderedSignal = device.CreateSemaphore();
        Console.WriteLine("Surface: acquiring frame.");
        SurfaceAcquireResult acquired = await swapchain.AcquireNextFrameAsync(acquiredSignal);
        Console.WriteLine($"Surface: acquisition {acquired.Status}.");
        Require(acquired.Status is SurfaceStatus.Success or SurfaceStatus.Suboptimal && acquired.Frame != null, "The supplied test target did not produce an image.");
        IGraphicsSurfaceFrame frame = acquired.Frame!;
        Require(frame.Status == SurfaceFrameStatus.Acquired, "New frame state is incorrect.");
        IGraphicsTexture texture = frame.Texture;
        Require(texture.Width == swapchain.Configuration.Width && texture.Height == swapchain.Configuration.Height && texture.MipLevels == 1 && texture.ArrayLayers == 1, "Acquired image dimensions changed.");
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = checked((((texture.Width * 4) + alignment - 1) / alignment) * alignment);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = checked(pitch * texture.Height), Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        IGraphicsTextureView view = texture.CreateView();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        try
        {
            var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
            var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
            IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(1, 0, 0, 1) }] });
            render.End();
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
            commands.CopyTextureToBuffer(new() { Texture = texture, Width = texture.Width, Height = texture.Height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = texture.Height });
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopySource, AfterState = TextureState.Present, Before = copy, After = default });
            commands.Finish();
            Console.WriteLine("Surface: submitting frame.");
            using IGraphicsSubmission submission = device.Queue.Submit(new QueueSubmitDesc
            {
                CommandBuffers = [commands],
                WaitSemaphores = [new() { Semaphore = acquiredSignal, Stages = PipelineStage.AllCommands }],
                SignalSemaphores = [renderedSignal],
            });
            Require(frame.Present([renderedSignal]) is SurfaceStatus.Success or SurfaceStatus.Suboptimal, "Presentation failed.");
            Require(frame.Status == SurfaceFrameStatus.Presented, "Presentation state was not recorded.");
            Console.WriteLine("Surface: presented; waiting for release.");
            await frame.WaitForReleaseAsync();
            await submission.WaitAsync();
            await readback.MapAsync();
            byte[] bytes = new byte[checked((int)readback.Count)];
            readback.CopyTo(bytes);
            readback.Unmap();
            byte[] pixel = texture.Format == TextureFormat.Rgba8Unorm ? [255, 0, 0, 255] : [0, 0, 255, 255];
            for (uint y = 0; y < texture.Height; y++)
            {
                for (uint x = 0; x < texture.Width; x++)
                {
                    Require(bytes.AsSpan(checked((int)((y * pitch) + (x * 4))), 4).SequenceEqual(pixel), "Presented image clear/readback changed a pixel.");
                }
            }

            Console.WriteLine("Surface: readback complete; releasing frame.");
            view.Dispose();
            commands.Dispose();
            frame.Dispose();
            frame.Dispose();
            Expect<ObjectDisposedException>(() => texture.CreateView());
            Expect<ObjectDisposedException>(() => frame.Present());
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            throw;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
```

## TextureExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Samples;

/// <summary>Exercises texture and view ownership exclusively through common resource APIs.</summary>
public static class TextureExercise
{
    /// <summary>Checks allocation attributes, mip and layer selections, rejection and lifetime.</summary>
    /// <param name="device">The already created backend device.</param>
    /// <returns>A report after all allocation and view checks succeed.</returns>
    public static string Run(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var desc = new TextureDesc
        {
            Width = 32,
            Height = 32,
            ArrayLayers = 12,
            MipLevels = 6,
            Format = TextureFormat.Rgba8Unorm,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.RenderAttachment,
        };
        Expect<ArgumentException>(() => device.CreateTexture(desc with { Width = 0 }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { Width = uint.MaxValue }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { Height = 0 }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { ArrayLayers = 0 }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { ArrayLayers = uint.MaxValue }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { MipLevels = 7 }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { MipLevels = 0 }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { Format = (TextureFormat)99 }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { Usage = 0 }));
        Expect<ArgumentException>(() => device.CreateTexture(desc with { Usage = (TextureUsage)128 }));
        using IGraphicsTexture texture = device.CreateTexture(desc);
        Require(texture.Width == 32 && texture.Height == 32 && texture.ArrayLayers == 12 && texture.MipLevels == 6 && texture.Format == desc.Format && texture.Usage == desc.Usage, "Texture attributes changed.");
        Require(texture.GetMipSize(0) == (32U, 32U) && texture.GetMipSize(5) == (1U, 1U), "Mip dimensions are incorrect.");
        Expect<ArgumentOutOfRangeException>(() => texture.GetMipSize(6));
        Expect<ArgumentOutOfRangeException>(() => texture.GetMipSize(uint.MaxValue));

        using IGraphicsTextureView full = texture.CreateView();
        Require(ReferenceEquals(full.Texture, texture), "View retained a different texture.");
        Require(full.Info.Dimension == TextureViewDimension.D2Array && full.Info.MipLevelCount == 6 && full.Info.ArrayLayerCount == 12 && full.Info.Format == desc.Format, "Default view range is incorrect.");
        using IGraphicsTextureView tail = texture.CreateView(new() { Dimension = TextureViewDimension.D2Array, BaseMipLevel = 2, BaseArrayLayer = 9 });
        Require(tail.Info.BaseMipLevel == 2 && tail.Info.MipLevelCount == 4 && tail.Info.BaseArrayLayer == 9 && tail.Info.ArrayLayerCount == 3, "View counts were not normalized.");
        using IGraphicsTextureView single = texture.CreateView(new() { BaseMipLevel = 5, MipLevelCount = 1, BaseArrayLayer = 11 });
        Require(single.Info.Dimension == TextureViewDimension.D2 && single.Info.ArrayLayerCount == 1, "Single-layer view is incorrect.");
        using IGraphicsTextureView cube = texture.CreateView(new() { Dimension = TextureViewDimension.Cube, BaseArrayLayer = 1 });
        Require(cube.Info.BaseArrayLayer == 1 && cube.Info.ArrayLayerCount == 6, "Cube did not select six consecutive faces.");
        try
        {
            using IGraphicsTextureView cubes = texture.CreateView(new() { Dimension = TextureViewDimension.CubeArray });
            Require(cubes.Info.ArrayLayerCount == 12 && cubes.Info.Dimension == TextureViewDimension.CubeArray, "Cube array range is incorrect.");
        }
        catch (NotSupportedException)
        {
            // Some devices do not support cube array views; other failures must propagate.
        }

        Expect<ArgumentException>(() => texture.CreateView(new() { BaseMipLevel = 6 }));
        Expect<ArgumentException>(() => texture.CreateView(new() { MipLevelCount = uint.MaxValue }));
        Expect<ArgumentException>(() => texture.CreateView(new() { MipLevelCount = 0 }));
        Expect<ArgumentException>(() => texture.CreateView(new() { BaseArrayLayer = 12 }));
        Expect<ArgumentException>(() => texture.CreateView(new() { ArrayLayerCount = uint.MaxValue }));
        Expect<ArgumentException>(() => texture.CreateView(new() { ArrayLayerCount = 0 }));
        Expect<ArgumentException>(() => texture.CreateView(new() { ArrayLayerCount = 2 }));
        Expect<ArgumentException>(() => texture.CreateView(new() { Dimension = (TextureViewDimension)99 }));
        Expect<ArgumentException>(() => texture.CreateView(new() { Dimension = TextureViewDimension.Cube, BaseArrayLayer = 7 }));
        Expect<ArgumentException>(() => texture.CreateView(new() { Dimension = TextureViewDimension.CubeArray, ArrayLayerCount = 7 }));
        using IGraphicsTexture rectangle = device.CreateTexture(desc with { Height = 16, MipLevels = 1 });
        Expect<ArgumentException>(() => rectangle.CreateView(new() { Dimension = TextureViewDimension.Cube }));
        using IGraphicsTexture copyOnly = device.CreateTexture(desc with { ArrayLayers = 1, MipLevels = 1, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination });
        Expect<InvalidOperationException>(() => copyOnly.CreateView());
        foreach (TextureFormat format in new[] { TextureFormat.Rgba8Unorm, TextureFormat.Rgba8Srgb, TextureFormat.Bgra8Unorm, TextureFormat.Bgra8Srgb, TextureFormat.R8Unorm, TextureFormat.Rg8Unorm, TextureFormat.R16Float, TextureFormat.Rg16Float, TextureFormat.Rgba16Float, TextureFormat.Rgb10A2Unorm })
        {
            uint bytesPerTexel = format switch
            {
                TextureFormat.R8Unorm => 1,
                TextureFormat.Rg8Unorm or TextureFormat.R16Float => 2,
                TextureFormat.Rgba16Float => 8,
                _ => 4,
            };
            TextureCopyLayout layout = device.GetTextureCopyLayout(format);
            Require(layout.BytesPerTexel == bytesPerTexel && layout.BufferOffsetAlignmentInBytes % bytesPerTexel == 0, "Format copy layout is incorrect.");
            using IGraphicsTexture color = device.CreateTexture(desc with { ArrayLayers = 1, Format = format });
            using IGraphicsTextureView view = color.CreateView();
            Require(view.Info.Format == format && view.Info.Dimension == TextureViewDimension.D2, "Storage format was substituted.");
        }

        for (int i = 0; i < 20; i++)
        {
            using IGraphicsTexture color = device.CreateTexture(desc with { Width = 1, Height = 1, ArrayLayers = 1, MipLevels = 1 });
            IGraphicsTextureView view = color.CreateView();
            view.Dispose();
            view.Dispose();
            color.Dispose();
            color.Dispose();
            Expect<ObjectDisposedException>(() => color.CreateView());
        }

        single.Dispose();
        cube.Dispose();
        tail.Dispose();
        full.Dispose();
        texture.Dispose();
        texture.Dispose();
        Expect<ObjectDisposedException>(() => texture.CreateView());
        Expect<ObjectDisposedException>(() => texture.GetMipSize(0));
        return "Texture checks passed: allocation, formats, mip/layer views, cubes, ranges and lifetime.";
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Expect<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
```

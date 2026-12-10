using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal sealed class PipelineShaderResourceOwner : IGraphicsPipelinePreparation
{
    private readonly GraphicsPipelineBuilder _graph;
    private readonly GraphicsPipelineSessionScope? _scope;
    private readonly GraphicsSessionAssets? _assets;
    private readonly GraphicsRendererStorage? _data;
    private readonly ArgumentTablePlan _registrations;
    private readonly Dictionary<GraphicsPipelinePass, PipelineBindingLookup> _lookups = [];
    private readonly Dictionary<ShaderResources, GraphicsPipelinePass> _byResources = [];
    private readonly Dictionary<GraphicsPipelinePass, List<ShaderResources>> _modules = [];
    private readonly HashSet<ShaderResources> _moduleScopes = [];
    private readonly Dictionary<GraphicsPipelinePass, IReadOnlyList<GraphicsPipelineUse>> _uses = [];
    private readonly Dictionary<GraphicsPipelinePass, Dictionary<object, ArgumentBufferAccess>>? _allowed;
    private readonly Dictionary<GraphicsPipelinePass, Action<IReadOnlyCollection<IShaderReference>>>? _admissions;
    private readonly Dictionary<SamplerDesc, IGraphicsSampler> _samplers = [];
    private readonly List<IDisposable> _owned = [];
    private GraphicsPipelinePreparationContext? _preparation;
    private bool _disposed;
    private bool _prepared;
    private bool _collectingDeclarations;

    internal PipelineShaderResourceOwner(GraphicsPipelineBuilder graph)
    {
        _graph = graph;
        _scope = graph.SessionScope;
        _assets = graph.SessionAssets;
        _data = graph.RendererStorage;
        _registrations = new(graph.Device ?? throw new InvalidOperationException("Shader references require a graph device."));
        _registrations.SessionCache = graph.SessionTables;
        if (graph.RendererStorage is { } data)
        {
            if (data.RetainedMode)
            {
                _registrations.OwnedPages = data.ArgumentPages;
            }
            else
            {
                _registrations.ReserveBudget = data.Reserve;
                _registrations.ReturnBudget = data.Return;
            }
        }

        if (_registrations.Device.ValidationEnabled)
        {
            _allowed = [];
            _admissions = [];
        }
    }

    public void Validate() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Prepare(GraphicsPipelinePreparationContext context)
    {
        Validate();
        if (_prepared)
        {
            throw new InvalidOperationException("Pass references prepare once per compiled generation.");
        }

        _prepared = true;
        _preparation = context;
        _collectingDeclarations = true;
        try
        {
            foreach (ShaderResources scope in _moduleScopes.Where(_registrations.Owns))
            {
                if (!_byResources.ContainsKey(scope))
                {
                    throw new InvalidOperationException("A prepared payload has no consuming pass.");
                }
            }

            var active = new List<ShaderResources>();
            foreach (GraphicsPipelinePass pass in context.LivePasses.Where(Belongs))
            {
                IReadOnlyList<GraphicsPipelineUse> uses = context.GetUses(pass);
                _uses.Add(pass, uses);
                var core = new ModuleResources(this, _registrations.CreateShaderResources());
                _byResources.Add(core, pass);
                if (_allowed is not null)
                {
                    var declarations = new Dictionary<object, ArgumentBufferAccess>(ReferenceEqualityComparer.Instance);
                    foreach (GraphicsPipelineUse use in uses)
                    {
                        object allocation = Canonical(context.Resolve(use.Resource));
                        ArgumentBufferAccess access = ((use.Scope.Access & ResourceAccess.ShaderRead) != 0 ? ArgumentBufferAccess.Read : 0) |
                            ((use.Scope.Access & ResourceAccess.ShaderWrite) != 0 ? ArgumentBufferAccess.Write : 0);
                        if (access != 0)
                        {
                            declarations[allocation] = declarations.GetValueOrDefault(allocation) | access;
                        }
                    }

                    _allowed.Add(pass, declarations);
                    core.Inspect((resource, offset, size, access) => CheckAllowed(pass, resource, access));
                }

                var lookup = new PipelineBindingLookup(this, core);
                _lookups.Add(pass, lookup);
                bool graphics = uses.Any(use => use.State is TextureState.ColorAttachment or TextureState.DepthStencilAttachment);
                uint colors = checked((uint)uses.Count(use => use.State == TextureState.ColorAttachment));
                _registrations.ConfigureExecution(core, colors, graphics);
                foreach (PipelineShaderBinding binding in uses.SelectMany(use => use.Bindings ?? []))
                {
                    binding.Register?.Invoke(lookup);
                }

                active.Add(core);
                foreach (ShaderResources module in _modules.GetValueOrDefault(pass) ?? [])
                {
                    if (!_registrations.Owns(module))
                    {
                        continue;
                    }

                    _registrations.ConfigureExecution(module, colors, graphics);
                    ((ModuleResources)module).CoRecord(core);
                    if (_allowed is not null)
                    {
                        ((ModuleResources)module).Inspect((resource, offset, size, access) => CheckAllowed(pass, resource, access));
                    }

                    active.Add(module);
                }
            }

            // Shader-data copies and cached references retain table identities. Connect all uses of the same allocation,
            // including copy-only passes, without executing callbacks or inspecting their closures.
            var ranges = new List<(GraphicsPipelinePass Pass, PipelineShaderBinding Binding)>();
            foreach (GraphicsPipelinePass pass in context.LivePasses.Where(Belongs))
            {
                PipelineShaderBinding[] data = _uses[pass].SelectMany(use => use.Bindings ?? []).Where(binding => binding.ShaderData).ToArray();
                foreach (PipelineShaderBinding binding in data)
                {
                    foreach ((GraphicsPipelinePass previous, PipelineShaderBinding other) in ranges)
                    {
                        if (ReferenceEquals(binding.Resource, other.Resource))
                        {
                            ((ModuleResources)_lookups[pass].Core).SameTable(_lookups[previous].Core);
                        }
                    }

                    ranges.Add((pass, binding));
                }
            }

            // Opaque references packed by a CPU producer retain their native table identity.
            // Join only explicit typed dataflow ancestors, not unrelated resource hazards or
            // callback closures, so a recording consumer uses the declared producer's table.
            foreach (GraphicsPipelinePass consumer in context.LivePasses.Where(Belongs))
            {
                var seen = new HashSet<GraphicsPipelinePass>();
                for (GraphicsPipelinePass? producer = consumer.DataDependency; producer is not null; producer = producer.DataDependency)
                {
                    if (!seen.Add(producer))
                    {
                        throw new InvalidOperationException("Typed shader-reference dataflow contains a cycle.");
                    }

                    if (producer.ProducesReferences && ReferenceEquals(producer.SessionScope, _scope))
                    {
                        ((ModuleResources)_lookups[consumer].Core).CoRecord(_lookups[producer].Core);
                    }
                }
            }

            _collectingDeclarations = false;

            // Whole-table binding makes even root-unreachable sampled entries active.
            // Isolate pass groups when a graph attachment is sampled by another pass;
            // otherwise retain sharing, including cached cross-callback references.
            var attachments = _uses.Values.SelectMany(uses => uses)
                .Where(use => use.State is TextureState.ColorAttachment or TextureState.DepthStencilAttachment)
                .Select(use => Canonical(context.Resolve(use.Resource))).ToHashSet(ReferenceEqualityComparer.Instance);
            bool attachmentAlias = _uses.Values.SelectMany(uses => uses)
                .Any(use => use.State == TextureState.Sampled && attachments.Contains(Canonical(context.Resolve(use.Resource))));
            _registrations.MaterializeResources(active, shareTables: !attachmentAlias);
            if (_allowed is not null)
            {
                foreach (GraphicsPipelinePass pass in context.LivePasses.Where(Belongs))
                {
                    _admissions!.Add(pass, CreateAdmission(new(_allowed[pass], ReferenceEqualityComparer.Instance)));
                }
            }
        }
        catch
        {
            _registrations.Invalidate();
            throw;
        }
        finally
        {
            _collectingDeclarations = false;
            _preparation = null;
        }
    }

    public void Dispose()
    {
        _registrations.Dispose();
        while (_owned.Count != 0)
        {
            _owned[^1].Dispose();
            _owned.RemoveAt(_owned.Count - 1);
        }

        _samplers.Clear();
        _lookups.Clear();
        _allowed?.Clear();
        _admissions?.Clear();
        _uses.Clear();
        _byResources.Clear();
        _modules.Clear();
        _moduleScopes.Clear();
        _disposed = true;
    }

    internal static PipelineShaderResourceOwner Get(GraphicsPipelineBuilder graph)
    {
        if (graph.SessionScope is { } scope)
        {
            object key = graph.RendererStorage is { RetainedMode: true } data ? data : scope;
            if (!graph.ScopedShaderOwners.TryGetValue(key, out PipelineShaderResourceOwner? resources))
            {
                resources = new(graph);
                graph.Retain(resources);
                graph.ScopedShaderOwners.Add(key, resources);
            }

            return resources;
        }

        return graph.GetOrAddExtension(owner =>
        {
            var resources = new PipelineShaderResourceOwner(owner);
            owner.ShaderResourceOwner = resources;
            owner.Retain(resources);
            return resources;
        });
    }

    internal PipelineBindingLookup Lookup(GraphicsPipelinePass pass)
    {
        Validate();
        return _lookups.GetValueOrDefault(pass) ?? throw new ArgumentException("This pass has no prepared shader declarations.");
    }

    internal Action<IReadOnlyCollection<IShaderReference>> Admission(IReadOnlyList<ShaderResources> resources) => _admissions![Pass(resources[0])];

    internal void Bind(ShaderResources resources, IRenderEncoder encoder) => ((ModuleResources)resources).BindRender(encoder);

    internal void Bind(ShaderResources resources, IComputeEncoder encoder) => ((ModuleResources)resources).BindCompute(encoder);

    internal void ValidateResource(GraphicsPipelineResource resource)
    {
        if (!ReferenceEquals(resource.Owner, _graph))
        {
            throw new ArgumentException("The logical resource belongs to another graph.");
        }
    }

    internal void ValidateLookup(ShaderResources resources, GraphicsPipelinePass pass)
    {
        Validate();
        if (!_byResources.TryGetValue(resources, out GraphicsPipelinePass? consumer) || !ReferenceEquals(consumer, pass))
        {
            throw new ArgumentException("Shader references belong to another graph or pass.");
        }

        if (!resources.IsReady)
        {
            throw new InvalidOperationException("The pass references are not ready for recording.");
        }
    }

    internal IReadOnlyList<ShaderResources> SelectArguments(IShaderReferenceMetadata references, GraphicsPipelinePass pass, IReadOnlyList<GraphicsPipelineTexture> outputs, bool graphics)
        => SelectArguments(references.References, pass, outputs, graphics);

    internal IReadOnlyList<ShaderResources> DeclaredArguments(GraphicsPipelinePass pass, IReadOnlyList<GraphicsPipelineTexture> outputs, bool graphics)
    {
        ShaderResources core = Lookup(pass).Core;
        ValidateExecution(core, pass, outputs, graphics);
        return Array.AsReadOnly(new[] { core });
    }

    internal ShaderResources CreateModule()
    {
        ValidateBuilding();
        var core = new ModuleResources(this, _registrations.CreateShaderResources());
        _moduleScopes.Add(core);
        return core;
    }

    internal void Attach(GraphicsPipelinePass pass, ShaderResources resources)
    {
        ValidateBuilding();
        ValidateModule(resources);
        if (!ReferenceEquals(pass.Owner, _graph) || _byResources.ContainsKey(resources))
        {
            throw new ArgumentException("Prepared payloads belong to one declaring pass.");
        }

        _byResources.Add(resources, pass);
        if (!_modules.TryGetValue(pass, out List<ShaderResources>? modules))
        {
            modules = [];
            _modules.Add(pass, modules);
        }

        modules.Add(resources);
    }

    internal void ValidateModule(ShaderResources resources)
    {
        ValidateBuilding();
        if (!_registrations.Owns(resources))
        {
            throw new ArgumentException("The prepared payload belongs to another graph.");
        }
    }

    internal void ValidateExecution(ShaderResources resources, GraphicsPipelinePass pass, IReadOnlyList<GraphicsPipelineTexture> outputs, bool graphics)
    {
        ValidateLookup(resources, pass);
        IReadOnlyList<GraphicsPipelineUse> uses = _uses[pass];
        bool declaredGraphics = uses.Any(use => use.State is TextureState.ColorAttachment or TextureState.DepthStencilAttachment);
        if (declaredGraphics != graphics || outputs.Any(output => !uses.Any(use => ReferenceEquals(use.Resource, output) && use.State == TextureState.ColorAttachment)))
        {
            throw new ArgumentException("The execution attachments or shader role differ from the pass declarations.");
        }
    }

    internal IGraphicsTextureView Texture(ShaderResources resources, GraphicsPipelineTexture texture, TextureViewDesc? desc) => Preparation().CreateTextureView(Pass(resources), texture, desc);

    internal IGraphicsTextureView BorrowedView(ShaderResources resources, GraphicsPipelineTexture texture, IGraphicsTextureView view)
    {
        if (!ReferenceEquals(Preparation().GetTexture(Pass(resources), texture), view.Texture))
        {
            throw new ArgumentException("The borrowed view does not refer to the declared image.");
        }

        return view;
    }

    internal IGraphicsBuffer<T> Buffer<T>(ShaderResources resources, GraphicsPipelineBuffer<T> buffer, ArgumentBufferAccess access)
        where T : unmanaged => Preparation().GetBuffer(Pass(resources), buffer, access);

    internal IGraphicsShaderDataBuffer<T> Buffer<T>(ShaderResources resources, GraphicsPipelineShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments => Preparation().GetShaderDataBuffer(Pass(resources), buffer);

    internal IGraphicsSampler Sampler(ShaderResources resources, GraphicsPipelineSampler sampler) => Preparation().GetSampler(Pass(resources), sampler);

    internal IGraphicsSampler Sampler(SamplerDesc desc)
    {
        ValidateBuilding();
        if (!_samplers.TryGetValue(desc, out IGraphicsSampler? sampler))
        {
            if (_data is { RetainedMode: true })
            {
                sampler = _data.RetainedSampler(_registrations.Device, desc);
            }
            else if (_assets is { } assets)
            {
                using var signature = new SessionSignatureBuilder("sampler/v1");
                signature.Add(desc);
                sampler = assets.Acquire(signature.Finish(), 0, () => _registrations.Device.CreateSampler(desc));
            }
            else
            {
                if (_data is not null)
                {
                    _owned.Add(_data.ReserveRecording());
                }

                sampler = _registrations.Device.CreateSampler(desc);
            }

            if (_assets is null && _data is not { RetainedMode: true })
            {
                _owned.Add(sampler);
            }

            _samplers.Add(desc, sampler);
        }

        return sampler;
    }

    internal void ValidateBuilding()
    {
        Validate();
        if (!_collectingDeclarations && (!_graph.IsBuilding || _prepared))
        {
            throw new InvalidOperationException("Pass shader declarations are closed.");
        }
    }

    // Detached allocation membership snapshot; native refreshed closure admission runs per execution.
    // Whole-buffer aggregate metadata may conservatively retain old dependencies and reject valid uses.
    private static Action<IReadOnlyCollection<IShaderReference>> CreateAdmission(Dictionary<object, ArgumentBufferAccess> declarations)
        => references =>
        {
            foreach (IShaderReference reference in references)
            {
                // ReadWrite is a writable descriptor capability, including write-only registrations.
                // Actual read/write hazards remain the pass's declared BarrierScope.
                ArgumentBufferAccess access = reference.BufferAccess switch
                {
                    ShaderBufferAccess.ReadOnly => ArgumentBufferAccess.Read,
                    ShaderBufferAccess.ReadWrite => ArgumentBufferAccess.Write,
                    _ => throw new ArgumentException("The shader reference has an unsupported binding access."),
                };
                CheckAllowed(declarations, reference.Resource, access);
            }
        };

    private static object Canonical(object resource) => resource is IGraphicsTextureView view ? view.Texture : resource;

    private static void CheckAllowed(Dictionary<object, ArgumentBufferAccess> declarations, object resource, ArgumentBufferAccess access)
    {
        if (!declarations.TryGetValue(Canonical(resource), out ArgumentBufferAccess declared) || (access & ~declared) != 0)
        {
            throw new ArgumentException("A shader reference uses an allocation or access absent from this pass's declarations.");
        }
    }

    private IReadOnlyList<ShaderResources> SelectArguments(IReadOnlyList<IShaderReference> references, GraphicsPipelinePass pass, IReadOnlyList<GraphicsPipelineTexture> outputs, bool graphics)
    {
        IReadOnlyList<ShaderResources> resources = DeclaredArguments(pass, outputs, graphics);
        _admissions![pass](references);
        return resources;
    }

    private void CheckAllowed(GraphicsPipelinePass pass, object resource, ArgumentBufferAccess access)
        => CheckAllowed(_allowed![pass], resource, access);

    private GraphicsPipelinePass Pass(ShaderResources resources) => _byResources.GetValueOrDefault(resources) ?? throw new InvalidOperationException("The prepared payload has no pass.");

    private GraphicsPipelinePreparationContext Preparation() => _preparation ?? throw new InvalidOperationException("Graph allocations resolve only during preparation.");

    private bool Belongs(GraphicsPipelinePass pass) => _data is { RetainedMode: true } ? ReferenceEquals(pass.RendererStorage, _data) : ReferenceEquals(pass.SessionScope, _scope) && pass.RendererStorage is not { RetainedMode: true };

    private sealed class ModuleResources : ShaderResources
    {
        private readonly PipelineShaderResourceOwner _owner;

        internal ModuleResources(PipelineShaderResourceOwner owner, ShaderResources resources)
            : base(resources)
        {
            _owner = owner;
            ValidateBeforeCollection(owner.ValidateBuilding);
        }

        public override ShaderResources CreateSibling() => _owner.CreateModule();

        internal void Inspect(Action<object, ulong, ulong, ArgumentBufferAccess> inspect) => InspectBindingRanges(inspect);

        internal void CoRecord(ShaderResources other) => JoinOperation(other);

        internal void SameTable(ShaderResources other) => JoinTable(other);

        internal void BindRender(IRenderEncoder encoder) => Bind(encoder);

        internal void BindCompute(IComputeEncoder encoder) => Bind(encoder);
    }
}

namespace Lumyte.Graphics.Pipelines;

/// <summary>Freezes typed resource provenance, accesses, effects and optional root acquisition.</summary>
/// <typeparam name="T">The input payload type.</typeparam>
/// <typeparam name="TResult">The output payload type.</typeparam>
public sealed class GraphicsStageContract<T, TResult>
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsStageContract{T, TResult}"/> class.</summary>
    /// <param name="input">The exact input schema.</param>
    /// <param name="output">The exact output schema.</param>
    /// <param name="origins">One origin for every output resource.</param>
    /// <param name="accesses">The fixed resource accesses.</param>
    /// <param name="effects">The observable CPU effects.</param>
    /// <param name="exports">Optional externally observable final accesses.</param>
    /// <param name="references">Optional exact opaque GPU reference requirements.</param>
    /// <param name="inputProjection">Root-only projection from acquired values.</param>
    /// <param name="validateInput">Root-only validation before acquisition.</param>
    public GraphicsStageContract(GraphicsShape<T> input, GraphicsShape<TResult> output, IReadOnlyList<GraphicsResourceOrigin> origins, IReadOnlyList<GraphicsResourceAccess> accesses, GraphicsStageEffects effects, IReadOnlyList<GraphicsResourceExport>? exports = null, IReadOnlyList<GraphicsReferenceRequirement>? references = null, Func<GraphicsInputProjection<T>, TResult>? inputProjection = null, Action<T>? validateInput = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(origins);
        ArgumentNullException.ThrowIfNull(accesses);
        if (!Enum.IsDefined(effects) || origins.Count > 65536 || accesses.Count > 262144 || exports?.Count > 65536 || references?.Count > 262144)
        {
            throw new ArgumentException("Unknown effects or contract declaration budget exceeded.");
        }

        if (validateInput is not null && inputProjection is null)
        {
            throw new ArgumentException("Frame validation requires a root projection.", nameof(validateInput));
        }

        Input = input;
        Output = output;
        Effects = effects;
        Origins = origins.ToArray();
        Accesses = accesses.ToArray();
        Exports = exports?.ToArray() ?? [];
        References = references?.ToArray() ?? [];
        InputProjection = inputProjection;
        ValidateInput = validateInput;
        Validate();
    }

    internal GraphicsShape<T> Input { get; }

    internal GraphicsShape<TResult> Output { get; }

    internal GraphicsStageEffects Effects { get; }

    internal GraphicsResourceOrigin[] Origins { get; }

    internal GraphicsResourceAccess[] Accesses { get; }

    internal GraphicsResourceExport[] Exports { get; }

    internal GraphicsReferenceRequirement[] References { get; }

    internal Func<GraphicsInputProjection<T>, TResult>? InputProjection { get; }

    internal Action<T>? ValidateInput { get; }

    internal void CheckResult(TResult result, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> expected)
    {
        foreach (GraphicsResourceField field in Output.Fields.OfType<GraphicsResourceField>())
        {
            if (!ReferenceEquals(field.Read(result), expected[field]))
            {
                throw new InvalidOperationException("Stage result violates its declared resource provenance.");
            }
        }
    }

    private void Validate()
    {
        bool root = InputProjection is not null;
        if (Output.Fields.Any(field => field is not GraphicsResourceField || ((GraphicsResourceField)field).IsNative) || (!root && Input.Fields.OfType<GraphicsResourceField>().Any(field => field.IsNative)))
        {
            throw new ArgumentException("Native acquisition and CPU getter fields belong only to the root input schema.");
        }

        var outputFields = Output.Fields.OfType<GraphicsResourceField>().ToHashSet();
        var seen = new HashSet<GraphicsResourceField>();
        foreach (GraphicsResourceOrigin origin in Origins)
        {
            if (origin is null || origin.Output is null || origin.Source is null || !outputFields.Contains(origin.Output) || !seen.Add(origin.Output))
            {
                throw new ArgumentException("Origins must describe each output resource exactly once.");
            }

            GraphicsResourceDescriptor source = origin.Source switch
            {
                GraphicsResourceSource.FieldSource field when Input.Fields.Contains(field.Input) && (!root || field.Input.IsNative) => field.Input.Descriptor,
                GraphicsResourceSource.LogicalSource logical when !root => logical.Resource.Descriptor,
                GraphicsResourceSource.AllocationSource allocation when !root => allocation.Descriptor,
                _ => throw new ArgumentException("Origin does not belong to the input schema or is invalid for a root."),
            };
            if (!origin.Output.Descriptor.Compatible(source))
            {
                throw new ArgumentException("Output resource descriptor differs from its declared origin.");
            }
        }

        if (!seen.SetEquals(outputFields) || (root && (Effects != GraphicsStageEffects.None || Accesses.Length != 0 || Exports.Length != 0 || References.Length != 0)))
        {
            throw new ArgumentException("Incomplete provenance or side effects declared on input acquisition.");
        }

        var allowed = Input.Fields.Concat(Output.Fields).OfType<GraphicsResourceField>().ToHashSet();
        foreach (GraphicsResourceAccess access in Accesses)
        {
            if (access is null || access.Field is null || access.Range is null || !allowed.Contains(access.Field) || !Enum.IsDefined(access.Kind))
            {
                throw new ArgumentException("Access uses a foreign field or invalid declaration.");
            }

            GraphicsContractValidation.Access(access);
        }

        foreach (GraphicsResourceExport export in Exports)
        {
            if (export is null || export.Field is null || !allowed.Contains(export.Field))
            {
                throw new ArgumentException("Export uses a foreign field.");
            }

            GraphicsContractValidation.Access(new(export.Field, GraphicsAccessKind.Reference, export.State, export.Scope, GraphicsResourceRange.Whole), true);
        }

        foreach (GraphicsReferenceRequirement reference in References)
        {
            switch (reference)
            {
                case GraphicsReferenceRequirement.ResourceReference resource when allowed.Contains(resource.Field):
                    GraphicsResourceAccess access = GraphicsContractValidation.ReferenceAccess(resource, Accesses);
                    GraphicsContractValidation.Reference(resource, access.Scope);

                    break;
                case GraphicsReferenceRequirement.SamplerReference sampler:
                    new GraphicsPipelineTemplateBuilder().AddPass("validate-sampler", _ => { }).UseSampler(sampler.Description);
                    break;
                default:
                    throw new ArgumentException("Reference uses a foreign field or invalid declaration.");
            }
        }
    }
}

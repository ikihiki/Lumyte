using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Lumyte.Graphics.Abstractions;

/// <summary>Owns an opaque shader binary containing target code and compilation metadata.</summary>
public sealed class ShaderArtifact
{
    private const uint Magic = 0x4448534C;
    private readonly byte[] _binary;
    private readonly ShaderStage _stage;
    private readonly string _entry;
    private readonly string _compiler;
    private readonly TargetRange[] _targets;

    /// <summary>Initializes a new instance of the <see cref="ShaderArtifact"/> class.</summary>
    /// <param name="binary">The complete versioned shader binary, copied and validated.</param>
    public ShaderArtifact(ReadOnlySpan<byte> binary)
        : this(binary.ToArray())
    {
    }

    private ShaderArtifact(byte[] binary)
    {
        _binary = binary;
        using var stream = new MemoryStream(_binary, false);
        using var reader = new BinaryReader(stream, new UTF8Encoding(false, true));
        try
        {
            if (reader.ReadUInt32() != Magic || reader.ReadUInt32() != 1)
            {
                throw new ArgumentException("Unknown shader binary format.", nameof(binary));
            }

            var stage = (ShaderStage)reader.ReadUInt32();
            string entry = reader.ReadString();
            string compiler = reader.ReadString();
            string layout = reader.ReadString();
            if (!Enum.IsDefined(stage) || string.IsNullOrWhiteSpace(entry) || string.IsNullOrWhiteSpace(compiler) || layout != "row-major")
            {
                throw new ArgumentException("Invalid compilation metadata.", nameof(binary));
            }

            uint count = reader.ReadUInt32();
            var targets = new HashSet<ShaderTarget>();
            if (count == 0 || count > (uint)Enum.GetValues<ShaderTarget>().Length)
            {
                throw new ArgumentException("Invalid target count.", nameof(binary));
            }

            _stage = stage;
            _entry = entry;
            _compiler = compiler;
            _targets = new TargetRange[count];
            for (int i = 0; i < count; i++)
            {
                var target = (ShaderTarget)reader.ReadUInt32();
                if (!Enum.IsDefined(target) || !targets.Add(target))
                {
                    throw new ArgumentException("Unknown or duplicate target.", nameof(binary));
                }

                byte[] code = ReadCode(reader);
                int codeOffset = checked((int)stream.Position) - code.Length;
                string reflectionJson = reader.ReadString();

                // Strict UTF-8 validation above makes this the exact byte count in
                // the binary, excluding the variable-length string prefix.
                int reflectionLength = Encoding.UTF8.GetByteCount(reflectionJson);
                _targets[i] = new(target, codeOffset, code.Length, checked((int)stream.Position) - reflectionLength, reflectionLength);
                if (target == ShaderTarget.SpirV && (code.Length < 20 || code.Length % 4 != 0 || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(code) != 0x07230203))
                {
                    throw new ArgumentException("Invalid SPIR-V code.", nameof(binary));
                }

                if (target == ShaderTarget.Wgsl)
                {
                    _ = new UTF8Encoding(false, true).GetCharCount(code);
                }

                if (stage is ShaderStage.Mesh or ShaderStage.Task)
                {
                    _ = MeshShaderMetadata.Read(new(target, stage, entry, compiler, layout, code, reflectionJson));
                }

                if (stage == ShaderStage.Fragment)
                {
                    MeshShaderMetadata.ValidateFragmentIntegrity(new(target, stage, entry, compiler, layout, code, reflectionJson));
                }

                using var reflection = JsonDocument.Parse(reflectionJson);
                if (reflection.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new ArgumentException("Invalid reflection.", nameof(binary));
                }
            }

            if (stream.Position != stream.Length)
            {
                throw new ArgumentException("Trailing shader binary data.", nameof(binary));
            }
        }
        catch (EndOfStreamException error)
        {
            throw new ArgumentException("Truncated shader binary.", nameof(binary), error);
        }
    }

    /// <summary>Gets the retained binary size for memory accounting.</summary>
    public int BinaryLength => _binary.Length;

    /// <summary>Loads the complete shader binary from a DLL resource.</summary>
    /// <param name="assembly">The DLL containing the binary.</param>
    /// <param name="resourceName">The exact resource name.</param>
    /// <returns>The validated opaque artifact.</returns>
    public static ShaderArtifact LoadEmbedded(Assembly assembly, string resourceName)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);
        using Stream resource = assembly.GetManifestResourceStream(resourceName) ?? throw new InvalidOperationException("Embedded shader binary was not found.");
        if (!resource.CanSeek)
        {
            return Load(resource);
        }

        byte[] binary = new byte[checked((int)(resource.Length - resource.Position))];
        resource.ReadExactly(binary);
        return new(binary);
    }

    /// <summary>Loads a compiled artifact from the current position, leaving the input open.</summary>
    /// <param name="input">The borrowed binary stream.</param>
    /// <returns>The validated artifact owning its binary.</returns>
    public static ShaderArtifact Load(Stream input)
    {
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        return new(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)));
    }

    /// <summary>Loads a compiled artifact asynchronously, leaving the input open.</summary>
    /// <param name="input">The borrowed binary stream.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The validated artifact owning its binary.</returns>
    public static async ValueTask<ShaderArtifact> LoadAsync(Stream input, CancellationToken cancellationToken = default)
    {
        using var bytes = new MemoryStream();
        await input.CopyToAsync(bytes, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)));
    }

    /// <summary>Packs one online target into the same binary format used offline.</summary>
    /// <param name="target">The compiler target.</param>
    /// <param name="stage">The compiled stage.</param>
    /// <param name="entryPoint">The compiled entry.</param>
    /// <param name="compilerVersion">The actual compiler version output.</param>
    /// <param name="code">The generated code.</param>
    /// <param name="reflectionJson">The corresponding reflection.</param>
    /// <returns>The validated single-target binary.</returns>
    public static ShaderArtifact PackTarget(ShaderTarget target, ShaderStage stage, string entryPoint, string compilerVersion, ReadOnlySpan<byte> code, string reflectionJson)
        => PackTargets([new(target, stage, entryPoint, compilerVersion, "row-major", code.ToArray(), reflectionJson)]);

    /// <summary>Packs one or more target results into a single opaque binary.</summary>
    /// <param name="targets">Distinct targets with matching compilation metadata.</param>
    /// <returns>The validated single or full-target binary.</returns>
    public static ShaderArtifact PackTargets(IReadOnlyList<ShaderTargetData> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        if (targets.Count == 0)
        {
            throw new ArgumentException("At least one target is required.", nameof(targets));
        }

        ShaderTargetData first = targets[0];
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, Encoding.UTF8, true))
        {
            writer.Write(Magic);
            writer.Write(1u);
            writer.Write((uint)first.Stage);
            writer.Write(first.EntryPoint);
            writer.Write(first.CompilerVersion);
            writer.Write(first.MatrixLayout);
            writer.Write((uint)targets.Count);
            foreach (ShaderTargetData data in targets)
            {
                if (data.Stage != first.Stage || data.EntryPoint != first.EntryPoint || data.CompilerVersion != first.CompilerVersion || data.MatrixLayout != first.MatrixLayout)
                {
                    throw new ArgumentException("Target compilation metadata must match.", nameof(targets));
                }

                writer.Write((uint)data.Target);
                writer.Write(data.Code.Length);
                writer.Write(data.Code);
                writer.Write(data.ReflectionJson);
            }
        }

        return new(bytes.ToArray());
    }

    /// <summary>Extracts a backend's code and metadata without caller-supplied entry or stage.</summary>
    /// <param name="target">The backend's required target.</param>
    /// <returns>The matching compilation data.</returns>
    public ShaderTargetData GetTarget(ShaderTarget target)
    {
        // Keep the retained data in the original binary. Each caller still
        // owns its mutable code array, even when an artifact is shared.
        TargetRange range = FindTarget(target);
        byte[] code = _binary.AsSpan(range.CodeOffset, range.CodeLength).ToArray();
        return new(target, _stage, _entry, _compiler, "row-major", code, ReadReflection(range));
    }

    /// <summary>Reads the shader reflection for the device without copying the compiled code.</summary>
    /// <param name="caps">Capabilities of the device that will execute the shader.</param>
    /// <returns>The reflection JSON for the selected shader.</returns>
    public string GetReflectionJson(DeviceCaps caps)
    {
        ArgumentNullException.ThrowIfNull(caps);
        return ReadReflection(FindTarget(caps.ShaderTarget));
    }

    /// <summary>Copies the complete opaque binary for storage or transport.</summary>
    /// <returns>A caller-owned copy.</returns>
    public byte[] GetBinary() => (byte[])_binary.Clone();

    private static byte[] ReadCode(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length <= 0 || length > reader.BaseStream.Length - reader.BaseStream.Position)
        {
            throw new ArgumentException("Invalid shader code length.");
        }

        return reader.ReadBytes(length);
    }

    private TargetRange FindTarget(ShaderTarget target)
    {
        foreach (TargetRange range in _targets)
        {
            if (range.Target == target)
            {
                return range;
            }
        }

        throw new NotSupportedException("The shader binary does not contain this backend's target.");
    }

    private string ReadReflection(TargetRange range) => Encoding.UTF8.GetString(_binary, range.ReflectionOffset, range.ReflectionLength);

    private readonly record struct TargetRange(ShaderTarget Target, int CodeOffset, int CodeLength, int ReflectionOffset, int ReflectionLength);
}

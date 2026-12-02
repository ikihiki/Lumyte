using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

class Program
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    static byte[] NormalizeMetadata(PEReader pe, MetadataReader md)
    {
        byte[] bytes = pe.GetMetadata().GetContent().ToArray();
        using var reader = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
        reader.BaseStream.Position = 12;
        int versionLength = reader.ReadInt32();
        reader.BaseStream.Position = (16 + versionLength + 3) & ~3;
        reader.ReadUInt16();
        int streams = reader.ReadUInt16();
        bool found = false;
        for (int i = 0; i < streams; i++)
        {
            int offset = reader.ReadInt32(), size = reader.ReadInt32();
            var name = new List<byte>();
            byte b;
            while ((b = reader.ReadByte()) != 0) name.Add(b);
            reader.BaseStream.Position = (reader.BaseStream.Position + 3) & ~3;
            if (Encoding.UTF8.GetString(name.ToArray()) == "#GUID")
            {
                int index = MetadataTokens.GetHeapOffset(md.GetModuleDefinition().Mvid);
                int at = checked(offset + ((index - 1) * 16));
                if (index < 1 || at + 16 > offset + size) throw new Exception("mvid-bounds");
                if (!bytes.AsSpan(at,16).SequenceEqual(md.GetGuid(md.GetModuleDefinition().Mvid).ToByteArray())) throw new Exception("mvid-location");
                bytes.AsSpan(at,16).Clear();
                found = true;
            }
        }
        if (!found) throw new Exception("guid-stream");
        // RVAs are layout addresses, not signatures or IL. Validate each against
        // the metadata reader, then normalize only these address bytes; complete
        // bodies and static data are independently bound to deployed Webcil bytes.
        int methodOffset = md.GetTableMetadataOffset(TableIndex.MethodDef);
        int methodSize = md.GetTableRowSize(TableIndex.MethodDef);
        for (int i = 0; i < md.GetTableRowCount(TableIndex.MethodDef); i++)
        {
            int at = checked(methodOffset + i * methodSize);
            int rva = md.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(i + 1)).RelativeVirtualAddress;
            if (BitConverter.ToInt32(bytes, at) != rva) throw new Exception("method-rva-location");
            bytes.AsSpan(at, 4).Clear();
        }
        int fieldOffset = md.GetTableMetadataOffset(TableIndex.FieldRva);
        int fieldSize = md.GetTableRowSize(TableIndex.FieldRva);
        for (int i = 0; i < md.GetTableRowCount(TableIndex.FieldRva); i++)
        {
            int at = checked(fieldOffset + i * fieldSize);
            int index = fieldSize == 6 ? BitConverter.ToUInt16(bytes, at + 4)
                : fieldSize == 8 ? BitConverter.ToInt32(bytes, at + 4) : throw new Exception("field-rva-row-size");
            int rva = md.GetFieldDefinition(MetadataTokens.FieldDefinitionHandle(index)).GetRelativeVirtualAddress();
            if (BitConverter.ToInt32(bytes, at) != rva) throw new Exception("field-rva-location");
            bytes.AsSpan(at, 4).Clear();
        }
        return bytes;
    }
    static object Read(string path, string framework)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        var methods = new List<object>();
        foreach (var handle in md.MethodDefinitions)
        {
            var method = md.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0) continue;
            var body = pe.GetMethodBody(method.RelativeVirtualAddress);
            var owner = md.GetTypeDefinition(method.GetDeclaringType());
            methods.Add(new { token = MetadataTokens.GetToken(handle), name = md.GetString(owner.Namespace) + "." + md.GetString(owner.Name) + "::" + md.GetString(method.Name), il = Hash(body.GetILBytes()!), body.MaxStack, body.LocalVariablesInitialized, localSignature = MetadataTokens.GetToken(body.LocalSignature), exceptions = body.ExceptionRegions.Select(r => new { kind = (int)r.Kind, r.TryOffset, r.TryLength, r.HandlerOffset, r.HandlerLength, r.FilterOffset, catchType = MetadataTokens.GetToken(r.CatchType) }).ToArray() });
        }
        var resources = pe.PEHeaders.CorHeader!.ResourcesDirectory;
        byte[] resourceBytes = resources.Size == 0 ? Array.Empty<byte>() : pe.GetSectionData(resources.RelativeVirtualAddress).GetContent(0, resources.Size).ToArray();
        var fields = new List<object>();
        var fieldSizes = new Dictionary<int,int>();
        foreach (var h in md.FieldDefinitions)
        {
            var field = md.GetFieldDefinition(h);
            int rva = field.GetRelativeVirtualAddress();
            if (rva == 0) continue;
            var sig = md.GetBlobReader(field.Signature);
            if (sig.ReadByte() != 6) throw new Exception("field-signature-header");
            byte kind = sig.ReadByte();
            while (kind is 0x1f or 0x20) { sig.ReadTypeHandle(); kind = sig.ReadByte(); }
            int size;
            if (kind == 0x11)
            {
                var type = sig.ReadTypeHandle();
                if (type.Kind != HandleKind.TypeDefinition) throw new Exception("field-type-not-local");
                size = md.GetTypeDefinition((TypeDefinitionHandle)type).GetLayout().Size;
            }
            else size = kind switch { 2 or 4 or 5 => 1, 3 or 6 or 7 => 2, 8 or 9 or 12 => 4, 10 or 11 or 13 => 8, _ => throw new Exception("unsupported-field-signature:" + Convert.ToHexString(md.GetBlobBytes(field.Signature))) };
            if (size <= 0) throw new Exception("field-layout-size");
            fieldSizes.Add(MetadataTokens.GetToken(h),size);
            fields.Add(new { token = MetadataTokens.GetToken(h), size, hash = Hash(pe.GetSectionData(rva).GetContent(0,size).ToArray()) });
        }
        string name = Path.GetFileNameWithoutExtension(path);
        string wasm = Directory.GetFiles(framework,name+".*.wasm").Single(p => Path.GetFileName(p).Length == name.Length + 16);
        byte[] deployed = File.ReadAllBytes(wasm);
        int webcil = deployed.AsSpan().IndexOf("WbIL"u8);
        if (webcil < 0 || BitConverter.ToUInt32(deployed,webcil+4) != 0) throw new Exception("webcil-header-version");
        int sectionCount = BitConverter.ToUInt16(deployed,webcil+8);
        if (sectionCount != pe.PEHeaders.SectionHeaders.Length) throw new Exception("webcil-section-count");
        int Map(int rva, int size)
        {
            for (int i=0;i<sectionCount;i++)
            {
                int header=webcil+28+i*16;
                int va=BitConverter.ToInt32(deployed,header+4), rawSize=BitConverter.ToInt32(deployed,header+8), rawOffset=BitConverter.ToInt32(deployed,header+12);
                if (rva>=va && size>=0 && rva-va<=rawSize-size)
                {
                    int at=checked(webcil+rawOffset+rva-va);
                    if (at<0 || size>deployed.Length-at) throw new Exception("webcil-range");
                    return at;
                }
            }
            throw new Exception("webcil-rva");
        }
        int cliRva=BitConverter.ToInt32(deployed,webcil+12);
        if (cliRva != pe.PEHeaders.PEHeader!.CorHeaderTableDirectory.RelativeVirtualAddress) throw new Exception("webcil-cli-rva");
        int cliAt=Map(cliRva,72), mdRva=BitConverter.ToInt32(deployed,cliAt+8), mdSize=BitConverter.ToInt32(deployed,cliAt+12);
        byte[] rawMetadata=pe.GetMetadata().GetContent().ToArray();
        bool metadataCopied=rawMetadata.AsSpan().SequenceEqual(deployed.AsSpan(Map(mdRva,mdSize),mdSize));
        bool methodBodiesCopied=md.MethodDefinitions.All(h=>
        {
            int rva=md.GetMethodDefinition(h).RelativeVirtualAddress;
            if(rva==0) return true;
            int size=pe.GetMethodBody(rva).Size;
            return pe.GetSectionData(rva).GetContent(0,size).AsSpan().SequenceEqual(deployed.AsSpan(Map(rva,size),size));
        });
        bool resourcesCopied=resources.Size==0 || resourceBytes.AsSpan().SequenceEqual(deployed.AsSpan(Map(resources.RelativeVirtualAddress,resources.Size),resources.Size));
        bool fieldDataCopied=md.FieldDefinitions.All(h=>
        {
            int rva=md.GetFieldDefinition(h).GetRelativeVirtualAddress();
            if(rva==0) return true;
            int size=fieldSizes[MetadataTokens.GetToken(h)], at=Map(rva,size);
            return pe.GetSectionData(rva).GetContent(0,size).AsSpan().SequenceEqual(deployed.AsSpan(at,size));
        });
        var sections = pe.PEHeaders.SectionHeaders.Where(s => s.SizeOfRawData > 0).Select(s =>
        {
            byte[] bytes = pe.GetEntireImage().GetContent(s.PointerToRawData,s.SizeOfRawData).ToArray();
            int at = deployed.AsSpan().IndexOf(bytes);
            return new { name = s.Name, bytes = bytes.Length, sha256 = Hash(bytes), presentVerbatimInWasm = at >= 0, uniqueInWasm = at >= 0 && deployed.AsSpan(at + 1).IndexOf(bytes) < 0 };
        }).ToArray();
        return new { file = Path.GetFileName(path), sha256 = Hash(File.ReadAllBytes(path)), normalizedMetadata = Hash(NormalizeMetadata(pe,md)), resourceBytes = resources.Size, resourceHash = Hash(resourceBytes), methods, fieldInitializers = fields, deployedWasmSha256 = Hash(deployed), metadataCopied, methodBodiesCopied, resourcesCopied, fieldDataCopied, sections };
    }
    static void Main(string[] args)
    {
        var rows = Directory.GetFiles(args[0], "Lumyte*.dll").OrderBy(p => p, StringComparer.Ordinal).Select(p => new { name = Path.GetFileName(p), baseline = Read(p,args[2]), candidate = Read(Path.Combine(args[1], Path.GetFileName(p)),args[3]) }).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new { dataOnly = true, assemblyExecution = false, normalization = "exact module MVID and validated MethodDef/FieldRVA address bytes only; signatures/attributes and complete bodies/static data checked", rows }));
    }
}

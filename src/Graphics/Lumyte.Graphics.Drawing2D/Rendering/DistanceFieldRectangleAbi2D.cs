using System.Text.Json;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal static class DistanceFieldRectangleAbi2D
{
    internal static void Validate(ShaderArtifact artifact, ShaderTarget target)
    {
        using var document = JsonDocument.Parse(artifact.GetTarget(target).ReflectionJson);
        JsonElement parameters = document.RootElement.GetProperty("parameters");
        Check<DistanceFieldRectangleRecord2D>(parameters, 144, [0, 16, 32, 48, 64, 80, 96, 112, 128]);
        Check<DistanceFieldBinding2D>(parameters, 32, [0, 16]);
        Check<DistanceFieldRectanglePlacement2D>(parameters, 64, [0, 16, 32, 48]);
        Check<DistanceFieldRectangleReference2D>(parameters, 8, [0, 4]);
        Check<DistanceFieldRectangleBatch2D>(parameters, 96, [0, 16, 32, 48, 64, 72, 76, 80]);
    }

    private static void Check<T>(JsonElement parameters, int size, int[] offsets)
        where T : struct, IShaderArguments
    {
        JsonElement probe = parameters.EnumerateArray().Single(element => element.GetProperty("name").GetString() == "__lumyte_schema_" + T.ShaderTypeName);
        JsonElement pointer = probe.GetProperty("type").GetProperty("resultType");
        JsonElement type = pointer.TryGetProperty("valueType", out JsonElement value) ? value : pointer.GetProperty("elementType");
        int actualSize = type.GetProperty("sizes").EnumerateArray().Single(element => element.GetProperty("kind").GetString() == "uniform").GetProperty("value").GetInt32();
        IReadOnlyList<ShaderTransferField> codec = T.TransferFields;
        JsonElement[] fields = type.GetProperty("fields").EnumerateArray().ToArray();
        if (actualSize != size || fields.Length != offsets.Length || codec.Count != fields.Length)
        {
            throw new NotSupportedException("The shader target does not implement the distance-field rectangle ABI: " + T.ShaderTypeName);
        }

        for (int index = 0; index < fields.Length; index++)
        {
            JsonElement binding = fields[index].GetProperty("binding");
            if (fields[index].GetProperty("name").GetString() != codec[index].Path || binding.GetProperty("offset").GetInt32() != offsets[index]
                || binding.GetProperty("size").GetInt32() != codec[index].Size)
            {
                throw new NotSupportedException("The generated codec differs from the distance-field rectangle ABI: " + T.ShaderTypeName);
            }
        }
    }
}

using System.Reflection;
using System.Reflection.Emit;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Guards selection-time native recording rather than equivalent final pixels.</summary>
[Trait("Execution", "Integration")]
public sealed partial class ImmediateRootCommandTests
{
    private static IEnumerable<(OpCode Code, MemberInfo? Member)> Instructions(MethodInfo method)
    {
        byte[] bytes = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null)!).ToDictionary(code => code.Value);
        for (int offset = 0; offset < bytes.Length;)
        {
            short value = bytes[offset++];
            if (value == 0xfe)
            {
                value = unchecked((short)(0xfe00 | bytes[offset++]));
            }

            OpCode code = codes[value];
            MemberInfo? member = null;
            int size = code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (BitConverter.ToInt32(bytes, offset) * 4),
                _ => 4,
            };
            if (code.OperandType is OperandType.InlineMethod or OperandType.InlineField)
            {
                member = method.Module.ResolveMember(BitConverter.ToInt32(bytes, offset), method.DeclaringType?.GetGenericArguments(), method.IsGenericMethod ? method.GetGenericArguments() : null);
            }

            offset += size;
            yield return (code, member);
        }
    }
}

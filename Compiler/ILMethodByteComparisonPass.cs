using System.Collections.Generic;
using System.Reflection.Metadata;

namespace Compiler;

// IL has no byte arithmetic: a byte is loaded as an int, and `b > 100` is a
// signed comparison. An int is 8 bits here, so a signed comparison would see
// a byte of 128 and more as negative. When neither operand can be negative
// (bytes, constants from 0 to 255 and what +, *, &, |, ^, >>, / and % make
// of them) the comparison becomes the unsigned one, which is also shorter.
//
// Runs on the undisturbed IL, right after the evaluation stack is known.
class ILMethodByteComparisonPass : ICompilerMethodPass
{
    private static readonly Dictionary<ILOpCode, ILOpCode> Unsigned = new()
    {
        [ILOpCode.Blt] = ILOpCode.Blt_un, [ILOpCode.Blt_s] = ILOpCode.Blt_un_s,
        [ILOpCode.Ble] = ILOpCode.Ble_un, [ILOpCode.Ble_s] = ILOpCode.Ble_un_s,
        [ILOpCode.Bgt] = ILOpCode.Bgt_un, [ILOpCode.Bgt_s] = ILOpCode.Bgt_un_s,
        [ILOpCode.Bge] = ILOpCode.Bge_un, [ILOpCode.Bge_s] = ILOpCode.Bge_un_s,
        [ILOpCode.Clt] = ILOpCode.Clt_un, [ILOpCode.Cgt] = ILOpCode.Cgt_un,
    };

    public void Execute(CompilerMethodContext context)
    {
        if (context.Method.IsAbstract)
            return;
        foreach (var line in context.Lines)
        {
            if (!Unsigned.TryGetValue(line.OpCode, out var unsigned) || Previous(line) is not ILOperation right)
                continue;
            bool sawByte = false;
            if (NeverNegative(right, ref sawByte) && Below(right) is ILOperation left && NeverNegative(left, ref sawByte) && sawByte)
            {
                line.OpCode = unsigned;
                line.Operation = CommandMap.Get(unsigned);
            }
        }
    }

    // The one instruction before this one (null where paths join).
    private static ILOperation Previous(ILOperation line)
    {
        do
        {
            if (line.PreviousInstructions.Count != 1)
                return null;
            line = line.PreviousInstructions[0];
        } while (line.OpCode == ILOpCode.Nop);
        return line.StackContent == null ? null : line;
    }

    // The instruction that pushed the value under the one `line` pushed.
    private static ILOperation Below(ILOperation line)
    {
        int depth = line.StackContent.Count;
        do
            line = Previous(line);
        while (line != null && line.StackContent.Count >= depth);
        return line;
    }

    private static bool NeverNegative(ILOperation line, ref bool sawByte)
    {
        if (line.StackContent.Count == 0)
            return false;
        switch (line.OpCode)
        {
            case ILOpCode.Ldc_i4_0: case ILOpCode.Ldc_i4_1: case ILOpCode.Ldc_i4_2:
            case ILOpCode.Ldc_i4_3: case ILOpCode.Ldc_i4_4: case ILOpCode.Ldc_i4_5:
            case ILOpCode.Ldc_i4_6: case ILOpCode.Ldc_i4_7: case ILOpCode.Ldc_i4_8:
                return true;
            case ILOpCode.Ldc_i4: case ILOpCode.Ldc_i4_s:
                return line.OriginalParameter is int value && value is >= 0 and <= 255;
            case ILOpCode.Conv_u1:
                sawByte = true;
                return true;
            case ILOpCode.Ldloc_0: case ILOpCode.Ldloc_1: case ILOpCode.Ldloc_2: case ILOpCode.Ldloc_3:
            case ILOpCode.Ldloc_s: case ILOpCode.Ldloc:
            case ILOpCode.Ldarg_0: case ILOpCode.Ldarg_1: case ILOpCode.Ldarg_2: case ILOpCode.Ldarg_3:
            case ILOpCode.Ldarg_s: case ILOpCode.Ldarg:
            case ILOpCode.Ldfld: case ILOpCode.Ldsfld: case ILOpCode.Ldelem_u1:
            case ILOpCode.Call: case ILOpCode.Callvirt:
                if (line.StackContent[^1] != typeof(byte))
                    return false;
                sawByte = true;
                return true;
            case ILOpCode.Add: case ILOpCode.Mul: case ILOpCode.And: case ILOpCode.Or: case ILOpCode.Xor:
            case ILOpCode.Shr: case ILOpCode.Shr_un: case ILOpCode.Div: case ILOpCode.Rem:
                return Previous(line) is ILOperation right && NeverNegative(right, ref sawByte)
                    && Below(right) is ILOperation left && NeverNegative(left, ref sawByte);
            default:
                return false;
        }
    }
}

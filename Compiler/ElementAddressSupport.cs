using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;

namespace Compiler;

// Compound assignment to an array element (a[i] += x, a[i]++, a[i] -= x as
// an expression too). Roslyn takes the element's address and reads and
// writes through it:
//
//   <array>; <index>; ldelema T; dup; ldind.*; <value...>; stind.*
//
// Addresses don't exist here, but an element is fully named by its array
// handle and its index (one byte each), so the address is kept as that pair:
// ldelema leaves both on the stack (it emits nothing), the dup copies the
// pair (#stack_duplicate16, two bytes in order), ldind is an element load
// and the matching stind an element store, the same operations a[i] = a[i]
// + x compiles to.
//
// Decode (ILMethodCodePass) lets ldelema/ldind/stind through with a
// placeholder and calls Rewrite before converting parameters: the pattern
// above gets real operations (the IL opcodes stay, so passes that simulate
// the IL, such as ILStringLifetimePass, still see its real stack effect); anything else (ref a[i] passed to a method, a
// store through a ref parameter) is reported as it always was. The stind is
// paired with its ldelema by nesting (a nested compound assignment in the
// value has its own ldelema ... stind); an address-taking ldelema in the
// value that is not one of these leaves the outer pair unmatched, which is
// reported too, never guessed at.
static class ElementAddressSupport
{
    public static bool Handles(ILOpCode code) => code == ILOpCode.Ldelema || IsLoad(code) || IsStore(code);

    public static OpBase Placeholder(ILOpCode code) => code == ILOpCode.Ldelema ? new OpElementAddress() : new OpBase(0, "");

    private static bool IsLoad(ILOpCode code) => code is ILOpCode.Ldind_i1 or ILOpCode.Ldind_u1 or ILOpCode.Ldind_i2
        or ILOpCode.Ldind_u2 or ILOpCode.Ldind_i4 or ILOpCode.Ldind_u4 or ILOpCode.Ldind_i8 or ILOpCode.Ldind_r4
        or ILOpCode.Ldind_ref;

    private static bool IsStore(ILOpCode code) => code is ILOpCode.Stind_i1 or ILOpCode.Stind_i2 or ILOpCode.Stind_i4
        or ILOpCode.Stind_i8 or ILOpCode.Stind_r4 or ILOpCode.Stind_ref;

    public static void Rewrite(CompilerMethodContext context, List<ILOperation> lines)
    {
        var matched = new HashSet<ILOperation>();
        for (int i = 0; i + 2 < lines.Count; i++)
        {
            if (lines[i].OpCode != ILOpCode.Ldelema || lines[i + 1].OpCode != ILOpCode.Dup || !IsLoad(lines[i + 2].OpCode))
                continue;
            int store = MatchingStore(lines, i + 3);
            if (store < 0)
                continue;
            lines[i + 1].Operation = new OpDupPair();
            lines[i + 2].Operation = new OpLdElem();
            lines[store].Operation = new OpStElem();
            matched.Add(lines[i]);
            matched.Add(lines[i + 2]);
            matched.Add(lines[store]);
        }

        foreach (var line in lines)
        {
            if (Handles(line.OpCode) && !matched.Contains(line))
            {
                context.CurrentIlOffset = line.Position;
                throw UnsupportedInstructions.For(line.OpCode);
            }
        }
    }

    // The stind closing the pattern whose value starts at `from`: the first
    // one not closing a nested ldelema; -1 when there is none.
    private static int MatchingStore(List<ILOperation> lines, int from)
    {
        int depth = 0;
        for (int i = from; i < lines.Count; i++)
        {
            var code = lines[i].OpCode;
            if (code == ILOpCode.Ldelema)
                depth++;
            else if (IsStore(code))
            {
                if (depth == 0)
                    return i;
                depth--;
            }
        }
        return -1;
    }
}

// ldelema of the pattern above: the array handle and the index stay on the
// stack as the element's "address".
class OpElementAddress : OpBase
{
    public OpElementAddress() : base(4, "; element address: its array and index")
    {
    }

    public override object ConvertParameter(CompilerMethodContext context, ILOperation operation) => operation.RawParameter;

    public override string Emit(CompilerMethodContext context, ILOperation operation) => Command;

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
    }
}

// The dup of the pattern: copies the (array, index) pair.
class OpDupPair : OpBase
{
    public OpDupPair() : base(0, "#stack_duplicate16")
    {
    }

    public override void SetStackContent(CompilerMethodContext context, ILOperation operation)
    {
        var array = operation.StackContent.Last(1);
        var index = operation.StackContent.Last();
        operation.StackContent.Add(array);
        operation.StackContent.Add(index);
    }
}

using System.Linq;
using System.Reflection;

namespace Compiler;

class ILTypeStaticFieldInitPass : ICompilerTypePass
{
    public void Execute(CompilerTypeContext context)
    {
        var fields = context.Type.GetFields(BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public);
        foreach (var field in fields.Where(f => !f.IsLiteral).OrderBy(f => f.FieldType.IsReferenceCounted() ? 0 : 1))
        {
            // The label is the array itself (ILFixedStaticArrayPass).
            if (context.CompilerContext.FixedArrayFields.Contains(field))
                continue;
            // FullName, not Name -- must match OpLdsfld/OpStsfld's own
            // label computation (Operands/OperandBase.cs) and ILCodePass's
            // per-type file naming exactly; see ILCodePass.cs's comment for
            // why short names alone collide (Roslyn's synthesized "<>O").
            //
            // The field's full width (GetStorageBytes: 5 for float, 2 for
            // long/ulong, 1 otherwise): OpLdsfld/OpStsfld read and write all
            // of it, so anything less would let a write spill into the next
            // field (Test/StaticFieldLayoutTest.cs).
            //
            // In StaticData, which startup clears, and not a ".byte 0" in the
            // program: typing RUN again after the program ended would then
            // start with the values the first run left, reference fields
            // holding handles into a heap that no longer exists
            // (Compiler.UnitTests/RunAgainTests.cs).
            var address = context.CompilerContext.AllocateStaticData(field.FieldType.GetStorageBytes());
            context.OutputFile.WriteLine($"{context.Type.FullName.ToValidName()}_field_{field.Name.ToValidName()} = {address}");
        }
    }
}
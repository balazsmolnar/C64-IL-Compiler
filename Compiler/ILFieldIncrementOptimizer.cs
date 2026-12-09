using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

class ILFieldIncrementOptimizer : PeepholeOptimizerPass
{
    private static readonly Line Load = new("load");
    private static readonly Value Object = new("object"), InstanceField = new("instance field");
    private static readonly StaticField Field = new("field");

    protected override IEnumerable<Rule> Rules => new[]
    {
        // this.data_++;
        // IL_00a8: ldarg.0
        // IL_00a9: ldarg.0
        // IL_00aa: ldfld int32 Player::data_
        // IL_00af: ldc.i4.1
        // IL_00b0: add
        // IL_00b1: stfld int32 Player::data_
        // The same object and field on both sides: "B = A + 1;" and
        // "to.A = from.A + 1;" have this shape too.
        new Rule("increment an instance field")
            .Match(Ldarg(Object), Ldarg(Object), Ldfld(InstanceField).As(Load), Op(ILOpCode.Ldc_i4_1), Op(ILOpCode.Add), Stfld(InstanceField))
            // "incfld" (asm/helper/optimized.asm) only handles a single byte;
            // a 16-bit field must fall through to the general pushfld+add+setfld
            // path instead, which does have both width variants.
            .When(m => !m.Is16Bit(Load))
            .Emit(m => new OpIncfld(m[Object].ToString(), m[InstanceField].ToString()))
            .SafeInInlinedCode(),

        // "s_count++;" / "s_count--;" (also "s = s + 1;") on a one-byte
        // static field: one inc/dec of its absolute address (3 bytes)
        // instead of push, push 1, add, pull (about 20). Reuses the
        // inc_var_zp/dec_var_zp macros, which are a bare inc/dec of any
        // address. Only for a value type of one byte: not a reference
        // (that store does reference counting), not wider.
        StaticStep("increment a static field", ILOpCode.Add, f => new OpIncVarZp(f)),
        StaticStep("decrement a static field", ILOpCode.Sub, f => new OpDecVarZp(f)),
    };

    private static Rule StaticStep(string what, ILOpCode op, System.Func<string, OpBase> build) =>
        new Rule(what)
            .Match(Ldsfld(Field), Op(ILOpCode.Ldc_i4_1), Op(op), Stsfld(Field))
            .When(m =>
            {
                var field = m.Context.Method.ReflectedType.Module.ResolveField(m[Field]);
                return field.FieldType != typeof(float) && !field.FieldType.IsReferenceCounted() &&
                       field.FieldType.GetStorageBytes() == 1;
            })
            .Emit(m => build(StaticFieldLabel(m.Context, m.LineOf(Field))));

    private static string StaticFieldLabel(CompilerMethodContext ctx, ILOperation l)
    {
        var field = ctx.Method.ReflectedType.Module.ResolveField((int)l.OriginalParameter);
        return $"{field.ReflectedType.FullName.ToValidName()}_field_{field.Name.ToValidName()}";
    }
}

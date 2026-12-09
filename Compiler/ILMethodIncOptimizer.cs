using System;
using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

// x++ in its four shapes, fused into the #inc_var family. ILMethodDecOptimizer
// is the same for x-- (Roslyn compiles a decrement as `ldc.i4.1; sub`).
class ILMethodIncOptimizer : PeepholeOptimizerPass
{
    protected override IEnumerable<Rule> Rules =>
        StepRules("increment", ILOpCode.Add, "#inc_var", index => new OpIncVar(index), slot => new OpIncVarZp(slot));

    private static readonly Local X = new("x"), Y = new("y");

    // The rules for a step of 1 (op: Add or Sub), in this order.
    internal static IEnumerable<Rule> StepRules(
        string what, ILOpCode op, string macro, Func<int, OpBase> onLocal, Func<string, OpBase> onPromoted)
    {
        // The value expressions below (inc_var's OpIncOrDecVarExpr and
        // OpPostIncOrDecVarLeaveOnStack) are 8-bit only (see
        // asm/helper/optimized.asm), and not zp-aware yet: they build raw
        // localsStack-addressed macro text, so they are guarded off for a
        // promoted x rather than fused wrong (the unfused IL still gets x's
        // own ldloc/stloc routed to zero page by OpLdloc/OpStloc).
        bool Fusable(Match m) => !m.Is16Bit(X) && m.Promoted(X) == null;

        // "x++;" / "++x;" as a bare statement -- result discarded. Zp-aware:
        // a promoted local (see zp_local0's comment in zeropage.asm) gets
        // the zero-page form of the same fusion. The same x on both ends:
        // "b = a + 1;" has this shape too.
        yield return new Rule($"{what} as a statement")
            .Match(Ldloc(X), Op(ILOpCode.Ldc_i4_1), Op(op), Stloc(X))
            .Emit(m => m.Promoted(X) is { } slot ? onPromoted(slot) : onLocal(m[X]));

        // "return ++x;" / "y = ++x;" -- x's new value is itself used, so
        // Roslyn dups it before storing back to x, then stores the copy to
        // a second local. Only when the first store really writes the
        // variable that was loaded (not a lookalike such as "y = x + 1;
        // z = y;", where dup also precedes two stlocs).
        yield return new Rule($"pre-{what} used as a value")
            .Match(Ldloc(X), Op(ILOpCode.Ldc_i4_1), Op(op), Is<OpDup>(), Stloc(X), Stloc(Y))
            .When(Fusable)
            .Emit(m => new OpIncOrDecVarExpr(macro, m[X], m[Y], isPostfix: false));

        // "return x++;" / "y = x++;" -- postfix dups the OLD value before
        // the add, the opposite order from prefix above.
        yield return new Rule($"post-{what} used as a value")
            .Match(Ldloc(X), Is<OpDup>(), Op(ILOpCode.Ldc_i4_1), Op(op), Stloc(X), Stloc(Y))
            .When(Fusable)
            .Emit(m => new OpIncOrDecVarExpr(macro, m[X], m[Y], isPostfix: true));

        // "arr[x++] = v;" / "Foo(x++)" -- x's old value is consumed directly
        // by whatever follows (no second local), one line shorter than the
        // rule above. Must run after it: that longer pattern has to get
        // first refusal, or this one would match its first 5 lines and
        // leave the second stloc to be treated as an unrelated instruction.
        yield return new Rule($"post-{what} left on the stack")
            .Match(Ldloc(X), Is<OpDup>(), Op(ILOpCode.Ldc_i4_1), Op(op), Stloc(X))
            .When(Fusable)
            .Emit(m => new OpPostIncOrDecVarLeaveOnStack(macro, m[X]));
    }
}

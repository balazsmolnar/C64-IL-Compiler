using System.Collections.Generic;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

class ILMethodSetVariableOptimizer : PeepholeOptimizerPass
{
    private static readonly Local X = new("x");
    private static readonly Value Constant = new("constant");
    private static readonly Line Source = new("source"), Store = new("store");

    protected override IEnumerable<Rule> Rules => new[]
    {
        // "var x = const;" -- zp-aware: fuses into #init_var_zp instead of
        // #init_var for a promoted local (see zp_local0's comment in
        // zeropage.asm).
        new Rule("a local set to a constant")
            .Match(Const(Constant), Stloc(X))
            .Emit(m => m.Promoted(X) is { } slot
                ? new OpInitVarZp(slot, m.Int(Constant))
                : new OpInitVar(m[X], m.Int(Constant))),

        // "varB = varA;" / "var local = someParam;" -- a local/parameter
        // pushed and immediately stored to a different local, with
        // nothing else in between. Unfused this is a push then a pop
        // through the real hardware stack (locals_push_value8 +
        // locals_pull_value8); #copy_var does the same localsStack-slot
        // move directly. 1-byte values only (a float is 5 bytes and not
        // 16-bit either, so !Is16Bit alone let one through), and excludes any reference-counted
        // destination -- locals_pull_value8 does GC root-count
        // inc/dec when storing into one (asm/helper/localsStack.asm),
        // which a bare copy would silently skip and corrupt.
        //
        // Not zp-aware yet -- #copy_var addresses both sides as raw
        // localsStack positions, and a source/destination pair could be
        // promoted/not-promoted in any combination, so this is guarded off
        // whenever either side is a promoted local OR a promoted
        // parameter (ILMethodPromoteParametersPass) rather than risk a
        // wrong addressing mode; OpLdloc/OpLdarg/OpStloc still route each
        // side to zp correctly when unfused, just without this extra
        // fusion. The source-side parameter check was added alongside
        // parameter promotion itself -- OpCopyVar's source parameter (ConvertParameter)
        // below returns the plain, never-promotion-aware localsStack
        // rel_pos for an OpLdarg source, exactly the same hazard the
        // existing OpLdloc source check already guards against.
        new Rule("a local or parameter copied to a local")
            .Match(Either(Is<OpLdloc>(), Is<OpLdarg>()).As(Source), Stloc(X).As(Store))
            .When(m =>
            {
                var target = m.Context.Method.GetMethodBody().LocalVariables[m[X]].LocalType;
                var source = m[Source].Operation;
                return !m.Is16Bit(Source) && !m.Is16Bit(Store) &&
                       target.GetStorageBytes() == 1 && !target.IsReferenceCounted() &&
                       m.Promoted(X) == null &&
                       (source is not OpLdloc ldloc || m.Context.PromotedLocalSlot(ldloc.VarIndex) == null) &&
                       (source is not OpLdarg ldarg || m.Context.PromotedParameterSlot(ldarg.ArgIndex) == null);
            })
            .Emit(m => new OpCopyVar(m[Source].Operation.ConvertParameter(m.Context, m[Source]), m[X])),
    };
}

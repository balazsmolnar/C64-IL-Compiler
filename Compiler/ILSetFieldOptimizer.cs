using System.Linq;
using System.Collections.Generic;
using System.Reflection.Metadata;
using Compiler.Ops;
using Compiler.Peephole;
using static Compiler.Peephole.Patterns;

namespace Compiler;

class ILSetFieldOptimizer : PeepholeOptimizerPass
{
    // IL_0000: ldarg.0
    // IL_0001: ldarg.1
    // IL_0002: stfld uint32 PlatformEnemy::'<MaxX>k__BackingField'
    //
    // Both the object and the value were originally restricted to
    // OpLdarg only -- widened to also accept OpLdloc/OpLdloc_s/OpLdarg_s
    // (IL guarantees Stfld's receiver is reference-typed and its value is
    // already type-compatible with the field, so no extra width/type
    // check is needed for either beyond what already existed), plus two
    // more rules below for a constant value -- "obj.field = <literal>;"
    // -- which OpSetfld itself can't express (it always reads the value
    // from a second localsStack slot); see OpSetfldConst's own comment.
    private static LinePattern RefOrLocal() => Either(Is<OpLdarg>(), Is<OpLdarg_s>(), Is<OpLdloc>(), Is<OpLdloc_s>());

    private static readonly Line Object = new("object"), Assigned = new("assigned"), Store = new("store");
    private static readonly Value Constant = new("constant");

    // A promoted local OR parameter (ILMethodPromoteLocalsPass/
    // ILMethodPromoteParametersPass) lives at a fixed zero-page byte,
    // never written to its nominal localsStack slot at all -- OpSetfld
    // reads its value operand via a plain, unguarded RawParameter (a
    // localsStack rel_pos), so without this check a promoted value used
    // as "obj.field = local;"'s (or "obj.field = param;"'s) value would
    // silently load stale/wrong memory, the same hazard
    // ILMethodIncOptimizer/DecOptimizer/SetVariableOptimizer and the
    // operand-fusion optimizers already guard against. Only ever matters
    // for the VALUE operand (w[1] in the rule below) -- the object
    // reference (w[0]) is always reference-typed, which both promotion
    // passes' own IsReferenceCounted() check already excludes entirely,
    // so it can never be one and needs no check here. Was a latent gap,
    // not yet a real bug, before Ldfld/Stfld joined ILMethodPromoteLocalsPass's
    // SafeOpCodes: a method with a Stfld could never also have a promoted
    // local (Stfld disqualified the whole method), so this situation
    // couldn't occur until that change; the parameter half of this check
    // was added preemptively alongside ILMethodPromoteParametersPass
    // itself, by re-auditing this exact rule rather than waiting for a
    // live bug to surface it.
    //
    // The source-aware lookups: an inlined local or parameter is never
    // promoted, and its index must not be looked up in this method's map.
    private static bool IsPromotedLocal(CompilerMethodContext ctx, ILOperation l) =>
        (l.Operation is OpLdloc ldloc && ctx.PromotedLocalSlot(l.SourceMethod, ldloc.VarIndex) != null) ||
        (l.Operation is OpLdloc_s && ctx.PromotedLocalSlot(l.SourceMethod, (int)l.OriginalParameter) != null) ||
        (l.Operation is OpLdarg arg && ctx.PromotedParameterSlot(l.SourceMethod, arg.ArgIndex) != null) ||
        (l.Operation is OpLdarg_s && ctx.PromotedParameterSlot(l.SourceMethod, (int)l.OriginalParameter) != null);

    protected override IEnumerable<Rule> Rules => new[]
    {
        // obj.field = local; / obj.field = param;
        // Guarded against a float field: OpSetfld/setfld8/setfld16 have
        // no float-width concept at all (no "setfldflt" macro exists --
        // this rule was always Ldarg+Ldarg only before, which apparently
        // never happened to hit a float field in any existing test, so
        // the gap was latent rather than theoretical). OpStfld.Is16Bit
        // only ever answers 8 vs 16 (GetStorageBytes()==2), so a float
        // value (5 bytes) silently got "_is16Bit=false" -- #setfld8 --
        // writing just its first byte and leaving the other four
        // untouched. Found for real via Test/FloatTests.cs's own
        // TestField (`obj.Value = obj.Value + 1f;`) the moment OpLdloc
        // started being accepted here. Falling through to the general,
        // unfused Stfld path (which does know about "flt" -- OpStfld's
        // own SizeSuffix) is correct; adding real float support to
        // OpSetfld is a separate, not-yet-done piece of work.
        new Rule("a field set to a local or a parameter")
            .Match(RefOrLocal().As(Object), RefOrLocal().As(Assigned), Is<OpStfld>().As(Store))
            .When(m => m[Store].PreviousInstructions[0].StackContent.Last() != typeof(float) && !IsPromotedLocal(m.Context, m[Assigned]))
            .Emit(m => new OpSetfld(m[Object].RawParameter.ToString(), m[Assigned].RawParameter.ToString(), m[Store].RawParameter.ToString(), m.Is16Bit(Store)))
            .SafeInInlinedCode(),

        // obj.field = <8-bit literal>;
        new Rule("a field set to an 8-bit constant")
            .Match(RefOrLocal().As(Object), Const(Constant), Is<OpStfld>().As(Store))
            .Emit(m => new OpSetfldConst(m[Object].RawParameter.ToString(), m[Constant].ToString(), m[Store].RawParameter.ToString(), m.Is16Bit(Store)))
            .SafeInInlinedCode(),

        // obj.field = <16-bit literal>; -- Roslyn widens an int literal
        // with Conv_i8/Conv_u8 before a long/ulong field store, same
        // shape ILMethodIntOperandFusionOptimizer's own TryMatchInt16Leaf
        // already handles for an arithmetic operand (OpLdConst already
        // computes the full 16-bit push at compile time once it sees the
        // following Conv_i8/Conv_u8, which is why the window has to look
        // past it rather than treating the constant as a single line).
        new Rule("a field set to a 16-bit constant")
            .Match(RefOrLocal().As(Object), Const(Constant), Widen(), Is<OpStfld>().As(Store))
            .Emit(m => new OpSetfldConst(m[Object].RawParameter.ToString(), m[Constant].ToString(), m[Store].RawParameter.ToString(), m.Is16Bit(Store)))
            .SafeInInlinedCode(),
    };
}
